import { X } from 'lucide-react';
import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';

import { Alert } from '../ui/Feedback';
import type { GoodsReceiptPostedNotification } from './notificationConnection';
import { useGoodsReceiptNotifications } from './useGoodsReceiptNotifications';

const TOAST_LIFETIME_MS = 8000;
const MAX_VISIBLE = 4;

interface Toast extends GoodsReceiptPostedNotification {
  readonly key: number;
}

/**
 * Toast notifications for goods receipts posted by anyone. Mounted once inside the signed-in
 * layout, so the connection exists only while a user is signed in.
 */
export default function NotificationToasts() {
  const [toasts, setToasts] = useState<readonly Toast[]>([]);

  const dismiss = useCallback((key: number) => {
    setToasts((current) => current.filter((toast) => toast.key !== key));
  }, []);

  const onNotification = useCallback((notification: GoodsReceiptPostedNotification) => {
    setToasts((current) =>
      [...current, { ...notification, key: Date.now() + Math.random() }].slice(-MAX_VISIBLE),
    );
  }, []);

  useGoodsReceiptNotifications(onNotification);

  return (
    <div
      className="pointer-events-none fixed right-4 bottom-4 z-50 flex w-80 max-w-[calc(100vw-2rem)] flex-col gap-2"
      aria-live="polite"
    >
      {toasts.map((toast) => (
        <ToastItem key={toast.key} toast={toast} onDismiss={dismiss} />
      ))}
    </div>
  );
}

function ToastItem({
  toast,
  onDismiss,
}: {
  readonly toast: Toast;
  readonly onDismiss: (key: number) => void;
}) {
  useEffect(() => {
    const timer = setTimeout(() => onDismiss(toast.key), TOAST_LIFETIME_MS);
    return () => clearTimeout(timer);
  }, [toast.key, onDismiss]);

  return (
    <div className="pointer-events-auto relative shadow-md">
      <Alert tone="success" title="Mal kabulü post edildi">
        <Link className="underline" to={`/inventory/goods-receipts/${toast.goodsReceiptId}`}>
          {toast.receiptNumber}
        </Link>
      </Alert>
      <button
        type="button"
        onClick={() => onDismiss(toast.key)}
        className="focus-ring absolute top-1.5 right-1.5 inline-flex size-6 items-center justify-center rounded border-0 bg-transparent text-neutral-600 hover:bg-black/5"
      >
        <X className="size-4" aria-hidden="true" />
        <span className="sr-only">Bildirimi kapat</span>
      </button>
    </div>
  );
}
