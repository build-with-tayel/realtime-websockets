const [orderId, url = 'ws://localhost:5064/ws'] = process.argv.slice(2);

if (!orderId) {
  console.error('Usage: node scripts/watch-order.mjs <order-id> [websocket-url]');
  process.exit(1);
}

const socket = new WebSocket(url);
let delivered = false;
const timeout = setTimeout(() => {
  console.error('Timed out waiting for delivery.');
  process.exit(1);
}, 120_000);

socket.addEventListener('open', () => {
  socket.send(JSON.stringify({ type: 'subscribe', orderId }));
});

socket.addEventListener('message', ({ data }) => {
  try {
    const message = JSON.parse(data);
    console.log(JSON.stringify(message));

    if (message.type === 'error') {
      process.exitCode = 1;
      socket.close();
    } else if (
      message.type === 'status' &&
      message.order.id === orderId &&
      message.order.status === 'Delivered'
    ) {
      delivered = true;
      socket.close(1000, 'Order delivered');
    }
  } catch (error) {
    console.error('Invalid WebSocket message:', error);
    process.exitCode = 1;
    socket.close();
  }
});

socket.addEventListener('error', () => {
  console.error('WebSocket connection failed.');
  process.exitCode = 1;
});

socket.addEventListener('close', () => {
  clearTimeout(timeout);
  if (!delivered) {
    process.exitCode = 1;
  }
});
