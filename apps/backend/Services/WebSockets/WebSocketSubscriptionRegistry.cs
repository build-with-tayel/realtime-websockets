using System.Net.WebSockets;
using System.Threading.Channels;
using OrderTracker.Contracts.WebSockets;
using OrderTracker.Models.Orders;

namespace OrderTracker.Services.WebSockets;

public sealed class WebSocketSubscriptionRegistry
{
    private readonly object _gate = new();
    private const int OutgoingCapacity = 64;
    private readonly Dictionary<WebSocket, Connection> _connections = new();
    private readonly Dictionary<string, HashSet<WebSocket>> _subscribers = new();
    private readonly Dictionary<string, Order> _latest = new();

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
            return _connections.TryAdd(socket, new Connection());
        }
    }

    public ChannelReader<OrderSocketMessage> GetOutgoingMessages(WebSocket socket)
    {
        lock (_gate)
        {
            return _connections[socket].Outgoing.Reader;
        }
    }

    public bool Subscribe(WebSocket socket, string orderId)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(socket, out Connection? connection) ||
                !_latest.TryGetValue(orderId, out Order? latest))
            {
                return false;
            }

            if (connection.Orders.Add(orderId))
            {
                if (!_subscribers.TryGetValue(orderId, out HashSet<WebSocket>? subscribers))
                {
                    subscribers = new HashSet<WebSocket>();
                    _subscribers.Add(orderId, subscribers);
                }

                subscribers.Add(socket);
            }

            // Register and enqueue the current snapshot under the same lock as Publish.
            if (connection.Outgoing.Writer.TryWrite(OrderSocketMessage.Status(latest)))
            {
                return true;
            }

            RemoveConnectionCore(socket);
        }

        socket.Abort();
        return false;
    }

    public bool Unsubscribe(WebSocket socket, string orderId)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(socket, out Connection? connection) ||
                !connection.Orders.Remove(orderId))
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
            return RemoveConnectionCore(socket);
        }
    }

    public bool QueueMessage(WebSocket socket, OrderSocketMessage message)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(socket, out Connection? connection))
            {
                return false;
            }

            if (connection.Outgoing.Writer.TryWrite(message))
            {
                return true;
            }

            RemoveConnectionCore(socket);
        }

        socket.Abort();
        return false;
    }

    public void Publish(Order order)
    {
        List<WebSocket> failed = [];
        lock (_gate)
        {
            if (_latest.TryGetValue(order.Id, out Order? previous) &&
                previous.Version >= order.Version)
            {
                return;
            }

            _latest[order.Id] = order;
            if (!_subscribers.TryGetValue(order.Id, out HashSet<WebSocket>? subscribers))
            {
                return;
            }

            OrderSocketMessage message = OrderSocketMessage.Status(order);
            foreach (WebSocket socket in subscribers)
            {
                if (!_connections[socket].Outgoing.Writer.TryWrite(message))
                {
                    failed.Add(socket);
                }
            }

            foreach (WebSocket socket in failed)
            {
                RemoveConnectionCore(socket);
            }
        }

        // Slow clients are disconnected instead of blocking advances or dropping updates.
        foreach (WebSocket socket in failed)
        {
            socket.Abort();
        }
    }

    private bool RemoveConnectionCore(WebSocket socket)
    {
        if (!_connections.Remove(socket, out Connection? connection))
        {
            return false;
        }

        foreach (string orderId in connection.Orders)
        {
            RemoveSubscriber(socket, orderId);
        }

        connection.Outgoing.Writer.TryComplete();
        return true;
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

    private sealed class Connection
    {
        public HashSet<string> Orders { get; } = new();

        public Channel<OrderSocketMessage> Outgoing { get; } =
            Channel.CreateBounded<OrderSocketMessage>(new BoundedChannelOptions(OutgoingCapacity)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait,
                AllowSynchronousContinuations = false
            });
    }
}
