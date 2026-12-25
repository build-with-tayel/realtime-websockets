using System.Net.WebSockets;
using System.Threading.Channels;
using OrderTracker.Contracts.WebSockets;
using OrderTracker.Models.Orders;
using OrderTracker.Services.WebSockets;

namespace OrderTracker.Api.Tests;

public sealed class WebSocketSubscriptionRegistryTests
{
    [Fact]
    public void Publish_OnlyQueuesUpdatesForMatchingSubscriptions()
    {
        var registry = new WebSocketSubscriptionRegistry();
        var first = new Order("ORD-0001", OrderStatus.Placed, DateTimeOffset.UtcNow, 0);
        var second = first with { Id = "ORD-0002" };
        registry.Publish(first);
        registry.Publish(second);

        using var firstSocket = new ClientWebSocket();
        using var bothSocket = new ClientWebSocket();
        using var secondSocket = new ClientWebSocket();
        Assert.True(registry.Register(firstSocket));
        Assert.True(registry.Register(bothSocket));
        Assert.True(registry.Register(secondSocket));
        Assert.True(registry.Subscribe(firstSocket, first.Id));
        Assert.True(registry.Subscribe(bothSocket, first.Id));
        Assert.True(registry.Subscribe(bothSocket, second.Id));
        Assert.True(registry.Subscribe(secondSocket, second.Id));

        ChannelReader<OrderSocketMessage> firstQueue = registry.GetOutgoingMessages(firstSocket);
        ChannelReader<OrderSocketMessage> bothQueue = registry.GetOutgoingMessages(bothSocket);
        ChannelReader<OrderSocketMessage> secondQueue = registry.GetOutgoingMessages(secondSocket);
        AssertSnapshot(firstQueue, first);
        AssertSnapshot(bothQueue, first);
        AssertSnapshot(bothQueue, second);
        AssertSnapshot(secondQueue, second);

        // Repeating a subscription sends a snapshot but must not duplicate future updates.
        Assert.True(registry.Subscribe(firstSocket, first.Id));
        AssertSnapshot(firstQueue, first);
        Order updated = first with { Status = OrderStatus.Preparing, Version = 1 };
        registry.Publish(updated);
        registry.Publish(updated);
        registry.Publish(first);

        AssertSnapshot(firstQueue, updated);
        AssertSnapshot(bothQueue, updated);
        Assert.False(firstQueue.TryRead(out _));
        Assert.False(bothQueue.TryRead(out _));
        Assert.False(secondQueue.TryRead(out _));
        Assert.Equal(2, registry.GetSubscribers(first.Id).Length);
    }

    [Fact]
    public void RemoveConnection_ClearsEverySubscriptionAndCompletesQueue()
    {
        var registry = new WebSocketSubscriptionRegistry();
        var first = new Order("ORD-0001", OrderStatus.Placed, DateTimeOffset.UtcNow, 0);
        var second = first with { Id = "ORD-0002" };
        registry.Publish(first);
        registry.Publish(second);
        using var socket = new ClientWebSocket();

        Assert.True(registry.Register(socket));
        Assert.True(registry.Subscribe(socket, first.Id));
        Assert.True(registry.Subscribe(socket, second.Id));
        ChannelReader<OrderSocketMessage> outgoing = registry.GetOutgoingMessages(socket);
        AssertSnapshot(outgoing, first);
        AssertSnapshot(outgoing, second);

        Assert.True(registry.RemoveConnection(socket));
        Assert.False(registry.RemoveConnection(socket));
        Assert.Empty(registry.GetSubscribers(first.Id));
        Assert.Empty(registry.GetSubscribers(second.Id));
        Assert.Equal(0, registry.ConnectionCount);
        Assert.True(outgoing.Completion.IsCompletedSuccessfully);
        Assert.False(registry.Subscribe(socket, first.Id));
    }

    [Fact]
    public void QueueOverflow_RemovesSlowConnectionAndKeepsOtherSubscribers()
    {
        var registry = new WebSocketSubscriptionRegistry();
        var order = new Order("ORD-0001", OrderStatus.Placed, DateTimeOffset.UtcNow, 0);
        registry.Publish(order);
        using var slow = new ClientWebSocket();
        using var healthy = new ClientWebSocket();
        Assert.True(registry.Register(slow));
        Assert.True(registry.Register(healthy));
        Assert.True(registry.Subscribe(slow, order.Id));
        Assert.True(registry.Subscribe(healthy, order.Id));
        ChannelReader<OrderSocketMessage> healthyQueue = registry.GetOutgoingMessages(healthy);
        AssertSnapshot(healthyQueue, order);

        // The initial snapshot already occupies one of the 64 slots.
        for (int index = 0; index < 63; index++)
        {
            Assert.True(registry.QueueMessage(slow, OrderSocketMessage.Pong()));
        }

        Order updated = order with { Status = OrderStatus.Preparing, Version = 1 };
        registry.Publish(updated);
        Assert.Equal(1, registry.ConnectionCount);
        Assert.Equal([healthy], registry.GetSubscribers(order.Id));
        AssertSnapshot(healthyQueue, updated);
        Assert.False(registry.QueueMessage(slow, OrderSocketMessage.Pong()));
    }

    private static void AssertSnapshot(ChannelReader<OrderSocketMessage> reader, Order expected)
    {
        Assert.True(reader.TryRead(out OrderSocketMessage? message));
        Assert.Equal(OrderSocketMessage.Status(expected), message);
    }
}
