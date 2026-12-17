import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { api } from './api/client';
import type { UserProfile } from './api/types';

// Which training profile of the signed-in account is active. The id is kept in localStorage, per account, so a
// reload keeps the same profile. It is only a preference: the server refuses (404) any profile the account does
// not own, and then this file forgets the id.

const storageKeyFor = (accountId: string) => `evidencefit.profileId.${accountId}`;

interface ProfileState {
  profile: UserProfile | null;
  loading: boolean;
  select: (id: string | null) => void;
  refresh: () => Promise<void>;
  setProfile: (p: UserProfile) => void;
}

const ProfileContext = createContext<ProfileState | null>(null);

export function ProfileProvider({ accountId, children }: { accountId: string; children: ReactNode }) {
  const STORAGE_KEY = storageKeyFor(accountId);
  const [id, setId] = useState<string | null>(() => localStorage.getItem(STORAGE_KEY));
  const [profile, setProfileState] = useState<UserProfile | null>(null);
  const [loading, setLoading] = useState(true);

  const refresh = useCallback(async () => {
    if (!id) {
      // Nothing remembered on this browser (for example the first sign-in here): open the account's first
      // profile, if it has one. The list only ever contains this account's own profiles.
      try {
        const first = (await api.profiles.list())[0];
        if (first) {
          localStorage.setItem(STORAGE_KEY, first.id);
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
      // The stored id no longer exists or belongs to another account: forget it.
      localStorage.removeItem(STORAGE_KEY);
      setId(null);
      setProfileState(null);
    } finally {
      setLoading(false);
    }
  }, [id, STORAGE_KEY]);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  const select = (next: string | null) => {
    if (next) localStorage.setItem(STORAGE_KEY, next);
    else localStorage.removeItem(STORAGE_KEY);
    setId(next);
  };

  const setProfile = (p: UserProfile) => {
    localStorage.setItem(STORAGE_KEY, p.id);
    setId(p.id);
    setProfileState(p);
  };

  return <ProfileContext.Provider value={{ profile, loading, select, refresh, setProfile }}>{children}</ProfileContext.Provider>;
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
