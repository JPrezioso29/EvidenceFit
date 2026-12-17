import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { api, SIGNED_OUT_EVENT } from './api/client';
import type { AccountView } from './api/types';

// Who is signed in. The session itself is an HttpOnly cookie the browser manages; this context only mirrors
// what the server says (/api/account/me) so the UI can show the right screen. It is never a security
// decision: the server checks the cookie on every request (see docs/DECISIONS.md, ADR-011).

interface AuthState {
  account: AccountView | null;
  /** True until the first /api/account/me answer arrives. */
  loading: boolean;
  signIn: (email: string, password: string, rememberMe: boolean) => Promise<void>;
  register: (email: string, password: string, rememberMe: boolean) => Promise<void>;
  signOut: () => Promise<void>;
  /** After the server deleted the account: forget it locally without calling sign-out. */
  forget: () => void;
}

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [account, setAccount] = useState<AccountView | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    api.account.me()
      .then((a) => setAccount(a))
      .catch(() => setAccount(null))
      .finally(() => setLoading(false));

    // Any 401 from a data request means the session ended (expired, or the password changed elsewhere).
    const onSignedOut = () => setAccount(null);
    window.addEventListener(SIGNED_OUT_EVENT, onSignedOut);
    return () => window.removeEventListener(SIGNED_OUT_EVENT, onSignedOut);
  }, []);

  const signIn = useCallback(async (email: string, password: string, rememberMe: boolean) => {
    setAccount(await api.account.login(email, password, rememberMe));
  }, []);

  const register = useCallback(async (email: string, password: string, rememberMe: boolean) => {
    setAccount(await api.account.register(email, password, rememberMe));
  }, []);

  const signOut = useCallback(async () => {
    try {
      await api.account.logout();
    } finally {
      setAccount(null);
    }
  }, []);

  const forget = useCallback(() => setAccount(null), []);

  // In the installed app, links meant for a new tab (sources, licences) open in the person's own browser:
  // the app's window has no address bar or back button. One listener covers every page.
  useEffect(() => {
    if (!account?.isLocal) return;
    const onClick = (e: MouseEvent) => {
      const link = (e.target as Element | null)?.closest?.('a[target="_blank"]') as HTMLAnchorElement | null;
      if (!link) return;
      e.preventDefault();
      void api.shell.open(link.href);
    };
    document.addEventListener('click', onClick);
    return () => document.removeEventListener('click', onClick);
  }, [account?.isLocal]);

  return <AuthContext.Provider value={{ account, loading, signIn, register, signOut, forget }}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider');
  return ctx;
}
