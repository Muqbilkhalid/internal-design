import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

// Fake SignalR connection: `start` outcomes are queued per test (B4-BUG-05).
const h = vi.hoisted(() => ({ outcomes: [] as Array<'ok' | 'fail'>, starts: 0 }));

import { HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr';
import { createRealtime } from '../features/chat/realtime';

class FakeConn {
  state = 'Disconnected';
  on() {}
  onreconnected() {}
  invoke = vi.fn().mockResolvedValue(undefined);
  stop = vi.fn().mockResolvedValue(undefined);
  start = () => {
    h.starts += 1;
    if ((h.outcomes.shift() ?? 'ok') === 'fail') return Promise.reject(new Error('no token'));
    this.state = HubConnectionState.Connected;
    return Promise.resolve();
  };
}


describe('realtime subscribe', () => {
  beforeEach(() => {
    h.outcomes = [];
    h.starts = 0;
    vi.useFakeTimers();
    vi.spyOn(HubConnectionBuilder.prototype, 'build').mockImplementation(() => new FakeConn() as never);
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it('fires `connected` once the start succeeds', async () => {
    const rt = createRealtime('http://x/hub');
    const connected = vi.fn();
    rt.subscribe({ connected });
    await vi.advanceTimersByTimeAsync(0);
    expect(connected).toHaveBeenCalledTimes(1);
  });

  it('retries a failed start and then fires `connected`', async () => {
    h.outcomes = ['fail', 'fail', 'ok'];
    const rt = createRealtime('http://x/hub');
    const connected = vi.fn();
    rt.subscribe({ connected });
    await vi.advanceTimersByTimeAsync(0);
    expect(connected).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1000); // retry 1 fails
    await vi.advanceTimersByTimeAsync(2000); // retry 2 succeeds
    expect(h.starts).toBe(3);
    expect(connected).toHaveBeenCalledTimes(1);
  });

  it('gives up after 5 retries', async () => {
    h.outcomes = Array(10).fill('fail');
    const rt = createRealtime('http://x/hub');
    rt.subscribe({});
    await vi.advanceTimersByTimeAsync(60_000);
    expect(h.starts).toBe(6);
  });

  it('stops retrying after unsubscribe', async () => {
    h.outcomes = Array(10).fill('fail');
    const rt = createRealtime('http://x/hub');
    const off = rt.subscribe({});
    await vi.advanceTimersByTimeAsync(0);
    off();
    await vi.advanceTimersByTimeAsync(60_000);
    expect(h.starts).toBe(1);
  });
});
