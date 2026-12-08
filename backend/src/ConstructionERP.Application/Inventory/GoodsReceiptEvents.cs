namespace ConstructionERP.Application.Inventory;

/// <summary>
/// Integration event: a goods receipt has been posted and its transaction committed.
/// </summary>
/// <remarks>
/// Deliberately minimal. It identifies the document and carries its generated number, which is
/// not confidential; it carries no supplier, product, quantity or amount. Consumers that need
/// more read it through the normal, authorized API.
/// <para><see cref="EventId"/> is unique per publication and is what consumers use to ignore
/// a redelivered duplicate.</para>
/// </remarks>
public sealed record GoodsReceiptPosted(
    Guid EventId,
    Guid GoodsReceiptId,
    string ReceiptNumber,
    DateTime PostedAtUtc);

/// <summary>
/// Announces goods-receipt events to whoever is listening.
/// </summary>
/// <remarks>
/// Best effort by contract: implementations must not throw. The event is published after the
/// database transaction has committed, so a broker problem can neither fail nor roll back the
/// posting; the cost is that an event can be lost if the broker is down or the process stops
/// between commit and publish (there is no outbox). Notifications are informational, and the
/// posted document remains the source of truth.
/// </remarks>
public interface IGoodsReceiptEventPublisher
{
    Task PublishPostedAsync(GoodsReceiptPosted message);
}

/// <summary>Used when messaging is not configured.</summary>
internal sealed class NoOpGoodsReceiptEventPublisher : IGoodsReceiptEventPublisher
{
    public Task PublishPostedAsync(GoodsReceiptPosted message) => Task.CompletedTask;
}
