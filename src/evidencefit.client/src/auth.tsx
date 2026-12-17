import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import { api, NO_ACCESS_EVENT } from './api/client';
import type { AccountView } from './api/types';

// Who is calling. There are no accounts or sign-in (ADR-022): the server decides from the request itself (the
// installed app's launch secret, or the developer's own browser page; Access/AccessSetup.cs). This context only
// mirrors /api/account/me so the UI knows which links to show. It is never a security decision.

interface AuthState {
  /** Null when the server refused this page (installed app opened without its launch secret). */
  account: AccountView | null;
  /** True until the first /api/account/me answer arrives. */
  loading: boolean;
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

    const onNoAccess = () => setAccount(null);
    window.addEventListener(NO_ACCESS_EVENT, onNoAccess);
    return () => window.removeEventListener(NO_ACCESS_EVENT, onNoAccess);
  }, []);

  // In the installed app, links meant for a new tab (sources, licences) open in the person's own browser:
  // the app's window has no address bar or back button. One listener covers every page.
  useEffect(() => {
    if (!account?.isDesktopApp) return;
    const onClick = (e: MouseEvent) => {
      const link = (e.target as Element | null)?.closest?.('a[target="_blank"]') as HTMLAnchorElement | null;
      if (!link) return;
      e.preventDefault();
      void api.shell.open(link.href);
    };
    document.addEventListener('click', onClick);
    return () => document.removeEventListener('click', onClick);
  }, [account?.isDesktopApp]);

  return <AuthContext.Provider value={{ account, loading }}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider');
  return ctx;
}
