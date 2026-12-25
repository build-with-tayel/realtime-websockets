using System.Globalization;
using OrderTracker.Interfaces.Orders;
using OrderTracker.Models.Orders;
using OrderTracker.Services.WebSockets;

namespace OrderTracker.Services.Orders;

public sealed class InMemoryOrderStore(WebSocketSubscriptionRegistry registry) : IOrderStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Order> _orders = new();
    private long _nextId;

    public Order Create()
    {
        lock (_gate)
        {
            var order = new Order(
                $"ORD-{(++_nextId).ToString("D4", CultureInfo.InvariantCulture)}",
                OrderStatus.Placed,
                DateTimeOffset.UtcNow,
                0);

            _orders.Add(order.Id, order);
            registry.Publish(order);
            return order;
        }
    }

    public bool TryGet(string id, out Order? order)
    {
        lock (_gate)
        {
            return _orders.TryGetValue(id, out order);
        }
    }

    public bool TryAdvance(string id, out Order? order)
    {
        lock (_gate)
        {
            if (!_orders.TryGetValue(id, out Order? current))
            {
                order = null;
                return false;
            }

            if (current.Status is OrderStatus.Delivered)
            {
                order = current;
                return true;
            }

            order = current with
            {
                Status = current.Status + 1,
                UpdatedAt = DateTimeOffset.UtcNow,
                Version = current.Version + 1
            };

            _orders[id] = order;
            // Queue updates in version order while the store lock is held.
            registry.Publish(order);
            return true;
        }
    }
}
