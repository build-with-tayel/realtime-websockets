# Real-time from server to client: WebSockets

This educational demo tracks an order through `Placed → Preparing → OnTheWay → Delivered` using WebSockets.

A WebSocket connection remains open and lets the client subscribe to orders and receive server updates over the same bidirectional channel. Order creation and advancement use ordinary HTTP endpoints.

This is the fourth implementation in the series. It uses the same .NET 11 order domain and Expo mobile client so the communication techniques can be compared directly.

The mobile app opens a WebSocket for each active order, applies newer versioned snapshots, and reconnects after interruptions with a capped delay. It closes the connection when the order is delivered or the card unmounts.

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

| Benefit or cost | What it means in this demo |
|---|---|
| Bidirectional transport | The client can send subscriptions and application ping messages on the same connection that carries server updates. The app defines the JSON contract, validation and error behavior. |
| Low update latency | A connected subscriber receives each new version when the store publishes it, subject to network and processing latency. |
| Fewer idle requests | A client tracking one order opens one socket and receives the initial snapshot. It avoids the 30 requests per minute of two-second short polling and the roughly 2.4 idle waits per minute of 25-second long polling. |
| Connection lifecycle | The app uses one connection per active order, starting at creation and closing at delivery or unmount. The server supports multiple order subscriptions on one socket, which a larger client could use to reduce connection count. |
| Keepalive | The server sends protocol pings every 30 seconds and waits up to 15 seconds for a pong. These frames maintain idle connections and help detect lost peers. |
| Reconnection | The client retries with a one-second initial delay and exponential backoff capped at 30 seconds. A new subscription returns the latest snapshot, and the UI ignores older or duplicate versions. Missed intermediate versions are not replayed. |
| Backpressure | Each connection has a 64-message outgoing queue and a single send loop. The registry disconnects a slow subscriber when its queue fills, keeping order advancement and other connections independent. Incoming messages are limited to 16 KiB. |
| Scale and state | 1,000 active orders can create roughly 1,000 open connections in this mobile design, with up to 64,000 queued messages across those connections. Scaling across instances would require shared order state and distributed event routing. |

The demo keeps orders and subscriptions in memory, so a backend restart loses both. Automatic reconnection restores transport connectivity; the previous order is unavailable until a new one is created. Watch the active connection count in backend logs to see the cost of held sockets and the effect of cleanup.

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
