# Real-time from server to client: WebSockets

This educational demo tracks an order through `Placed → Preparing → OnTheWay → Delivered` using WebSockets.

WebSockets (`ws://` or encrypted `wss://`) provide a persistent full-duplex connection. In this demo the client establishes a WebSocket over TCP through an HTTP/1.1 upgrade handshake. Once the handshake completes, either side can send messages at any time using WebSocket frames.

The client subscribes to orders and receives server updates on the same bidirectional channel. Order creation and advancement use ordinary HTTP endpoints.

This is the fourth implementation in the series. It uses the same .NET 11 order domain and Expo mobile client so the communication techniques can be compared directly.

The mobile app opens a WebSocket for each active order, applies newer versioned snapshots, and reconnects after interruptions with a capped delay. It closes the connection when the order is delivered or the card unmounts.

## Real-time series

Follow the same order-tracking demo across eight techniques.

- [01 · Short polling](https://github.com/build-with-tayel/realtime-short-polling/blob/dev/README.md)
- [02 · Long polling](https://github.com/build-with-tayel/realtime-long-polling/blob/dev/README.md)
- [03 · Server-Sent Events](https://github.com/build-with-tayel/realtime-sse/blob/dev/README.md)
- **04 · WebSockets (current)**
- [05 · SignalR](https://github.com/build-with-tayel/realtime-signalr/blob/dev/README.md)
- [06 · Azure Web PubSub](https://github.com/build-with-tayel/realtime-managed-pubsub/blob/dev/README.md)
- [07 · gRPC streaming](https://github.com/build-with-tayel/realtime-gRPC/blob/dev/README.md)
- [08 · WebTransport](https://github.com/build-with-tayel/realtime-web-transport/blob/dev/README.md)

## How WebSockets work

The client starts with an HTTP upgrade request to `/ws`. Once the server accepts it with `101 Switching Protocols`, both sides exchange JSON messages over the open connection. Subscribing to an order returns its current snapshot immediately, followed by future status updates.

```mermaid
sequenceDiagram
    participant App as Expo mobile app
    participant API as .NET API
    participant Operator as Demo operator
    App->>API: POST /orders
    API-->>App: 201 Placed, version 0
    App->>API: GET /ws, WebSocket upgrade
    API-->>App: 101 Switching Protocols
    App->>API: subscribe, orderId
    API-->>App: status, version 0
    opt Optional application ping
        App->>API: ping message
        API-->>App: pong message
    end
    Operator->>API: POST /orders/id/advance
    API-->>Operator: 200 Preparing, version 1
    API-->>App: status, version 1
    Note over App,API: Reconnect and resubscribe after interruption
    App->>API: subscribe on new connection
    API-->>App: Current order snapshot
    Operator->>API: Advance to Delivered
    API-->>App: status, version 3
    App->>API: Close WebSocket
    API-->>App: Close response
```

The message contract uses lowercase type discriminators:

| Direction | Example |
|---|---|
| Client → server | `{"type":"subscribe","orderId":"ORD-0001"}` |
| Server → client | `{"type":"status","order":{"id":"ORD-0001","status":"Preparing","updatedAt":"2026-12-25T12:01:00Z","version":1}}` |
| Client → server | `{"type":"ping"}` |
| Server → client | `{"type":"pong"}` |
| Server → client | `{"type":"error","orderId":"ORD-9999","message":"Order not found."}` |

The optional ping/pong messages above are part of the application's JSON protocol and can be exercised by the smoke test or a WebSocket client. The server also uses WebSocket protocol keepalive frames every 30 seconds with a 15-second pong timeout.

## Run the demo locally

### Prerequisites

- .NET SDK 11.0.101 or a compatible 11.0 patch
- Node.js 24 and npm
- Expo Go on a compatible device or simulator, or a local development build

### 1. Start the backend

From the repository root:

```bash
dotnet run --project apps/backend/OrderTracker.csproj
```

Open [health](http://localhost:5064/health) and [Swagger](http://localhost:5064/swagger). The socket endpoint is `ws://localhost:5064/ws`.

### 2. Configure and start Expo

```bash
cd apps/mobile
cp .env.example .env.local
npm ci
```

Set `EXPO_PUBLIC_API_URL` in `.env.local` for your device. The app derives the WebSocket URL using the matching WS or WSS scheme and the `/ws` path.

| Client | API URL | Derived WebSocket URL |
|---|---|---|
| iOS simulator | `http://localhost:5064` | `ws://localhost:5064/ws` |
| Android emulator | `http://10.0.2.2:5064` | `ws://10.0.2.2:5064/ws` |
| Physical device | `http://<computer-LAN-IP>:5064` | `ws://<computer-LAN-IP>:5064/ws` |

Set `EXPO_PUBLIC_WS_URL` separately if the socket is hosted at a different endpoint. For physical devices, use the same trusted local network and start the API with:

```bash
dotnet run --project apps/backend/OrderTracker.csproj --urls http://0.0.0.0:5064
```

From `apps/mobile`:

```bash
npx expo start
```

Open the app in Expo Go or an installed simulator.

### 3. Track an order

1. Tap **Create order** in the mobile app. The order starts at Placed, version 0, and the socket badge shows Connected when the initial snapshot arrives.
2. In Swagger, execute `POST /orders/{id}/advance` with the displayed order ID.
3. Watch the mobile status, version and progress bar update immediately.
4. Repeat until Delivered. The connection closes and the badge becomes Completed.
5. To observe recovery, briefly interrupt the client network before delivery and restore it. The mobile app reconnects with capped backoff and resubscribes to the current snapshot. Restarting the backend clears its in-memory orders, so create a new order if the server was restarted.

### 4. Inspect raw WebSocket messages

Create a separate order in Swagger or with curl:

```bash
curl -fsS -X POST http://localhost:5064/orders
```

From the repository root, run the Node watcher with the returned order ID:

```bash
node scripts/watch-order.mjs ORD-0001
```

Advance the order in Swagger or another terminal:

```bash
curl -fsS -X POST http://localhost:5064/orders/ORD-0001/advance
```

Replace ORD-0001 with your actual ID. Each update appears as a JSON message in the watcher, which closes at Delivered.

To run the automated handshake, addressing and lifecycle checks:

```bash
node scripts/smoke-api.mjs http://localhost:5064 dev
```

### 5. Stop the demo

Press Ctrl+C in the watcher, Expo and backend terminals.

## Video recording

Arrange the mobile simulator, Swagger and backend logs side by side. The documented startup commands use port 5064.

1. Create an order on mobile and show Placed, version 0, with a Connected badge.
2. Start the Node watcher for the same ID to show the raw subscription snapshot. The backend now has two subscribers to the order.
3. Advance the order from Swagger and show both the mobile progress bar and the JSON status message updating.
4. Create a second mobile order and advance only the first. Show that the second card stays unchanged.
5. Briefly interrupt the mobile connection and restore it. Show Reconnecting, then Connected and the recovered snapshot.
6. Advance the first order to Delivered. Show its Completed badge, watcher closure and the decrease in active connection count. Finish the second order and show zero active connections in the backend logs.

## Trade-offs

### Pros

| Advantage | What it means |
|---|---|
| Bidirectional, low-latency messaging | Both peers can send messages independently over the open connection. The demo sends subscriptions, application pings and versioned order updates without a separate HTTP request per message. |
| Low per-message overhead | After the handshake, WebSocket frames have compact headers. Each small unfragmented server frame with a payload of up to 125 bytes has a two-byte base header; a client frame also includes a four-byte masking key. Larger payloads, fragmentation, TCP and TLS add overhead. |
| Native text and binary support | WebSockets can carry UTF-8 JSON, plain text or binary payloads such as Protobuf, audio chunks and game state. The demo uses JSON text messages. |
| Suitable for frequent updates | A persistent socket amortizes connection and HTTP request processing across many messages. It can efficiently carry frequent small updates; actual throughput and CPU usage depend on the application, payload sizes and network conditions. |

References: [WebSocket protocol (RFC 6455)](https://www.rfc-editor.org/rfc/rfc6455.html) and [MDN WebSocket API](https://developer.mozilla.org/en-US/docs/Web/API/WebSockets_API).

### Cons

| Disadvantage | What it means |
|---|---|
| Stateful connections and horizontal scaling | Each socket remains attached to a server instance. Multiple instances need shared application state and cross-instance event routing, for example through a Redis backplane or messaging broker. Affinity can help preserve connection routing when required by the hosting setup. |
| Application-managed reconnection and recovery | The native WebSocket API provides connection events and protocol control frames. Automatic reconnection, subscription restoration, event versions and replay are application responsibilities. A reconnect should recover the latest state or resume a durable event history. |
| Infrastructure and idle timeouts | Proxies, load balancers and some hosting environments restrict persistent connections or WebSocket upgrades. Long-lived connections require a supported hosting path, keepalive handling and compatible timeout settings. |
| HTTP tooling and authentication | HTTP caching and ordinary per-request middleware apply to the opening HTTP request; subsequent application messages need their own validation and authorization. Browser WebSocket constructors have no arbitrary-header option, so authentication may use a secure cookie, short-lived connection credential or an application-level exchange. |
| Backpressure and resource limits | Slow clients can accumulate messages and consume memory. The standard browser WebSocket API lacks automatic receive-side backpressure. The application needs bounded queues, message size limits and a slow-subscriber policy. |

The demo supports multiple subscriptions on the server side, while the mobile app opens one socket per active order. Each connection has a single send loop and a bounded 64-message outgoing queue. A full queue causes slow-subscriber disconnection, and incoming messages are limited to 16 KiB.

The server sends protocol keepalive pings every 30 seconds with a 15-second pong timeout. The mobile client uses exponential reconnect backoff starting at one second and capped at 30 seconds. Resubscribing returns the current snapshot, and the app ignores older or duplicate versions. Durable replay would require a persistent event history.

### Idle traffic versus connection resources

Compare the configured short-polling, long-polling, SSE and WebSocket demos for unchanged active orders. These are illustrative estimates excluding setup, update traffic, reconnects and keepalive frames.

| Metric | Short polling (2 seconds) | Long polling (25 seconds) | SSE | WebSockets |
|---|---:|---:|---:|---:|
| Recurring HTTP requests per minute per unchanged order | 30 | About 2.4 | 0 while connected | 0 while connected |
| Recurring HTTP requests per second for 1,000 active orders | 500 | About 40 | 0 while connected | 0 while connected |
| Persistent resources for 1,000 active orders | Ordinary brief requests | About 1,000 held requests | About 1,000 logical streams | About 1,000 sockets in this mobile design |
| Update delivery | Next poll | Pending wait completes | Server event | Bidirectional message |

The WebSocket keepalive remains active during idle periods. At the configured interval, an idle socket can exchange about two protocol ping/pong pairs per minute. With 1,000 active sockets and a 64-message queue capacity, the server can hold up to 64,000 queued messages across those connections.

The demo keeps orders and subscriptions in memory. Restarting the backend clears order state; horizontal scaling requires shared state and distributed event routing. Watch the active connection count in backend logs to observe held connections and cleanup.

### When to use WebSockets

- Chat and messaging applications.
- Multiplayer games that exchange frequent, reliable messages.
- Collaborative document editing and whiteboards.
- Interactive trading terminals and other applications with frequent two-way updates.

For a simple one-way server-to-client feed, [Server-Sent Events](https://github.com/build-with-tayel/realtime-sse/blob/dev/README.md) can offer a simpler event-stream model. For .NET applications needing hub methods, groups and managed reconnect behavior, consider [SignalR](https://github.com/build-with-tayel/realtime-signalr/blob/dev/README.md).

See [ADR 001](docs/adr-001-use-websockets.md) for the architecture decision.

## Infrastructure

The Bicep entry point and parameters in `infra/` define separate dev, staging and prod environments in East US 2. Each uses a single Linux B1 App Service instance with Always On, WebSockets enabled, HTTPS, health checks, workspace-based Application Insights and 30-day Log Analytics retention. One instance keeps the in-memory order store and socket subscription registry together.

The template exposes the HTTPS API base URL and the WSS endpoint for mobile configuration. The .NET 11 runtime setting is parameterized and its availability must be confirmed in the target region before provisioning. Automatic Azure deployment is disabled.

### Preview staging infrastructure

With an authenticated Azure CLI and the intended subscription selected:

```bash
az deployment sub what-if --location eastus2 --parameters infra/staging.bicepparam
```

See [App Service configuration](https://learn.microsoft.com/en-us/azure/app-service/web-sites-configure) and [Bicep what-if](https://learn.microsoft.com/en-us/azure/azure-resource-manager/bicep/deploy-what-if).

## Continuous integration

Pull requests targeting dev, staging and prod validate Conventional Commit titles, descriptions and the promotion path `feature → dev → staging → prod`. Checks include backend formatting, build, tests, WebSocket smoke tests and NuGet advisories, mobile lint, TypeScript, Expo Doctor, iOS and Android bundles, npm advisories and Bicep compilation. Infrastructure validation also runs on relevant pushes and supports manual dispatch.

## Deployment

The reusable deployment workflow builds and publishes the API, previews and provisions infrastructure, deploys the backend, and runs the same WebSocket smoke checks against its HTTPS and WSS outputs. The dev, staging and prod callers have the `.yml.disabled` suffix.

To configure Azure OpenID Connect (OIDC) for future deployment:

1. Create GitHub environments named `dev`, `staging` and `prod` with appropriate branch restrictions.
2. Create a Microsoft Entra application or user-assigned managed identity with a federated credential per environment. Use issuer `https://token.actions.githubusercontent.com`, audience `api://AzureADTokenExchange` and subject `repo:build-with-tayel/realtime-websockets:environment:<environment>`.
3. Grant the identity the Azure role permissions required for subscription-scoped resource provisioning and App Service publishing.
4. Set the GitHub environment variables `AZURE_CLIENT_ID`, `AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID`.
5. After verifying Azure access, set the repository variable `ENABLE_AZURE_DEPLOYMENT` to `true` and rename the intended environment caller to `.yml`.

See [Azure OIDC authentication](https://learn.microsoft.com/en-us/azure/developer/github/connect-from-azure-openid-connect) for the federation and role assignment steps.
