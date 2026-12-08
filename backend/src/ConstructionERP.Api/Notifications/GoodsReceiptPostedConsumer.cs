using ConstructionERP.Application.Inventory;
using MassTransit;
using Microsoft.AspNetCore.SignalR;

namespace ConstructionERP.Api.Notifications;

/// <summary>
/// Turns a <see cref="GoodsReceiptPosted"/> event into a SignalR push to connected, authorized
/// users.
/// </summary>
/// <remarks>
/// <b>Retries</b> are configured on the bus (exponential, then the <c>_error</c> queue).
/// <b>Duplicates:</b> RabbitMQ delivers at least once, so the event id is claimed atomically (kept for an
/// hour) and a redelivery is skipped. The memory is per process; after a restart a very late
/// redelivery could show a second toast, which is harmless for an informational notification.
/// </remarks>
public sealed partial class GoodsReceiptPostedConsumer(
    IHubContext<NotificationHub> hub,
    ProcessedEventStore processedEvents,
    ILogger<GoodsReceiptPostedConsumer> logger) : IConsumer<GoodsReceiptPosted>
{
    public async Task Consume(ConsumeContext<GoodsReceiptPosted> context)
    {
        var message = context.Message;

        if (!processedEvents.TryClaim(message.EventId))
        {
            LogDuplicateSkipped(message.EventId);
            return;
        }

        try
        {
            await hub.Clients.All.SendAsync(
                NotificationHub.GoodsReceiptPostedMethod,
                new GoodsReceiptPostedNotification(
                    message.GoodsReceiptId, message.ReceiptNumber, message.PostedAtUtc),
                context.CancellationToken);
        }
        catch
        {
            // A failed attempt must stay retryable instead of being skipped as a duplicate.
            processedEvents.Release(message.EventId);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Skipped duplicate goods receipt event {EventId}.")]
    private partial void LogDuplicateSkipped(Guid eventId);
}
