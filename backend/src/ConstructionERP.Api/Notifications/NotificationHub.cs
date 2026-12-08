using ConstructionERP.Application.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ConstructionERP.Api.Notifications;

/// <summary>
/// Server-to-client push channel. Clients only listen; the hub defines no methods a client can
/// call.
/// </summary>
/// <remarks>
/// Connecting requires the same permission as reading purchasing documents, so only users who
/// could look the receipt up anyway are notified about it. Authentication is the same
/// cookie the API uses (SameSite=Strict, so a foreign site cannot open the socket on a user's
/// behalf). Authorization is evaluated when the connection is made.
/// </remarks>
[Authorize(Policy = Permissions.Inventory.Purchasing.Read)]
public sealed class NotificationHub : Hub
{
    public const string Path = "/hubs/notifications";

    /// <summary>Client method name for <see cref="Application.Inventory.GoodsReceiptPosted"/>.</summary>
    public const string GoodsReceiptPostedMethod = "goodsReceiptPosted";
}

/// <summary>What the browser receives. No supplier, item or amount information.</summary>
public sealed record GoodsReceiptPostedNotification(
    Guid GoodsReceiptId, string ReceiptNumber, DateTime PostedAtUtc);
