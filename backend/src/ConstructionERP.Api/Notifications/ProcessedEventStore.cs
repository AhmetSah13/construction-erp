using System.Collections.Concurrent;

namespace ConstructionERP.Api.Notifications;

/// <summary>
/// Remembers which integration events this process has already handled, so a redelivered or
/// duplicated message is skipped.
/// </summary>
/// <remarks>
/// <see cref="TryClaim"/> is a single atomic <c>TryAdd</c>: two copies of the same event
/// consumed concurrently cannot both win. Per process and in memory by design (see the consumer).
/// </remarks>
public sealed class ProcessedEventStore(TimeProvider timeProvider)
{
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _claimed = new();

    /// <summary>True for the first caller per event id; false for every duplicate.</summary>
    public bool TryClaim(Guid eventId)
    {
        var now = timeProvider.GetUtcNow();
        Prune(now);
        return _claimed.TryAdd(eventId, now);
    }

    /// <summary>Gives the claim back so a retry of a failed attempt is not mistaken for a duplicate.</summary>
    public void Release(Guid eventId) => _claimed.TryRemove(eventId, out _);

    private void Prune(DateTimeOffset now)
    {
        foreach (var (id, claimedAt) in _claimed)
        {
            if (now - claimedAt > Window) _claimed.TryRemove(id, out _);
        }
    }
}
