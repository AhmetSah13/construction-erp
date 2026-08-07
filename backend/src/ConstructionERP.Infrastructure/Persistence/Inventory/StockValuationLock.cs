using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ConstructionERP.Infrastructure.Persistence.Inventory;

/// <summary>
/// The one global lock that keeps the valuation cutover from interleaving with stock posting
/// (ADR-011 INV-06 section 10, step 0).
/// </summary>
/// <remarks>
/// <para>
/// Every path that writes stock or value takes it <em>first</em>, before any row or pair lock.
/// Ordinary posting takes it shared, so ordinary throughput is unaffected: shared holders do not
/// block each other. Posting or reversing a valuation opening takes it exclusively, so during that
/// one-time operation the set of pairs and their quantities cannot move underneath the coverage
/// check.
/// </para>
/// <para>
/// The lock is transaction-scoped, so PostgreSQL releases it on commit or rollback and no code
/// path can leak it. Taking it twice in one transaction is safe — advisory locks are counted — so
/// a repository may take it at the top of its transaction even though
/// <see cref="StockMovementRepository"/> will take it again.
/// </para>
/// </remarks>
internal static class StockValuationLock
{
    /// <summary>
    /// The advisory key, derived once by PostgreSQL from a fixed string so that every session
    /// computes the same value. A collision with a <c>(product, warehouse)</c> pair key would cost
    /// concurrency and nothing else: both keys guard stock writes, so serialising them is safe.
    /// </summary>
    private const string KeyText = "inventory.stock-valuation.global";

    public static Task AcquireSharedAsync(
        DatabaseFacade database,
        CancellationToken cancellationToken) =>
        database.ExecuteSqlInterpolatedAsync(
            $"""SELECT pg_advisory_xact_lock_shared(hashtextextended({KeyText}, 0))""",
            cancellationToken);

    public static Task AcquireExclusiveAsync(
        DatabaseFacade database,
        CancellationToken cancellationToken) =>
        database.ExecuteSqlInterpolatedAsync(
            $"""SELECT pg_advisory_xact_lock(hashtextextended({KeyText}, 0))""",
            cancellationToken);
}
