import { HttpTransportType, HubConnectionBuilder, type HubConnection } from '@microsoft/signalr';

/** Same-origin hub path; proxied to the API by Vite in development and by Nginx otherwise. */
export const NOTIFICATION_HUB_PATH = '/hubs/notifications';

/** Client method the server invokes when a goods receipt is posted. */
export const GOODS_RECEIPT_POSTED_METHOD = 'goodsReceiptPosted';

/** Mirrors the server's `GoodsReceiptPostedNotification`: no supplier, item or amount data. */
export interface GoodsReceiptPostedNotification {
  readonly goodsReceiptId: string;
  readonly receiptNumber: string;
  readonly postedAtUtc: string;
}

const MAX_RETRY_DELAY_MS = 30_000;

/** 1 s, 2 s, 4 s ... capped at 30 s. */
export function retryDelayMs(previousRetryCount: number): number {
  return Math.min(MAX_RETRY_DELAY_MS, 1000 * 2 ** previousRetryCount);
}

/**
 * Builds the connection. WebSockets with `skipNegotiation`: the negotiate step is a POST that
 * the API's antiforgery validation would reject, and the browser's session cookie already
 * authenticates the WebSocket upgrade request.
 *
 * `withAutomaticReconnect` is given a policy that never gives up (the built-in one stops after
 * four attempts), so a laptop that sleeps or an API that restarts recovers by itself.
 */
export function createNotificationConnection(): HubConnection {
  return new HubConnectionBuilder()
    .withUrl(NOTIFICATION_HUB_PATH, {
      transport: HttpTransportType.WebSockets,
      skipNegotiation: true,
    })
    .withAutomaticReconnect({
      nextRetryDelayInMilliseconds: (context) => retryDelayMs(context.previousRetryCount),
    })
    .build();
}
