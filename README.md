# Real-time from server to client: WebSockets

This educational demo tracks an order through `Placed → Preparing → OnTheWay → Delivered` using WebSockets.

A WebSocket connection remains open and lets the client subscribe to orders and receive server updates over the same bidirectional channel. Order creation and advancement will continue to use ordinary HTTP endpoints.

This is the fourth implementation in the series. It uses the same .NET 11 order domain and Expo mobile client so the communication techniques can be compared directly.

The mobile app opens a WebSocket for each active order, applies newer versioned snapshots, and reconnects after interruptions with a capped delay. It closes the connection when the order is delivered or the card unmounts.

## Infrastructure

The Bicep entry point and parameters in `infra/` define separate dev, staging and prod resource groups in East US 2. Automatic Azure deployment is disabled.
