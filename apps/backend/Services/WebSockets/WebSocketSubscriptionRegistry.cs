using System.Net.WebSockets;

namespace OrderTracker.Services.WebSockets;

public sealed class WebSocketSubscriptionRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<WebSocket, HashSet<string>> _connections = new();
    private readonly Dictionary<string, HashSet<WebSocket>> _subscribers = new();

    public int ConnectionCount
    {
        get
        {
            lock (_gate)
            {
                return _connections.Count;
            }
        }
    }

    public bool Register(WebSocket socket)
    {
        lock (_gate)
        {
            return _connections.TryAdd(socket, new HashSet<string>());
        }
    }

    public bool Subscribe(WebSocket socket, string orderId)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(socket, out HashSet<string>? orders))
            {
                return false;
            }

            if (!orders.Add(orderId))
            {
                return true;
            }

            if (!_subscribers.TryGetValue(orderId, out HashSet<WebSocket>? subscribers))
            {
                subscribers = new HashSet<WebSocket>();
                _subscribers.Add(orderId, subscribers);
            }

            subscribers.Add(socket);
            return true;
        }
    }

    public bool Unsubscribe(WebSocket socket, string orderId)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(socket, out HashSet<string>? orders) ||
                !orders.Remove(orderId))
            {
                return false;
            }

            RemoveSubscriber(socket, orderId);
            return true;
        }
    }

    public WebSocket[] GetSubscribers(string orderId)
    {
        lock (_gate)
        {
            return _subscribers.TryGetValue(orderId, out HashSet<WebSocket>? subscribers)
                ? subscribers.ToArray()
                : [];
        }
    }

    public bool RemoveConnection(WebSocket socket)
    {
        lock (_gate)
        {
            if (!_connections.Remove(socket, out HashSet<string>? orders))
            {
                return false;
            }

            foreach (string orderId in orders)
            {
                RemoveSubscriber(socket, orderId);
            }

            return true;
        }
    }

    private void RemoveSubscriber(WebSocket socket, string orderId)
    {
        HashSet<WebSocket> subscribers = _subscribers[orderId];
        subscribers.Remove(socket);

        if (subscribers.Count == 0)
        {
            _subscribers.Remove(orderId);
        }
    }
}
