using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrderTracker.Contracts.WebSockets;
using OrderTracker.Models.Orders;

namespace OrderTracker.Api.Tests;

public sealed class OrderSocketMessageTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly JsonSerializerOptions _options;

    public OrderSocketMessageTests(WebApplicationFactory<Program> factory)
    {
        _options = factory.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
    }

    [Fact]
    public void Subscribe_UsesTypeAndOrderId()
    {
        const string json = """{"type":"subscribe","orderId":"ORD-0001"}""";
        AssertContract(OrderSocketMessage.Subscribe("ORD-0001"), json);

        OrderSocketMessage? message = JsonSerializer.Deserialize<OrderSocketMessage>(json, _options);
        Assert.Equal(OrderSocketMessage.Subscribe("ORD-0001"), message);
    }

    [Fact]
    public void Status_ContainsVersionedOrderWithStringStatus()
    {
        var order = new Order(
            "ORD-0001", OrderStatus.Preparing,
            new DateTimeOffset(2026, 12, 25, 12, 1, 0, TimeSpan.Zero), 1);
        const string json = """
            {"type":"status","order":{"id":"ORD-0001","status":"Preparing","updatedAt":"2026-12-25T12:01:00+00:00","version":1}}
            """;

        AssertContract(OrderSocketMessage.Status(order), json);
        Assert.Equal(OrderSocketMessage.Status(order),
            JsonSerializer.Deserialize<OrderSocketMessage>(json, _options));
    }

    [Fact]
    public void Error_IncludesMessageAndOptionalOrderId()
    {
        AssertContract(OrderSocketMessage.Error("Invalid JSON message."),
            """{"type":"error","message":"Invalid JSON message."}""");
        AssertContract(OrderSocketMessage.Error("Order not found.", "ORD-9999"),
            """{"type":"error","orderId":"ORD-9999","message":"Order not found."}""");
    }

    [Fact]
    public void PingAndPong_OnlyContainType()
    {
        AssertContract(OrderSocketMessage.Ping(), """{"type":"ping"}""");
        AssertContract(OrderSocketMessage.Pong(), """{"type":"pong"}""");
        Assert.Equal(OrderSocketMessage.Ping(),
            JsonSerializer.Deserialize<OrderSocketMessage>("""{"type":"ping"}""", _options));
    }

    private void AssertContract(OrderSocketMessage message, string expected)
    {
        JsonNode? actual = JsonSerializer.SerializeToNode(message, _options);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual),
            $"Expected {expected}, received {actual?.ToJsonString()}");
    }
}
