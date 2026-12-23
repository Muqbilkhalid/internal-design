/// <reference types="vitest/config" />
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig({
  plugins: [react(), tailwindcss()],
  // Same-origin /api in dev: no CORS needed on the API (port 5189 = local API, see docs/build/m2-verification.md).
  // /hubs: SignalR (p7), needs ws:true for the WebSocket upgrade.
  server: {
    proxy: {
      '/api': { target: process.env.API_PROXY_TARGET ?? 'http://localhost:5189', changeOrigin: true },
      '/hubs': { target: process.env.API_PROXY_TARGET ?? 'http://localhost:5189', changeOrigin: true, ws: true },
    },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'], // e2e/*.spec.ts belong to Playwright
    css: false,
    // jsdom + userEvent flows are slow when every file runs in parallel; 5 s default caused load flakes (p5 M3).
    testTimeout: 20000,
    // jsdom suites time out at random under full parallelism on this server (p5 M3 review): cap the workers.
    maxWorkers: 2,
  },
});
