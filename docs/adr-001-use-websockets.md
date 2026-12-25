# ADR 001: Use WebSockets

**Status:** Accepted

## Context

The order tracker needs timely server updates and a way for clients to send subscription and control messages over an established connection.

## Decision

Use a WebSocket at `/ws` with versioned JSON order snapshots and explicit subscribe, status, error, ping and pong messages. Keep order creation and advancement on HTTP endpoints. Serialize outgoing sends, bound each connection's queue and reconnect after interruptions.

## Consequences

Updates arrive promptly, and the same connection supports both client and server messages. The application owns the protocol, connection lifecycle, validation, backpressure and recovery behavior. Horizontal scaling requires shared state and event routing.
