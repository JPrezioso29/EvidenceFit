import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { api } from './api/client';
import type { UserProfile } from './api/types';
import { forgetSettings, loadSettings, saveSettings } from './settings';

// Which training profile on this device is active. The id is a setting in the data file (settings.ts), so the
// app opens on the same profile next time. It is only a preference: the server answers 404 for a profile that no
// longer exists, and then this file forgets the id.

interface ProfileState {
  profile: UserProfile | null;
  loading: boolean;
  select: (id: string | null) => void;
  refresh: () => Promise<void>;
  setProfile: (p: UserProfile) => void;
  /** After a restore: read the active profile from the restored file again. */
  reloadSettings: () => void;
}

const ProfileContext = createContext<ProfileState | null>(null);

/** Saves the choice; a failure only means the app opens on another profile next time, so it is not shown. */
const remember = (id: string | null) => void saveSettings({ activeProfileId: id ?? '' }).catch(() => {});

export function ProfileProvider({ children }: { children: ReactNode }) {
  // undefined until the settings are read; null when no profile is chosen.
  const [id, setId] = useState<string | null | undefined>(undefined);
  const [profile, setProfileState] = useState<UserProfile | null>(null);
  const [loading, setLoading] = useState(true);
  const [settingsRead, setSettingsRead] = useState(0);

  useEffect(() => {
    let current = true;
    void loadSettings().then((s) => { if (current) setId(s.activeProfileId ?? null); });
    return () => { current = false; };
  }, [settingsRead]);

  const refresh = useCallback(async () => {
    if (id === undefined) return;
    if (!id) {
      // No profile chosen yet (for example the first start): open the first profile, if there is one.
      try {
        const first = (await api.profiles.list())[0];
        if (first) {
          remember(first.id);
          setId(first.id); // runs refresh again with the id
          return;
        }
      } catch {
        // Fall through: the user can still pick or create a profile.
      }
      setProfileState(null);
      setLoading(false);
      return;
    }
    setLoading(true);
    try {
      setProfileState(await api.profiles.get(id));
    } catch {
      // The stored id no longer exists (deleted, or a backup was restored): forget it.
      remember(null);
      setId(null);
      setProfileState(null);
    } finally {
      setLoading(false);
    }
  }, [id]);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  const select = (next: string | null) => {
    remember(next);
    setId(next);
  };

  const setProfile = (p: UserProfile) => {
    remember(p.id);
    setId(p.id);
    setProfileState(p);
  };

  const reloadSettings = () => {
    forgetSettings();
    setLoading(true);
    setId(undefined);
    setSettingsRead((n) => n + 1);
  };

  return <ProfileContext.Provider value={{ profile, loading, select, refresh, setProfile, reloadSettings }}>{children}</ProfileContext.Provider>;
}

export function useProfile(): ProfileState {
  const ctx = useContext(ProfileContext);
  if (!ctx) throw new Error('useProfile must be used inside ProfileProvider');
  return ctx;
}

/**
 * Small data-loading hook used by every page: runs `load`, exposes data/error/loading, and `reload`.
 * Keeps pages free of repeated try/catch/useEffect boilerplate.
 */
export function useLoad<T>(load: () => Promise<T>, deps: unknown[]) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [loading, setLoading] = useState(true);

  const reload = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setData(await load());
    } catch (e) {
      setError(e);
    } finally {
      setLoading(false);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps);

  useEffect(() => {
    void reload();
  }, [reload]);

  return { data, setData, error, setError, loading, reload };
}
