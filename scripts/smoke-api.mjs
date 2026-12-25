import assert from 'node:assert/strict';
import { once } from 'node:events';
import { setTimeout as delay } from 'node:timers/promises';

const [configuredApiUrl, environment, configuredSocketUrl] = process.argv.slice(2);
if (!configuredApiUrl || !['dev', 'staging', 'prod'].includes(environment)) {
  console.error('Usage: node scripts/smoke-api.mjs <api-url> <dev|staging|prod> [websocket-url]');
  process.exit(2);
}

const apiUrl = configuredApiUrl.replace(/\/+$/, '');
const socketUrl = configuredSocketUrl || `${apiUrl.replace(/^http/, 'ws')}/ws`;
const sockets = new Set();
const deadline = setTimeout(() => {
  console.error('WebSocket smoke test exceeded its overall deadline.');
  process.exit(1);
}, 240_000);

async function request(path, expectedStatus, method = 'GET') {
  const response = await fetch(`${apiUrl}${path}`, {
    method,
    signal: AbortSignal.timeout(10_000),
  });
  assert.equal(response.status, expectedStatus, `${method} ${path}`);
  return response;
}

async function waitForHealth() {
  for (let attempt = 0; attempt < 12; attempt++) {
    try {
      const response = await request('/health', 200);
      assert.equal((await response.json()).status, 'Healthy');
      return;
    } catch (error) {
      if (attempt === 11) {
        throw error;
      }
      await delay(5000);
    }
  }
}

async function createOrder() {
  const response = await request('/orders', 201, 'POST');
  const order = await response.json();
  assert.equal(order.status, 'Placed');
  assert.equal(order.version, 0);
  assert.ok(order.id);
  return order;
}

async function advanceOrder(orderId, expectedStatus, expectedVersion) {
  const response = await request(`/orders/${encodeURIComponent(orderId)}/advance`, 200, 'POST');
  const order = await response.json();
  assert.equal(order.id, orderId);
  assert.equal(order.status, expectedStatus);
  assert.equal(order.version, expectedVersion);
  return order;
}

async function connect() {
  const socket = new WebSocket(socketUrl);
  sockets.add(socket);
  const messages = [];
  socket.addEventListener('message', ({ data }) => messages.push(data));
  await once(socket, 'open', { signal: AbortSignal.timeout(10_000) });

  return {
    send(message) {
      socket.send(JSON.stringify(message));
    },
    async receive() {
      if (messages.length === 0) {
        await once(socket, 'message', { signal: AbortSignal.timeout(10_000) });
      }
      return JSON.parse(messages.shift());
    },
    async close() {
      const closed = once(socket, 'close', { signal: AbortSignal.timeout(10_000) });
      socket.close(1000);
      const [event] = await closed;
      assert.equal(event.code, 1000);
      sockets.delete(socket);
    },
  };
}

async function run() {
  await waitForHealth();
  if (environment === 'prod') {
    await request('/openapi/v1.json', 404);
    await request('/swagger/index.html', 404);
  } else {
    const response = await request('/openapi/v1.json', 200);
    const document = await response.json();
    assert.ok(document.paths['/ws'].get.responses['101']);
    assert.ok(document.paths['/ws'].get.responses['400']);
    await request('/swagger/index.html', 200);
  }

  const upgradeError = await request('/ws', 400);
  assert.equal((await upgradeError.json()).title, 'WebSocket upgrade required');

  const order = await createOrder();
  const unrelated = await createOrder();
  const client = await connect();
  client.send({ type: 'subscribe', orderId: order.id });
  assert.deepEqual(await client.receive(), { type: 'status', order });

  // The unrelated order must not produce a message on this subscription.
  await advanceOrder(unrelated.id, 'Preparing', 1);
  client.send({ type: 'ping' });
  assert.deepEqual(await client.receive(), { type: 'pong' });

  for (const [index, status] of ['Preparing', 'OnTheWay', 'Delivered'].entries()) {
    const updated = await advanceOrder(order.id, status, index + 1);
    assert.deepEqual(await client.receive(), { type: 'status', order: updated });
  }

  await client.close();
  await advanceOrder(unrelated.id, 'OnTheWay', 2);
  await advanceOrder(unrelated.id, 'Delivered', 3);
  console.log(`WebSocket smoke checks passed (${environment}): handshake, snapshot, targeting, ping/pong, ordered updates and close.`);
}

try {
  await run();
} catch (error) {
  console.error(error);
  for (const socket of sockets) {
    try {
      socket.close();
    } catch {
      // The smoke test exits even if a failed socket cannot close normally.
    }
  }
  process.exit(1);
} finally {
  clearTimeout(deadline);
}
