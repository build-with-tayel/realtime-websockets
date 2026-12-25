import { useEffect, useState } from 'react';
import { config } from '../config';
import { followOrderSocket, type ConnectionState } from '../services/orderSocket';
import type { Order } from '../types/orders';

export function useOrderSocket(
  orderId: string,
  delivered: boolean,
  onOrderUpdated: (order: Order) => void,
) {
  const [connection, setConnection] = useState<ConnectionState>('connecting');
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (delivered) {
      return;
    }

    const controller = new AbortController();
    void followOrderSocket(config.socketUrl, orderId, controller.signal, {
      onOrder: onOrderUpdated,
      onConnectionState: setConnection,
      onError: setError,
    });

    return () => controller.abort();
  }, [orderId, delivered, onOrderUpdated]);

  return {
    connection: delivered ? ('completed' as const) : connection,
    error: delivered ? null : error,
  };
}
