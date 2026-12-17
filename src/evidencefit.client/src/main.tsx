import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter } from 'react-router-dom';
import App from './App';
import { AuthProvider, useAuth } from './auth';
import { ProfileProvider } from './profile';
import LicensesPage from './pages/LicensesPage';
import SignInPage from './pages/SignInPage';
import './styles.css';

/**
 * Nothing but the sign-in page is shown until someone is signed in. Keying the profile state on the account id
 * throws all of it away on sign-out, so the next person to sign in on this browser starts clean.
 */
function Gate() {
  const { account, loading } = useAuth();
  if (loading) return <p className="app">Loading…</p>;
  // Licence terms must be readable without signing in.
  if (!account && window.location.pathname === '/licenses') return <div className="app"><main><LicensesPage /></main></div>;
  if (!account) return <div className="app"><main><SignInPage /></main></div>;
  return (
    <ProfileProvider key={account.id} accountId={account.id}>
      <App />
    </ProfileProvider>
  );
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <BrowserRouter>
      <AuthProvider>
        <Gate />
      </AuthProvider>
    </BrowserRouter>
  </StrictMode>,
);
