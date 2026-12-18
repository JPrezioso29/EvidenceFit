import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { applyTheme, readTheme } from './theme';

// Small stand-ins for the two browser objects theme.tsx touches, so no DOM library is needed.
let stored: Record<string, string>;
let attrs: Record<string, string>;

beforeEach(() => {
  stored = {};
  attrs = {};
  vi.stubGlobal('localStorage', {
    getItem: (k: string) => stored[k] ?? null,
    setItem: (k: string, v: string) => { stored[k] = v; },
    removeItem: (k: string) => { delete stored[k]; },
  });
  vi.stubGlobal('document', {
    documentElement: {
      setAttribute: (k: string, v: string) => { attrs[k] = v; },
      removeAttribute: (k: string) => { delete attrs[k]; },
    },
  });
});
afterEach(() => vi.unstubAllGlobals());

describe('theme', () => {
  it('follows the system when nothing or something unknown was saved', () => {
    expect(readTheme()).toBe('system');
    stored['evidencefit.theme'] = 'purple';
    expect(readTheme()).toBe('system');
  });

  it('reads a saved light or dark choice', () => {
    stored['evidencefit.theme'] = 'dark';
    expect(readTheme()).toBe('dark');
    stored['evidencefit.theme'] = 'light';
    expect(readTheme()).toBe('light');
  });

  it('sets data-theme for a fixed choice and removes it for the system setting', () => {
    applyTheme('dark');
    expect(attrs['data-theme']).toBe('dark');
    applyTheme('light');
    expect(attrs['data-theme']).toBe('light');
    applyTheme('system');
    expect(attrs['data-theme']).toBeUndefined();
  });
});
