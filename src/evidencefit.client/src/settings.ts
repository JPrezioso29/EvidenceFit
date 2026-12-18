import { api } from './api/client';
import type { AppSettings, SettingsPatch } from './api/types';

/**
 * The person's settings (active profile, theme, bar weight), kept in the data file with everything else, so they
 * are there the next time the app opens and travel in a backup (ADR-025). Not localStorage: the installed app's
 * window gets a new address every start, and localStorage belongs to an address, so it would forget.
 *
 * Read once per page load and shared; every change is sent at once and the server saves it to the file.
 */
export const DEFAULT_SETTINGS: AppSettings = { activeProfileId: null, theme: 'system', barWeight: {} };

let cached: Promise<AppSettings> | null = null;

export function loadSettings(): Promise<AppSettings> {
  // A failed read (for example the installed app opened without its launch secret) means defaults, not an error page.
  cached ??= api.account.settings().catch(() => DEFAULT_SETTINGS);
  return cached;
}

/** Saves the fields given and keeps the rest. A failure is reported to the caller, and the cache is left as it was. */
export async function saveSettings(patch: SettingsPatch): Promise<AppSettings> {
  const saved = await api.account.updateSettings(patch);
  cached = Promise.resolve(saved);
  return saved;
}

/** After a restore the file holds other settings: read them again. */
export function forgetSettings() {
  cached = null;
}
