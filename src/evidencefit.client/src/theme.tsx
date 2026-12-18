import { useEffect, useState } from 'react';
import { loadSettings, saveSettings } from './settings';

/**
 * Light or dark colours (styles.css holds both sets). "system" follows the operating system's setting, live.
 * The choice is a setting in the data file (settings.ts), so it is kept from one start to the next. This
 * window's localStorage holds a copy only to paint the first frame in the right colours before the settings
 * arrive.
 */
export type ThemeChoice = 'system' | 'light' | 'dark';

const STORAGE_KEY = 'evidencefit.theme';

export function readTheme(): ThemeChoice {
  const saved = localStorage.getItem(STORAGE_KEY);
  return saved === 'light' || saved === 'dark' ? saved : 'system';
}

/** Sets data-theme on <html>, which styles.css reads; "system" removes it so the media query decides. */
export function applyTheme(choice: ThemeChoice) {
  if (choice === 'system') document.documentElement.removeAttribute('data-theme');
  else document.documentElement.setAttribute('data-theme', choice);
}

function cacheTheme(choice: ThemeChoice) {
  if (choice === 'system') localStorage.removeItem(STORAGE_KEY);
  else localStorage.setItem(STORAGE_KEY, choice);
}

/** Applies the saved theme once the settings are read (main.tsx calls this at start). */
export async function applySavedTheme() {
  const { theme } = await loadSettings();
  cacheTheme(theme);
  applyTheme(theme);
  return theme;
}

export function useTheme(): [ThemeChoice, (choice: ThemeChoice) => void] {
  const [choice, setChoice] = useState(readTheme);
  useEffect(() => {
    let current = true;
    void applySavedTheme().then((t) => { if (current) setChoice(t); });
    return () => { current = false; };
  }, []);
  const set = (next: ThemeChoice) => {
    cacheTheme(next);
    applyTheme(next);
    setChoice(next);
    void saveSettings({ theme: next }).catch(() => {});
  };
  return [choice, set];
}

/** The footer control. */
export function ThemePicker() {
  const [choice, setChoice] = useTheme();
  return (
    <label className="inline theme-picker">
      Theme
      <select value={choice} onChange={(e) => setChoice(e.target.value as ThemeChoice)}>
        <option value="system">Match system</option>
        <option value="light">Light</option>
        <option value="dark">Dark</option>
      </select>
    </label>
  );
}
