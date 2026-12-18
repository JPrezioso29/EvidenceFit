import { useState } from 'react';

/**
 * Light or dark colours (styles.css holds both sets). "system" follows the operating system's setting, live.
 * The choice is a display preference only, so it stays in this window's localStorage like the active profile,
 * not in the data file: losing it costs nothing.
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

export function useTheme(): [ThemeChoice, (choice: ThemeChoice) => void] {
  const [choice, setChoice] = useState(readTheme);
  const set = (next: ThemeChoice) => {
    if (next === 'system') localStorage.removeItem(STORAGE_KEY);
    else localStorage.setItem(STORAGE_KEY, next);
    applyTheme(next);
    setChoice(next);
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
