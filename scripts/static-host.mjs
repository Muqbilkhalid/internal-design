// Local static host for the built web app (p2 M5, local staging only; the cloud uses nginx, src/web/nginx.conf).
// Node built-ins only, so it never loads or locks src/web/node_modules.
// Usage: node scripts/static-host.mjs --dir <dist> --port 5301 --api http://localhost:5300
// Serves files, falls back to index.html for SPA routes, and proxies /api, /hubs and /health to the API (same origin).
import http from 'node:http';
import net from 'node:net';
import fs from 'node:fs';
import path from 'node:path';

const arg = (name, fallback) => {
  const i = process.argv.indexOf(`--${name}`);
  return i > 0 ? process.argv[i + 1] : fallback;
};
const root = path.resolve(arg('dir', '.'));
const port = Number(arg('port', '5301'));
const api = new URL(arg('api', 'http://localhost:5300'));
const types = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
  '.svg': 'image/svg+xml', '.png': 'image/png', '.jpg': 'image/jpeg', '.ico': 'image/x-icon', '.webp': 'image/webp',
  '.woff2': 'font/woff2', '.woff': 'font/woff', '.txt': 'text/plain; charset=utf-8', '.webmanifest': 'application/manifest+json',
};

function proxy(req, res) {
  const upstream = http.request(
    { hostname: api.hostname, port: api.port, path: req.url, method: req.method, headers: { ...req.headers, host: api.host } },
    (r) => { res.writeHead(r.statusCode ?? 502, r.headers); r.pipe(res); },
  );
  upstream.on('error', () => { if (!res.headersSent) res.writeHead(502); res.end('API unreachable'); });
  req.pipe(upstream);
}

function serveFile(res, file, cache) {
  res.writeHead(200, { 'Content-Type': types[path.extname(file).toLowerCase()] ?? 'application/octet-stream', 'Cache-Control': cache });
  fs.createReadStream(file).pipe(res);
}

const server = http.createServer((req, res) => {
  const url = new URL(req.url ?? '/', 'http://local');
  if (/^\/(api|hubs|health)(\/|$)/.test(url.pathname)) return proxy(req, res);
  if (req.method !== 'GET' && req.method !== 'HEAD') { res.writeHead(405); return res.end(); }
  const file = path.join(root, decodeURIComponent(url.pathname));
  if (file.startsWith(root + path.sep) && fs.existsSync(file) && fs.statSync(file).isFile()) {
    return serveFile(res, file, url.pathname.startsWith('/assets/') ? 'public, max-age=31536000, immutable' : 'no-cache');
  }
  if (url.pathname.startsWith('/assets/')) { res.writeHead(404); return res.end(); }
  return serveFile(res, path.join(root, 'index.html'), 'no-cache'); // SPA route
});
// WebSocket upgrade for /hubs (SignalR): pipe the raw socket to the API.
server.on('upgrade', (req, socket, head) => {
  if (!/^\/hubs(\/|\?|$)/.test(req.url ?? '')) return socket.destroy();
  const up = net.connect(Number(api.port || 80), api.hostname, () => {
    const lines = [`${req.method} ${req.url} HTTP/1.1`, ...Object.entries({ ...req.headers, host: api.host }).map(([k, v]) => `${k}: ${v}`), '', ''];
    up.write(lines.join('\r\n'));
    if (head.length) up.write(head);
    socket.pipe(up).pipe(socket);
  });
  up.on('error', () => socket.destroy());
  socket.on('error', () => up.destroy());
});
server.listen(port, 'localhost', () => console.log(`static-host: ${root} on http://localhost:${port}, /api -> ${api.origin}`));
