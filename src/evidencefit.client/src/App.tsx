import type { ReactElement } from 'react';
import { NavLink, Navigate, Route, Routes } from 'react-router-dom';
import { useAuth } from './auth';
import { useProfile } from './profile';
import ProfilePage from './pages/ProfilePage';
import PlanPage from './pages/PlanPage';
import WorkoutPage from './pages/WorkoutPage';
import HistoryPage from './pages/HistoryPage';
import ProgressPage from './pages/ProgressPage';
import GuidancePage from './pages/GuidancePage';
import SourcesPage from './pages/SourcesPage';
import AdminPage from './pages/AdminPage';
import AccountPage from './pages/AccountPage';
import LicensesPage from './pages/LicensesPage';

/**
 * App shell for a signed-in account: navigation plus routes. Pages that need a profile send the user to /profile
 * until one exists. The Developer page is only linked for admins; the server enforces the same rule.
 */
export default function App() {
  const { profile, loading } = useProfile();
  const { account, signOut } = useAuth();
  const needsProfile = (el: ReactElement) => (loading ? <p>Loading…</p> : profile ? el : <Navigate to="/profile" replace />);

  return (
    <div className="app">
      <header className="topbar">
        <span className="brand">EvidenceFit</span>
        <nav aria-label="Main">
          <NavLink to="/workout">Workout</NavLink>
          <NavLink to="/plan">Plan</NavLink>
          <NavLink to="/guidance">Nutrition &amp; recovery</NavLink>
          <NavLink to="/progress">Progress</NavLink>
          <NavLink to="/history">History</NavLink>
          <NavLink to="/sources">Sources</NavLink>
          <NavLink to="/profile">Profile</NavLink>
          {account?.isAdmin && <NavLink to="/admin" className="admin-link">Developer</NavLink>}
        </nav>
        <span className="who">
          {profile && <span>{profile.displayName}</span>}
          {account?.isLocal ? (
            <NavLink to="/account" className="muted" title="Backup, restore and deletion">Your data</NavLink>
          ) : (
            <>
              <NavLink to="/account" className="muted" title="Account, data download and deletion">{account?.email}</NavLink>
              <button type="button" onClick={() => void signOut()}>Sign out</button>
            </>
          )}
        </span>
      </header>

      <main>
        <Routes>
          <Route path="/" element={<Navigate to={profile ? '/workout' : '/profile'} replace />} />
          <Route path="/profile" element={<ProfilePage />} />
          <Route path="/account" element={<AccountPage />} />
          <Route path="/licenses" element={<LicensesPage />} />
          <Route path="/plan" element={needsProfile(<PlanPage />)} />
          <Route path="/workout" element={needsProfile(<WorkoutPage />)} />
          <Route path="/progress" element={needsProfile(<ProgressPage />)} />
          <Route path="/history" element={needsProfile(<HistoryPage />)} />
          <Route path="/guidance" element={needsProfile(<GuidancePage />)} />
          <Route path="/sources" element={needsProfile(<SourcesPage />)} />
          <Route path="/admin" element={account?.isAdmin ? <AdminPage /> : <Navigate to="/" replace />} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </main>

      <footer className="footer">
        Every recommendation cites the peer-reviewed sources behind it. Where no trusted source supports advice, the app
        says so instead of guessing. The evidence summaries were written by an AI (Claude) from the cited PubMed abstracts and are not reviewed by a human expert. Sources are checked against PubMed daily, and advice based on retracted research is withdrawn automatically. This app is general information, not medical advice.
        {' '}<NavLink to="/licenses">Open-source licences</NavLink>
      </footer>
    </div>
  );
}

