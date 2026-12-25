using System.Text.Json.Serialization;
using OrderTracker.Models.Orders;

namespace OrderTracker.Contracts.WebSockets;

public sealed record OrderSocketMessage(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("orderId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OrderId = null,
    [property: JsonPropertyName("order"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Order? Order = null,
    [property: JsonPropertyName("message"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Message = null)
{
    public const string SubscribeType = "subscribe";
    public const string StatusType = "status";
    public const string ErrorType = "error";
    public const string PingType = "ping";
    public const string PongType = "pong";

    public static OrderSocketMessage Subscribe(string orderId) => new(SubscribeType, OrderId: orderId);

    public static OrderSocketMessage Status(Order order) => new(StatusType, Order: order);

    public static OrderSocketMessage Error(string message, string? orderId = null) =>
        new(ErrorType, OrderId: orderId, Message: message);

    public static OrderSocketMessage Ping() => new(PingType);

    public static OrderSocketMessage Pong() => new(PongType);
}
