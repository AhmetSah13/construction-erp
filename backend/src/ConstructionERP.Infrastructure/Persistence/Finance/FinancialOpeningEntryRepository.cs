using ConstructionERP.Application.Common;
using ConstructionERP.Application.Finance;
using ConstructionERP.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ConstructionERP.Infrastructure.Persistence.Finance;

/// <summary>
/// EF Core persistence for financial opening entries.
/// </summary>
/// <remarks>
/// <para>
/// Posting and reversal each run inside one transaction that changes the lifecycle and appends
/// exactly one movement (CLAUDE.md rule 18). Posting an account opening first locks the
/// <c>FinancialAccounts</c> row with <c>SELECT … FOR UPDATE</c> and re-checks the active
/// opening, so two concurrent posts serialize on the lock rather than both succeeding.
/// </para>
/// <para>
/// The filtered unique indexes are the backstop for anything that gets past the checks. A
/// unique violation is translated into an <see cref="InvalidOperationException"/> that the
/// service turns into a 409, so the client never sees a database identifier or message.
/// </para>
/// </remarks>
internal sealed class FinancialOpeningEntryRepository(ConstructionErpDbContext dbContext)
    : IFinancialOpeningEntryRepository
{
    public async Task<PagedResult<FinancialOpeningEntryResponse>> SearchAsync(
        FinancialOpeningEntrySearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = dbContext.FinancialOpeningEntries.AsNoTracking();

        if (criteria.Type is { } type)
        {
            query = query.Where(entry => entry.Type == type);
        }

        if (criteria.PartyId is { } partyId)
        {
            query = query.Where(entry => entry.PartyId == partyId);
        }

        if (criteria.FinancialAccountId is { } accountId)
        {
            query = query.Where(entry => entry.FinancialAccountId == accountId);
        }

        if (criteria.ProjectId is { } projectId)
        {
            query = query.Where(entry => entry.ProjectId == projectId);
        }

        if (criteria.Status is { } status)
        {
            query = query.Where(entry => entry.Status == status);
        }

        if (criteria.FromDate is { } fromDate)
        {
            query = query.Where(entry => entry.OpeningDate >= fromDate);
        }

        if (criteria.ToDate is { } toDate)
        {
            query = query.Where(entry => entry.OpeningDate <= toDate);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var pattern = $"%{Like.Escape(criteria.Search.Trim())}%";

            query = query.Where(entry =>
                EF.Functions.ILike(entry.OpeningNumber, pattern, Like.EscapeCharacter)
                || EF.Functions.ILike(entry.Description, pattern, Like.EscapeCharacter));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ToResponses(
                query
                    .OrderByDescending(entry => entry.OpeningDate)
                    .ThenByDescending(entry => entry.CreatedAtUtc))
            .Skip(criteria.Pagination.Skip)
            .Take(criteria.Pagination.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<FinancialOpeningEntryResponse>(
            items,
            criteria.Pagination.Page,
            criteria.Pagination.PageSize,
            totalCount);
    }

    public Task<FinancialOpeningEntryResponse?> FindResponseAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ToResponses(dbContext.FinancialOpeningEntries.AsNoTracking().Where(entry => entry.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<FinancialOpeningEntry?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        dbContext.FinancialOpeningEntries.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);

    public Task<bool> OpeningNumberExistsAsync(
        string openingNumber,
        CancellationToken cancellationToken = default) =>
        dbContext.FinancialOpeningEntries.AnyAsync(
            entry => entry.OpeningNumber == openingNumber,
            cancellationToken);

    public Task<bool> ActiveAccountOpeningExistsAsync(
        Guid financialAccountId,
        string currency,
        Guid? excludingEntryId = null,
        CancellationToken cancellationToken = default) =>
        ActiveAccountOpenings(financialAccountId, currency, excludingEntryId)
            .AnyAsync(cancellationToken);

    public async Task<OpeningEntrySettlementSummary?> GetSettlementSummaryAsync(
        Guid openingEntryId,
        CancellationToken cancellationToken = default)
    {
        var entry = await dbContext.FinancialOpeningEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == openingEntryId, cancellationToken);

        if (entry is null)
        {
            return null;
        }

        var isSupplier = entry.Type == FinancialOpeningEntryType.SupplierPayable;
        var settled = await SumPostedSettlementAmountAsync(
            openingEntryId, null, cancellationToken);
        var remaining = entry.Amount - settled;

        return new OpeningEntrySettlementSummary(
            entry.Id,
            entry.Type,
            entry.Amount,
            isSupplier ? settled : 0m,
            isSupplier ? 0m : settled,
            remaining < 0m ? 0m : remaining,
            remaining <= 0m && entry.IsActivePostedOpening,
            entry.Currency);
    }

    public async Task<decimal> SumPostedSettlementAmountAsync(
        Guid openingEntryId,
        Guid? excludingSettlementId = null,
        CancellationToken cancellationToken = default)
    {
        // An opening entry is settled by payments or by collections, never both: its type
        // decides which. Summing both is therefore safe and needs no type lookup.
        var payments = dbContext.SupplierPayments.AsNoTracking()
            .Where(payment =>
                payment.SupplierOpeningEntryId == openingEntryId
                && payment.Status == PaymentStatus.Posted
                && payment.ReversalOfPaymentId == null);

        var collections = dbContext.CustomerCollections.AsNoTracking()
            .Where(collection =>
                collection.CustomerOpeningEntryId == openingEntryId
                && collection.Status == CollectionStatus.Posted
                && collection.ReversalOfCollectionId == null);

        if (excludingSettlementId is { } excluded)
        {
            payments = payments.Where(payment => payment.Id != excluded);
            collections = collections.Where(collection => collection.Id != excluded);
        }

        var paid = await payments.SumAsync(payment => (decimal?)payment.Amount, cancellationToken) ?? 0m;
        var collected = await collections
            .SumAsync(collection => (decimal?)collection.Amount, cancellationToken) ?? 0m;

        return paid + collected;
    }

    public async Task<bool> HasActivePostedSettlementsAsync(
        Guid openingEntryId,
        CancellationToken cancellationToken = default) =>
        await dbContext.SupplierPayments.AsNoTracking().AnyAsync(
            payment => payment.SupplierOpeningEntryId == openingEntryId
                && payment.Status == PaymentStatus.Posted
                && payment.ReversalOfPaymentId == null,
            cancellationToken)
        || await dbContext.CustomerCollections.AsNoTracking().AnyAsync(
            collection => collection.CustomerOpeningEntryId == openingEntryId
                && collection.Status == CollectionStatus.Posted
                && collection.ReversalOfCollectionId == null,
            cancellationToken);

    public void Add(FinancialOpeningEntry entry) => dbContext.FinancialOpeningEntries.Add(entry);

    public async Task SavePostAsync(
        FinancialOpeningEntry entry,
        FinancialMovement movement,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(movement);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (entry.Type == FinancialOpeningEntryType.FinancialAccountBalance
            && entry.FinancialAccountId is { } accountId)
        {
            // Concurrent posters for the same account serialize here, so the check below sees
            // the other transaction's committed result rather than a stale snapshot.
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "FinancialAccounts" WHERE "Id" = {accountId} FOR UPDATE""",
                cancellationToken);

            if (await ActiveAccountOpenings(accountId, entry.Currency, entry.Id)
                    .AnyAsync(cancellationToken))
            {
                throw new InvalidOperationException(
                    "This financial account already has an active posted opening balance in this "
                    + "currency. Reverse the existing opening before posting a new one.");
            }
        }

        dbContext.FinancialMovements.Add(movement);

        await SaveAndCommitAsync(transaction, cancellationToken);
    }

    public async Task SaveReversalAsync(
        FinancialOpeningEntry original,
        FinancialOpeningEntry reversal,
        FinancialMovement movement,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(reversal);
        ArgumentNullException.ThrowIfNull(movement);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "FinancialOpeningEntries" WHERE "Id" = {original.Id} FOR UPDATE""",
            cancellationToken);

        // The in-memory status change is discarded and re-decided from the locked row, so two
        // concurrent reversals cannot both create a counter-record.
        await dbContext.Entry(original).ReloadAsync(cancellationToken);

        if (!original.IsActivePostedOpening)
        {
            throw new InvalidOperationException(
                "Only an active posted opening entry can be reversed.");
        }

        // Re-checked under the lock the settlement posters also take, so a payment or collection
        // cannot slip in between the service's check and this commit. Drafts never block.
        if (await HasActivePostedSettlementsAsync(original.Id, cancellationToken))
        {
            throw new InvalidOperationException(
                original.Type == FinancialOpeningEntryType.SupplierPayable
                    ? "This opening entry has active posted payments. Reverse those payments "
                      + "first; drafts do not block reversal."
                    : "This opening entry has active posted collections. Reverse those "
                      + "collections first; drafts do not block reversal.");
        }

        original.MarkReversed(reversal.CreatedAtUtc);

        dbContext.FinancialOpeningEntries.Add(reversal);
        dbContext.FinancialMovements.Add(movement);

        await SaveAndCommitAsync(transaction, cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private async Task SaveAndCommitAsync(
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            // The filtered unique indexes caught a race the checks above could not see. The
            // caller gets a business explanation, never the constraint name.
            throw new InvalidOperationException(
                "Another opening entry for the same target was posted first. Reload and try again.",
                exception);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private IQueryable<FinancialOpeningEntry> ActiveAccountOpenings(
        Guid financialAccountId,
        string currency,
        Guid? excludingEntryId)
    {
        // Mirrors the ActiveAccountOpening filtered unique index exactly.
        var query = dbContext.FinancialOpeningEntries.AsNoTracking()
            .Where(entry =>
                entry.Type == FinancialOpeningEntryType.FinancialAccountBalance
                && entry.FinancialAccountId == financialAccountId
                && entry.Currency == currency
                && entry.Status == FinancialOpeningEntryStatus.Posted
                && entry.ReversalOfOpeningEntryId == null);

        return excludingEntryId is { } excluded
            ? query.Where(entry => entry.Id != excluded)
            : query;
    }

    private IQueryable<FinancialOpeningEntryResponse> ToResponses(
        IQueryable<FinancialOpeningEntry> query) =>
        query.Select(entry => new FinancialOpeningEntryResponse(
            entry.Id,
            entry.OpeningNumber,
            entry.Type,
            entry.PartyId,
            entry.PartyId == null
                ? null
                : dbContext.Parties
                    .Where(party => party.Id == entry.PartyId)
                    .Select(party => party.DisplayName)
                    .FirstOrDefault(),
            entry.FinancialAccountId,
            entry.FinancialAccountId == null
                ? null
                : dbContext.FinancialAccounts
                    .Where(account => account.Id == entry.FinancialAccountId)
                    .Select(account => account.Code)
                    .FirstOrDefault(),
            entry.FinancialAccountId == null
                ? null
                : dbContext.FinancialAccounts
                    .Where(account => account.Id == entry.FinancialAccountId)
                    .Select(account => account.Name)
                    .FirstOrDefault(),
            entry.ProjectId,
            entry.ProjectId == null
                ? null
                : dbContext.Projects
                    .Where(project => project.Id == entry.ProjectId)
                    .Select(project => project.Code)
                    .FirstOrDefault(),
            entry.ProjectId == null
                ? null
                : dbContext.Projects
                    .Where(project => project.Id == entry.ProjectId)
                    .Select(project => project.Name)
                    .FirstOrDefault(),
            entry.OpeningDate,
            entry.Description,
            entry.Amount,
            entry.Currency,
            entry.Status,
            entry.ReversalOfOpeningEntryId,
            entry.CreatedAtUtc,
            entry.UpdatedAtUtc,
            entry.PostedAtUtc,
            entry.ReversedAtUtc));
}
