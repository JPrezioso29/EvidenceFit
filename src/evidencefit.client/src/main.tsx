import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter } from 'react-router-dom';
import App from './App';
import { AuthProvider, useAuth } from './auth';
import { ProfileProvider } from './profile';
import LicensesPage from './pages/LicensesPage';
import { applySavedTheme, applyTheme, readTheme } from './theme';
import './styles.css';

// Before the first render, so a dark-theme user never sees a light flash.
applyTheme(readTheme()); // the copy from last time, so the first frame has the right colours
void applySavedTheme(); // then the setting from the data file

/**
 * There is no sign-in (ADR-022). The app shows nothing but an explanation only when the server refused this page:
 * in the installed app, a window opened without the launch secret. Keying the profile state on the owner id means
 * it starts clean if that ever changes.
 */
function Gate() {
  const { account, loading } = useAuth();
  if (loading) return <p className="app">Loading…</p>;
  // Licence terms must be readable whatever happens.
  if (!account && window.location.pathname === '/licenses') return <div className="app"><main><LicensesPage /></main></div>;
  if (!account) return <div className="app"><main><NoAccess /></main></div>;
  return (
    <ProfileProvider key={account.id}>
      <App />
    </ProfileProvider>
  );
}

function NoAccess() {
  return (
    <section className="gate">
      <h1>EvidenceFit cannot open your data here</h1>
      <p>Your data opens only in the EvidenceFit window. Close this window and start EvidenceFit again.</p>
      {/* A full page load, not a router link: the gate checks the address when it renders. */}
      <p className="muted"><a href="/licenses">Open-source licences</a></p>
    </section>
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
