using ConstructionERP.Application.Inventory;
using MassTransit;
using Microsoft.Extensions.Options;

namespace ConstructionERP.Api.Notifications;

/// <summary>Publishes to RabbitMQ through MassTransit; never throws (see the port's contract).</summary>
public sealed partial class MassTransitGoodsReceiptEventPublisher(
    IPublishEndpoint publishEndpoint,
    IOptions<MessagingOptions> options,
    ILogger<MassTransitGoodsReceiptEventPublisher> logger) : IGoodsReceiptEventPublisher
{
    public async Task PublishPostedAsync(GoodsReceiptPosted message)
    {
        try
        {
            using var timeout = new CancellationTokenSource(
                TimeSpan.FromSeconds(options.Value.PublishTimeoutSeconds));
            await publishEndpoint.Publish(message, timeout.Token);
        }
        catch (Exception exception)
        {
            // The goods receipt is already committed; only the notification is lost.
            LogPublishFailed(exception, message.GoodsReceiptId, message.EventId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Could not publish goods receipt posted event {EventId} for receipt {GoodsReceiptId}; "
            + "the posting is unaffected, the notification is skipped.")]
    private partial void LogPublishFailed(Exception exception, Guid goodsReceiptId, Guid eventId);
}
