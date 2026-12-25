using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrderTracker.Contracts.WebSockets;
using OrderTracker.Models.Orders;
using OrderTracker.Services.WebSockets;

namespace OrderTracker.Api.Tests;

public sealed class OrderSocketEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly JsonSerializerOptions _options;

    public OrderSocketEndpointTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        _options = factory.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
    }

    [Fact]
    public async Task ConnectSubscribeAdvanceReceiveAndClose()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        CancellationToken token = deadline.Token;
        using HttpClient client = _factory.CreateClient();
        using HttpResponseMessage created = await client.PostAsync("/orders", null, token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Order? order = JsonSerializer.Deserialize<Order>(await created.Content.ReadAsStringAsync(token), _options);
        Assert.NotNull(order);

        WebSocketSubscriptionRegistry registry = _factory.Services.GetRequiredService<WebSocketSubscriptionRegistry>();
        using WebSocket socket = await _factory.Server.CreateWebSocketClient()
            .ConnectAsync(new Uri("ws://localhost/ws"), token);
        await SendAsync(socket, OrderSocketMessage.Subscribe(order.Id), token);
        Assert.Equal(OrderSocketMessage.Status(order), await ReceiveAsync(socket, token));
        Assert.Equal(1, registry.ConnectionCount);

        OrderStatus[] statuses = [OrderStatus.Preparing, OrderStatus.OnTheWay, OrderStatus.Delivered];
        for (int index = 0; index < statuses.Length; index++)
        {
            using HttpResponseMessage advanced = await client.PostAsync($"/orders/{order.Id}/advance", null, token);
            Assert.Equal(HttpStatusCode.OK, advanced.StatusCode);
            Order? updated = JsonSerializer.Deserialize<Order>(await advanced.Content.ReadAsStringAsync(token), _options);
            Assert.NotNull(updated);
            Assert.Equal(statuses[index], updated.Status);
            Assert.Equal(index + 1, updated.Version);
            Assert.Equal(OrderSocketMessage.Status(updated), await ReceiveAsync(socket, token));
        }

        await SendAsync(socket, OrderSocketMessage.Ping(), token);
        Assert.Equal(OrderSocketMessage.Pong(), await ReceiveAsync(socket, token));
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Test complete", token);

        while (registry.ConnectionCount != 0)
        {
            await Task.Delay(10, token);
        }
        Assert.Empty(registry.GetSubscribers(order.Id));
    }

    [Fact]
    public async Task OrdinaryHttpRequest_RequiresUpgrade()
    {
        using HttpClient client = _factory.CreateClient();
        using HttpResponseMessage response = await client.GetAsync("/ws");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("WebSocket upgrade required", problem.RootElement.GetProperty("title").GetString());
    }

    private Task SendAsync(WebSocket socket, OrderSocketMessage message, CancellationToken token)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(message, _options);
        return socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
    }

    private async Task<OrderSocketMessage> ReceiveAsync(WebSocket socket, CancellationToken token)
    {
        byte[] buffer = new byte[4096];
        using var message = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            Assert.Equal(WebSocketMessageType.Text, result.MessageType);
            message.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        OrderSocketMessage? decoded = JsonSerializer.Deserialize<OrderSocketMessage>(message.ToArray(), _options);
        Assert.NotNull(decoded);
        return decoded;
    }
}
