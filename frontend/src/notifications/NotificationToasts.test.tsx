import { act, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { GOODS_RECEIPT_POSTED_METHOD, retryDelayMs } from './notificationConnection';
import NotificationToasts from './NotificationToasts';

type Handler = (payload: unknown) => void;

const connection = vi.hoisted(() => ({
  handlers: new Map<string, Handler>(),
  start: vi.fn(),
  stop: vi.fn(),
  state: 'Disconnected',
}));

vi.mock('./notificationConnection', async (importOriginal) => {
  const original = await importOriginal<typeof import('./notificationConnection')>();
  return {
    ...original,
    createNotificationConnection: () => ({
      on: (name: string, handler: Handler) => connection.handlers.set(name, handler),
      start: connection.start,
      stop: connection.stop,
      get state() {
        return connection.state;
      },
    }),
  };
});

describe('NotificationToasts', () => {
  beforeEach(() => {
    connection.handlers.clear();
    connection.start.mockReset().mockResolvedValue(undefined);
    connection.stop.mockReset().mockResolvedValue(undefined);
  });

  it('connects on mount, shows a toast for a posted goods receipt and disconnects on unmount', () => {
    const { unmount } = render(
      <MemoryRouter>
        <NotificationToasts />
      </MemoryRouter>,
    );

    expect(connection.start).toHaveBeenCalledTimes(1);

    act(() => {
      connection.handlers.get(GOODS_RECEIPT_POSTED_METHOD)?.({
        goodsReceiptId: 'abc',
        receiptNumber: 'GR-2026-0001',
        postedAtUtc: '2026-08-02T12:00:00Z',
      });
    });

    expect(screen.getByText('Mal kabulü post edildi')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'GR-2026-0001' })).toHaveAttribute(
      'href',
      '/inventory/goods-receipts/abc',
    );

    unmount();
    expect(connection.stop).toHaveBeenCalledTimes(1);
  });

  it('retries the first connection with a capped backoff instead of giving up', () => {
    expect([0, 1, 2, 3].map(retryDelayMs)).toEqual([1000, 2000, 4000, 8000]);
    expect(retryDelayMs(20)).toBe(30_000);
  });
});
