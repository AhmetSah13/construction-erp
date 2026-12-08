import { HubConnectionState, type HubConnection } from '@microsoft/signalr';
import { useEffect, useRef } from 'react';

import {
  createNotificationConnection,
  GOODS_RECEIPT_POSTED_METHOD,
  retryDelayMs,
  type GoodsReceiptPostedNotification,
} from './notificationConnection';

/**
 * Keeps one notification connection open while the component is mounted and calls
 * `onNotification` for every goods receipt the server announces.
 *
 * The first connection attempt can fail (API restarting, hub not yet reachable), and
 * `withAutomaticReconnect` only covers a connection that was once established, so the initial
 * start is retried here with the same backoff. Failures are swallowed on purpose: notifications
 * are a convenience and must never break the page.
 */
export function useGoodsReceiptNotifications(
  onNotification: (notification: GoodsReceiptPostedNotification) => void,
): void {
  // Latest callback without re-creating the connection on every render.
  const handler = useRef(onNotification);
  useEffect(() => {
    handler.current = onNotification;
  }, [onNotification]);

  useEffect(() => {
    let disposed = false;
    let retryTimer: ReturnType<typeof setTimeout> | undefined;
    let connection: HubConnection;
    try {
      connection = createNotificationConnection();
    } catch {
      // An environment that cannot open a connection (for example one that cannot resolve a
      // relative URL) simply has no notifications; the page itself must keep working.
      return undefined;
    }

    connection.on(GOODS_RECEIPT_POSTED_METHOD, (notification: GoodsReceiptPostedNotification) => {
      handler.current(notification);
    });

    function start(attempt: number): void {
      connection.start().catch(() => {
        if (disposed || connection.state !== HubConnectionState.Disconnected) return;
        retryTimer = setTimeout(() => start(attempt + 1), retryDelayMs(attempt));
      });
    }

    start(0);

    return () => {
      disposed = true;
      if (retryTimer !== undefined) clearTimeout(retryTimer);
      void connection.stop();
    };
  }, []);
}
