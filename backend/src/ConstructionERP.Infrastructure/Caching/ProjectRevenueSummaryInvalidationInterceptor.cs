using System.Runtime.CompilerServices;
using System.Data.Common;
using ConstructionERP.Domain.Finance;
using ConstructionERP.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ConstructionERP.Infrastructure.Caching;

/// <summary>
/// Evicts a project's cached revenue summary after a change that can alter it has been
/// committed.
/// </summary>
/// <remarks>
/// Hooking the DbContext, instead of calling the cache from each of the many posting and
/// reversal services, covers every writer (receivables, collections, material sales, customer
/// returns, opening entries) with one rule: a receivable-position <see cref="FinancialMovement"/>
/// was added for the project, or the project itself was edited.
/// <para>
/// Eviction happens only after the commit: for an explicit transaction in
/// <see cref="TransactionCommittedAsync"/>, otherwise right after <c>SaveChanges</c>. A rolled
/// back transaction discards what was collected, so a failed write never touches the cache.
/// </para>
/// </remarks>
internal sealed class ProjectRevenueSummaryInvalidationInterceptor(ProjectRevenueSummaryCache cache)
    : SaveChangesInterceptor, IDbTransactionInterceptor
{
    // One entry per live DbContext (one per request); collected projects wait here for commit.
    private readonly ConditionalWeakTable<DbContext, HashSet<Guid>> _pending = new();

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        // Inside an explicit transaction the commit comes later; TransactionCommittedAsync flushes.
        if (eventData.Context is { Database.CurrentTransaction: null } context)
        {
            await FlushAsync(context);
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context is { Database.CurrentTransaction: null } context)
        {
            FlushAsync(context).GetAwaiter().GetResult();
        }

        return base.SavedChanges(eventData, result);
    }

    public async Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context) await FlushAsync(context);
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        if (eventData.Context is { } context) FlushAsync(context).GetAwaiter().GetResult();
    }

    public Task TransactionRolledBackAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
        Discard(eventData.Context);

    private void Collect(DbContext? context)
    {
        if (context is null) return;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            Guid? projectId = entry switch
            {
                { Entity: FinancialMovement { PositionType: FinancialPositionType.Receivable, ProjectId: { } id },
                    State: EntityState.Added } => id,
                { Entity: Project project, State: EntityState.Modified or EntityState.Added } => project.Id,
                _ => null,
            };

            if (projectId is { } value) _pending.GetOrCreateValue(context).Add(value);
        }
    }

    private async Task FlushAsync(DbContext context)
    {
        if (!_pending.TryGetValue(context, out var projectIds) || projectIds.Count == 0) return;

        var toEvict = projectIds.ToArray();
        projectIds.Clear();
        await cache.InvalidateAsync(toEvict);
    }

    private void Discard(DbContext? context)
    {
        if (context is not null && _pending.TryGetValue(context, out var projectIds)) projectIds.Clear();
    }
}
