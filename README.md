# Real-time from server to client: WebSockets

This educational demo tracks an order through `Placed → Preparing → OnTheWay → Delivered` using WebSockets.

A WebSocket connection remains open and lets the client subscribe to orders and receive server updates over the same bidirectional channel. Order creation and advancement will continue to use ordinary HTTP endpoints.

This is the fourth implementation in the series. It uses the same .NET 11 order domain and Expo mobile client so the communication techniques can be compared directly.

The mobile app opens a WebSocket for each active order, applies newer versioned snapshots, and reconnects after interruptions with a capped delay. It closes the connection when the order is delivered or the card unmounts.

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

Pull requests targeting dev, staging and prod validate Conventional Commit titles, descriptions and the promotion path `feature → dev → staging → prod`. Checks include backend formatting, build, tests and NuGet advisories, mobile lint, TypeScript, Expo Doctor, iOS and Android bundles, npm advisories and Bicep compilation. Infrastructure validation also runs on relevant pushes and supports manual dispatch.
