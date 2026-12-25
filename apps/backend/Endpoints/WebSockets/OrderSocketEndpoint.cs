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
            .WithDescription("""
                Opens a bidirectional WebSocket using an HTTP upgrade. A successful handshake returns 101 Switching Protocols; an ordinary HTTP request returns 400.

                Create an order with POST /orders, then connect to ws://localhost:5064/ws (use wss:// when hosted over HTTPS). Swagger UI can create and advance orders, while a WebSocket client exchanges the messages.

                **Client messages**

                ```json
                {"type":"subscribe","orderId":"ORD-0001"}
                {"type":"ping"}
                ```

                **Server messages**

                ```json
                {"type":"status","order":{"id":"ORD-0001","status":"Preparing","updatedAt":"2026-12-25T12:01:00Z","version":1}}
                {"type":"error","orderId":"ORD-9999","message":"Order not found."}
                {"type":"pong"}
                ```

                A subscription sends the current snapshot, followed by newer versions for that order. A connection may subscribe to multiple orders. Messages are UTF-8 JSON text, limited to 16 KiB. The server sends protocol keepalive pings every 30 seconds and expects a pong within 15 seconds.

                From the repository root, run this watcher with Node.js 24 or later:

                ```bash
                node scripts/watch-order.mjs ORD-0001
                ```

                Replace ORD-0001 with the ID returned by POST /orders. Advance the order in Swagger and observe the incoming status messages. The watcher closes when the order reaches Delivered.
                """)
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
