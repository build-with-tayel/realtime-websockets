const configuredApiUrl = process.env.EXPO_PUBLIC_API_URL;

if (!configuredApiUrl) {
  throw new Error(
    'EXPO_PUBLIC_API_URL is required. Copy .env.example to .env.local and set a URL your device can reach.',
  );
}

const apiUrl = new URL(configuredApiUrl);
if (!['http:', 'https:'].includes(apiUrl.protocol) || apiUrl.search || apiUrl.hash) {
  throw new Error('EXPO_PUBLIC_API_URL must be an HTTP(S) base URL without a query or fragment.');
}

const apiBaseUrl = apiUrl.toString().replace(/\/+$/, '');
const defaultSocketUrl = `${apiBaseUrl.replace(/^http/, 'ws')}/ws`;
const socketUrl = new URL(process.env.EXPO_PUBLIC_WS_URL || defaultSocketUrl);

if (!['ws:', 'wss:'].includes(socketUrl.protocol) || socketUrl.hash) {
  throw new Error('EXPO_PUBLIC_WS_URL must be a WS(S) endpoint without a fragment.');
}

export const config = {
  apiBaseUrl,
  socketUrl: socketUrl.toString(),
} as const;
