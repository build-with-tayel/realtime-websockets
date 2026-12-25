using System.Net.WebSockets;
using OrderTracker.Services.WebSockets;

namespace OrderTracker.Endpoints.WebSockets;

public static class OrderSocketEndpoint
{
    public static IEndpointRouteBuilder MapOrderSocketEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/ws", HandleAsync)
            .WithName("OrderSocket")
            .WithSummary("Connect to order updates")
            .WithDescription("Upgrades the request to a WebSocket for order subscriptions and status messages.")
            .WithTags("WebSockets")
            .Produces(StatusCodes.Status101SwitchingProtocols)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        return endpoints;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, WebSocketConnectionHandler handler)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "WebSocket upgrade required",
                detail: "Connect to /ws using a WebSocket client.");
        }

        using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
        await handler.RunAsync(socket, context.RequestAborted);
        return TypedResults.Empty;
    }
}
