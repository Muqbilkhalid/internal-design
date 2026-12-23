import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach, beforeEach } from 'vitest';
import { setRealtime } from '../features/chat/realtime';

// No test opens a real SignalR connection; chat tests install their own fake hub.
beforeEach(() => {
  setRealtime({ subscribe: () => () => undefined, join: async () => undefined, leave: async () => undefined, stop: async () => undefined });
});

afterEach(() => {
  cleanup();
  localStorage.clear();
});
