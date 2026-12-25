# Real-time from server to client: WebSockets

This educational demo tracks an order through `Placed → Preparing → OnTheWay → Delivered` using WebSockets.

A WebSocket connection remains open and lets the client subscribe to orders and receive server updates over the same bidirectional channel. Order creation and advancement will continue to use ordinary HTTP endpoints.

This is the fourth implementation in the series. It uses the same .NET 11 order domain and will use an Expo mobile client so the communication techniques can be compared directly.
