import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError, request } from './client';

// request() must behave the same whether it goes over fetch (browser, desktop) or the Android bridge.
let calls: unknown[][];
beforeEach(() => {
  calls = [];
  vi.stubGlobal('window', { dispatchEvent: vi.fn() });
});
afterEach(() => vi.unstubAllGlobals());

function useBridge(reply: { status: number; statusText?: string; body: string }) {
  (window as unknown as Record<string, unknown>).HybridWebView = {
    InvokeDotNet: async (method: string, args: unknown[]) => {
      calls.push([method, ...args]);
      return JSON.stringify({ statusText: '', ...reply });
    },
  };
}

describe('request over the Android bridge', () => {
  it('sends method, path and JSON body to the C# Request method and parses the answer', async () => {
    useBridge({ status: 200, body: '{"id":"p1"}' });
    const result = await request<{ id: string }>('POST', '/profiles', { displayName: 'A' });
    expect(result).toEqual({ id: 'p1' });
    expect(calls).toEqual([['Request', 'POST', '/profiles', '{"displayName":"A"}']]);
  });

  it('passes no body as null and turns 204 into null', async () => {
    useBridge({ status: 204, body: '' });
    expect(await request('DELETE', '/profiles/p1')).toBeNull();
    expect(calls[0][3]).toBeNull();
  });

  it('turns problem details into a readable ApiError', async () => {
    useBridge({ status: 409, body: '{"title":"Request could not be completed","detail":"Generate a plan before logging workouts."}' });
    const error = (await request('POST', '/workouts', {}).catch((e: unknown) => e)) as ApiError;
    expect(error).toBeInstanceOf(ApiError);
    expect(error.status).toBe(409);
    expect(error.message).toBe('Request could not be completed: Generate a plan before logging workouts.');
  });
});

describe('request over fetch', () => {
  it('is used when there is no bridge', async () => {
    const fetchMock = vi.fn(async () => ({ status: 200, statusText: 'OK', text: async () => '[1]' }));
    vi.stubGlobal('fetch', fetchMock);
    expect(await request<number[]>('GET', '/profiles')).toEqual([1]);
    expect(fetchMock).toHaveBeenCalledWith('/api/profiles', expect.objectContaining({ method: 'GET' }));
  });
});

describe('Android-only calls', () => {
  it('saves a backup through the share sheet and restores through the file picker', async () => {
    const { api } = await import('./client');
    useBridge({ status: 204, body: '' });
    await api.account.shareBackup();
    expect(await api.account.pickAndRestore()).toBeNull(); // the person cancelled the picker
    expect(calls).toEqual([['SaveBackup'], ['RestoreBackup']]);
  });

  it('reports a file that is not a backup', async () => {
    const { api } = await import('./client');
    useBridge({ status: 400, body: '{"title":"This file is not an EvidenceFit backup."}' });
    await expect(api.account.pickAndRestore()).rejects.toThrow('This file is not an EvidenceFit backup.');
  });

  it('reads a licence text as text, not JSON', async () => {
    const { api } = await import('./client');
    useBridge({ status: 200, body: 'Apache License\nVersion 2.0' });
    expect(await api.licenses.text('Apache-2.0.txt')).toBe('Apache License\nVersion 2.0');
    expect(calls).toEqual([['Request', 'GET', '/licenses/Apache-2.0.txt', null]]);
  });
});
