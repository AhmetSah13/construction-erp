using ConstructionERP.Domain.Finance;
using ConstructionERP.Infrastructure.Persistence;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace ConstructionERP.Api.BackgroundJobs;

/// <summary>Aggregate figures only: no party, amount or document identifiers.</summary>
public sealed record OverdueReceivablesSummary(
    DateOnly AsOfDate,
    int OverdueCount,
    int OverdueUpTo30Days,
    int Overdue31To60Days,
    int OverdueOver60Days,
    int MaxDaysOverdue);

/// <summary>
/// Daily read-only summary of posted customer receivables that are past their due date and not
/// fully collected, written as one structured log event.
/// </summary>
/// <remarks>
/// Safe to repeat: it only reads, so a retry, a duplicate trigger or a missed run changes
/// nothing. <see cref="DisableConcurrentExecutionAttribute"/> stops two instances from
/// overlapping. The log deliberately carries counts and ageing buckets, not amounts or customer
/// names: logs are not an access-controlled financial report.
/// <para>
/// "Remaining" mirrors the collection rule used when collections are posted: receivable amount
/// minus posted, non-reversal collections. The reference date is the UTC date.
/// </para>
/// </remarks>
public sealed partial class OverdueReceivablesSummaryJob(
    ConstructionErpDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<OverdueReceivablesSummaryJob> logger)
{
    public const string RecurringJobId = "overdue-receivables-summary";

    [DisableConcurrentExecution(timeoutInSeconds: 300)]
    [AutomaticRetry(Attempts = 2, OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var summary = await SummarizeAsync(cancellationToken);

            LogSummary(summary.AsOfDate, summary.OverdueCount, summary.OverdueUpTo30Days,
                summary.Overdue31To60Days, summary.OverdueOver60Days, summary.MaxDaysOverdue);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Rethrown so Hangfire records the failure and applies its retry policy.
            LogFailed(exception);
            throw;
        }
    }

    public async Task<OverdueReceivablesSummary> SummarizeAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        var overdueDueDates = await dbContext.CustomerReceivables
            .AsNoTracking()
            .Where(receivable => receivable.Status == ReceivableStatus.Posted
                && receivable.ReversalOfReceivableId == null
                && receivable.DueDate != null
                && receivable.DueDate < today
                && receivable.Amount - (dbContext.CustomerCollections
                    .Where(collection => collection.CustomerReceivableId == receivable.Id
                        && collection.Status == CollectionStatus.Posted
                        && collection.ReversalOfCollectionId == null)
                    .Sum(collection => (decimal?)collection.Amount) ?? 0m) > 0m)
            .Select(receivable => receivable.DueDate!.Value)
            .ToListAsync(cancellationToken);

        var daysOverdue = overdueDueDates.Select(dueDate => today.DayNumber - dueDate.DayNumber).ToList();

        return new OverdueReceivablesSummary(
            today,
            daysOverdue.Count,
            daysOverdue.Count(days => days <= 30),
            daysOverdue.Count(days => days is > 30 and <= 60),
            daysOverdue.Count(days => days > 60),
            daysOverdue.Count == 0 ? 0 : daysOverdue.Max());
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Overdue receivables summary as of {AsOfDate}: {OverdueCount} overdue "
            + "(up to 30 days: {OverdueUpTo30Days}, 31-60 days: {Overdue31To60Days}, "
            + "over 60 days: {OverdueOver60Days}); oldest is {MaxDaysOverdue} days overdue.")]
    private partial void LogSummary(
        DateOnly asOfDate, int overdueCount, int overdueUpTo30Days,
        int overdue31To60Days, int overdueOver60Days, int maxDaysOverdue);

    [LoggerMessage(Level = LogLevel.Error, Message = "Overdue receivables summary job failed.")]
    private partial void LogFailed(Exception exception);
}
