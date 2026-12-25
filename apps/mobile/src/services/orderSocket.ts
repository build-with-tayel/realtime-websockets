import { orderStatuses, type Order } from '../types/orders';

export type ConnectionState = 'connecting' | 'connected' | 'reconnecting';

type SocketHandlers = {
  onOrder: (order: Order) => void;
  onConnectionState: (state: ConnectionState) => void;
  onError: (message: string | null) => void;
};

const initialRetryMs = 1000;
const maximumRetryMs = 30000;
const snapshotTimeoutMs = 10000;

export async function followOrderSocket(
  url: string,
  orderId: string,
  signal: AbortSignal,
  handlers: SocketHandlers,
): Promise<void> {
  let retryMs = initialRetryMs;

  while (!signal.aborted) {
    try {
      const delivered = await connectOnce(url, orderId, signal, {
        ...handlers,
        onOrder: (order) => {
          retryMs = initialRetryMs;
          handlers.onOrder(order);
        },
      });
      if (delivered || signal.aborted) {
        return;
      }
    } catch (error) {
      if (!signal.aborted) {
        handlers.onError(error instanceof Error ? error.message : 'WebSocket connection failed.');
      }
    }

    if (signal.aborted) {
      return;
    }

    handlers.onConnectionState('reconnecting');
    await waitForRetry(retryMs, signal);
    retryMs = Math.min(maximumRetryMs, retryMs * 2);
  }
}

function connectOnce(
  url: string,
  orderId: string,
  signal: AbortSignal,
  handlers: SocketHandlers,
): Promise<boolean> {
  return new Promise((resolve) => {
    const socket = new WebSocket(url);
    let finished = false;
    const abort = () => finish(false);
    const timeout = setTimeout(() => fail('Timed out waiting for the order snapshot.'), snapshotTimeoutMs);

    function finish(delivered: boolean) {
      if (finished) {
        return;
      }
      finished = true;
      clearTimeout(timeout);
      signal.removeEventListener('abort', abort);
      socket.onopen = null;
      socket.onmessage = null;
      socket.onerror = null;
      socket.onclose = null;

      try {
        if (socket.readyState === WebSocket.CONNECTING || socket.readyState === WebSocket.OPEN) {
          socket.close(1000);
        }
      } catch {
        // A failing or already closing native socket must not prevent cleanup.
      } finally {
        resolve(delivered);
      }
    }

    function fail(message: string) {
      if (!finished && !signal.aborted) {
        handlers.onError(message);
      }
      finish(false);
    }

    socket.onopen = () => {
      if (signal.aborted) {
        finish(false);
        return;
      }
      try {
        socket.send(JSON.stringify({ type: 'subscribe', orderId }));
      } catch {
        fail('Could not subscribe to the order.');
      }
    };

    socket.onmessage = ({ data }) => {
      if (finished || signal.aborted) {
        return;
      }

      try {
        const message = JSON.parse(data) as { type: string; order?: Order; message?: string };
        if (message.type === 'error') {
          fail(typeof message.message === 'string' ? message.message : 'The server rejected the subscription.');
          return;
        }
        if (message.type !== 'status') {
          return;
        }

        const order = message.order;
        if (
          !order ||
          order.id !== orderId ||
          !orderStatuses.includes(order.status) ||
          !Number.isSafeInteger(order.version) ||
          order.version < 0 ||
          typeof order.updatedAt !== 'string'
        ) {
          fail('Received an invalid order update.');
          return;
        }

        clearTimeout(timeout);
        handlers.onError(null);
        handlers.onConnectionState('connected');
        handlers.onOrder(order);
        if (order.status === 'Delivered') {
          finish(true);
        }
      } catch {
        fail('Received an invalid WebSocket message.');
      }
    };

    socket.onerror = () => fail('WebSocket connection failed.');
    socket.onclose = () => finish(false);
    signal.addEventListener('abort', abort, { once: true });
    if (signal.aborted) {
      abort();
    }
  });
}

function waitForRetry(milliseconds: number, signal: AbortSignal): Promise<void> {
  return new Promise((resolve) => {
    const finish = () => {
      clearTimeout(timer);
      signal.removeEventListener('abort', finish);
      resolve();
    };
    const timer = setTimeout(finish, milliseconds);
    signal.addEventListener('abort', finish, { once: true });
    if (signal.aborted) {
      finish();
    }
  });
}
