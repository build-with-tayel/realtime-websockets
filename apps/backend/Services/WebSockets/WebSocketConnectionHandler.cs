using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using OrderTracker.Contracts.WebSockets;

namespace OrderTracker.Services.WebSockets;

public sealed class WebSocketConnectionHandler(
    WebSocketSubscriptionRegistry registry,
    IOptions<JsonOptions> jsonOptions,
    IHostApplicationLifetime applicationLifetime,
    ILogger<WebSocketConnectionHandler> logger)
{
    private const int MaximumMessageBytes = 16 * 1024;

    public async Task RunAsync(WebSocket socket, CancellationToken requestAborted)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            requestAborted, applicationLifetime.ApplicationStopping);
        CancellationToken token = cancellation.Token;

        registry.Register(socket);
        logger.LogInformation("WebSocket connected. Active connections: {Count}.", registry.ConnectionCount);

        Task sender = SendAsync(socket, registry.GetOutgoingMessages(socket), token);
        Task<SocketClose> receiver = ReceiveAsync(socket, token);
        SocketClose? close = null;

        try
        {
            Task completed = await Task.WhenAny(sender, receiver);
            if (completed == receiver)
            {
                close = await receiver;
            }
            else
            {
                await sender;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || socket.State == WebSocketState.Aborted)
        {
        }
        catch (WebSocketException exception)
        {
            logger.LogDebug(exception, "WebSocket disconnected.");
        }
        finally
        {
            registry.RemoveConnection(socket);
            await cancellation.CancelAsync();

            try
            {
                await Task.WhenAll(sender, receiver);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (WebSocketException exception)
            {
                logger.LogDebug(exception, "WebSocket stopped.");
            }
            finally
            {
                await CloseAsync(socket, close);
                logger.LogInformation("WebSocket disconnected. Active connections: {Count}.", registry.ConnectionCount);
            }
        }
    }

    private async Task SendAsync(
        WebSocket socket,
        ChannelReader<OrderSocketMessage> outgoing,
        CancellationToken cancellationToken)
    {
        await foreach (OrderSocketMessage message in outgoing.ReadAllAsync(cancellationToken))
        {
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message, jsonOptions.Value.SerializerOptions);
            // The single reader is the only writer to the WebSocket.
            await socket.SendAsync(payload.AsMemory(), WebSocketMessageType.Text, true, cancellationToken);
        }
    }

    private async Task<SocketClose> ReceiveAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[4096];

        while (!cancellationToken.IsCancellationRequested)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return new SocketClose(
                        result.CloseStatus ?? WebSocketCloseStatus.NormalClosure,
                        result.CloseStatusDescription);
                }

                if (result.MessageType != WebSocketMessageType.Text)
                {
                    return new SocketClose(WebSocketCloseStatus.InvalidMessageType, "Text messages only.");
                }

                if (message.Length + result.Count > MaximumMessageBytes)
                {
                    return new SocketClose(WebSocketCloseStatus.MessageTooBig, "Message exceeds 16 KiB.");
                }

                message.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            HandleMessage(socket, message.ToArray());
        }

        return new SocketClose(WebSocketCloseStatus.NormalClosure, null);
    }

    private void HandleMessage(WebSocket socket, byte[] payload)
    {
        OrderSocketMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<OrderSocketMessage>(payload, jsonOptions.Value.SerializerOptions);
        }
        catch (JsonException)
        {
            registry.QueueMessage(socket, OrderSocketMessage.Error("Invalid JSON message."));
            return;
        }

        switch (message?.Type)
        {
            case OrderSocketMessage.SubscribeType:
                if (string.IsNullOrWhiteSpace(message.OrderId))
                {
                    registry.QueueMessage(socket, OrderSocketMessage.Error("An orderId is required."));
                }
                else if (!registry.Subscribe(socket, message.OrderId))
                {
                    registry.QueueMessage(socket, OrderSocketMessage.Error("Order not found.", message.OrderId));
                }
                break;
            case OrderSocketMessage.PingType:
                registry.QueueMessage(socket, OrderSocketMessage.Pong());
                break;
            default:
                registry.QueueMessage(socket, OrderSocketMessage.Error("Unsupported message type."));
                break;
        }
    }

    private static async Task CloseAsync(WebSocket socket, SocketClose? close)
    {
        if (close is not null && socket.State is (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await socket.CloseOutputAsync(close.Status, close.Description, timeout.Token);
                return;
            }
            catch (OperationCanceledException)
            {
            }
            catch (WebSocketException)
            {
            }
        }

        if (socket.State is not (WebSocketState.Closed or WebSocketState.Aborted))
        {
            socket.Abort();
        }
    }

    private sealed record SocketClose(WebSocketCloseStatus Status, string? Description);
}
