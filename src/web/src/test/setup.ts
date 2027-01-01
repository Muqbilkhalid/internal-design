import '@testing-library/jest-dom/vitest';
import { cleanup, configure } from '@testing-library/react';
import { afterEach, beforeEach } from 'vitest';
import { setRealtime } from '../features/chat/realtime';

// findBy*/waitFor wait 1 s by default; a busy runner (GitHub CI, or this server under load) can be slower.
// Only failing waits get longer; passing ones return as soon as the condition holds.
configure({ asyncUtilTimeout: 5000 });

// No test opens a real SignalR connection; chat tests install their own fake hub.
beforeEach(() => {
  setRealtime({ subscribe: () => () => undefined, join: async () => undefined, leave: async () => undefined, stop: async () => undefined });
});

afterEach(() => {
  cleanup();
  localStorage.clear();
});
