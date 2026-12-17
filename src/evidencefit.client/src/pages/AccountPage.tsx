import { useRef, useState, type FormEvent } from 'react';
import { api } from '../api/client';
import { useAuth } from '../auth';
import { ErrorBox } from '../components/Evidence';
import { useLoad, useProfile } from '../profile';

/**
 * The account's own data: change password, download everything, delete a profile, delete the account.
 * Deletion is permanent (there is no recycle bin), so each delete asks for an explicit confirmation, and
 * deleting the whole account also asks for the password. See docs/DECISIONS.md, ADR-014.
 */
export default function AccountPage() {
  const { account } = useAuth();
  if (account?.isLocal) return <LocalDataPage />;
  return (
    <section>
      <h1>Your account</h1>
      <p className="muted">Signed in as {account?.email}.</p>
      <ChangePassword />
      <div className="card">
        <h2>Download your data</h2>
        <p>One JSON file with every profile and its plans, workouts, bodyweight entries, change requests and source rules. Your password is never included.</p>
        <a className="button" href={api.account.exportUrl} download>Download my data</a>
      </div>
      <DeleteProfiles />
      <DeleteAccount />
    </section>
  );
}

/**
 * The installed app's version of this page (ADR-020): there is no account, so no password or account deletion.
 * Data lives in a file on this computer, backed up daily; people can also save a backup anywhere and restore one,
 * including a "Download my data" file from the website.
 */
function LocalDataPage() {
  const info = useLoad(() => api.account.dataInfo(), []);
  return (
    <section>
      <h1>Your data</h1>
      <p className="muted">
        Everything you enter is stored only on this computer. There is no account and nothing is sent anywhere, except
        that the app asks PubMed whether the cited papers have been retracted.
      </p>
      <ErrorBox error={info.error} />
      {info.data && (
        <div className="card">
          <h2>Where it is stored</h2>
          <p>Data file: <code>{info.data.dataFile}</code></p>
          <p>Automatic daily copies (the last 14 days): <code>{info.data.backupFolder}</code></p>
          <p className="muted">
            {info.data.lastSavedUtc ? `Last saved ${new Date(info.data.lastSavedUtc).toLocaleString()}.` : 'Nothing saved yet.'}
          </p>
        </div>
      )}
      <div className="card">
        <h2>Save a backup</h2>
        <p>One file with every profile and its plans, workouts, bodyweight entries, change requests and source rules. Keep it somewhere safe, such as a USB drive or cloud storage, or use it to move your data to another computer.</p>
        <a className="button" href={api.account.backupUrl} download>Save a backup</a>
      </div>
      <RestoreBackup onRestored={() => void info.reload()} />
      <DeleteProfiles />
    </section>
  );
}

function RestoreBackup({ onRestored }: { onRestored: () => void }) {
  const { select } = useProfile();
  const fileInput = useRef<HTMLInputElement>(null);
  const [error, setError] = useState<unknown>(null);
  const [message, setMessage] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    const file = fileInput.current?.files?.[0];
    if (!file) return;
    if (!window.confirm(`Replace all data on this computer with "${file.name}"? Your current data is first copied to the backups folder, so this can be undone.`)) return;
    setError(null);
    setMessage(null);
    try {
      const result = await api.account.restore(file);
      select(null);
      setMessage(`Restored ${result.profiles} profile(s) and ${result.workouts} workout(s).`);
      onRestored();
    } catch (err) {
      setError(err);
    }
  }

  return (
    <form className="card" onSubmit={(e) => void submit(e)}>
      <h2>Restore a backup</h2>
      <p>Replaces the data on this computer with a backup from this app, or with a "Download my data" file from the EvidenceFit website.</p>
      <div className="row wrap">
        <label>Backup file<input ref={fileInput} type="file" accept=".json,application/json" required /></label>
        <button type="submit">Restore</button>
      </div>
      <ErrorBox error={error} />
      {message && <p className="ok">{message}</p>}
    </form>
  );
}

function ChangePassword() {
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [error, setError] = useState<unknown>(null);
  const [done, setDone] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setDone(false);
    try {
      await api.account.changePassword(current, next);
      setCurrent('');
      setNext('');
      setDone(true);
    } catch (err) {
      setError(err);
    }
  }

  return (
    <form className="card" onSubmit={(e) => void submit(e)}>
      <h2>Change password</h2>
      <div className="row wrap">
        <label>Current password<input type="password" autoComplete="current-password" required value={current} onChange={(e) => setCurrent(e.target.value)} /></label>
        <label>New password<input type="password" autoComplete="new-password" required minLength={10} value={next} onChange={(e) => setNext(e.target.value)} /></label>
        <button type="submit">Change password</button>
      </div>
      <p className="muted">At least 10 characters. Other browsers signed in to this account are signed out within 5 minutes.</p>
      <ErrorBox error={error} />
      {done && <p className="ok">Password changed.</p>}
    </form>
  );
}

function DeleteProfiles() {
  const { profile, select } = useProfile();
  const list = useLoad(() => api.profiles.list(), []);
  const [error, setError] = useState<unknown>(null);
  const [message, setMessage] = useState<string | null>(null);

  async function remove(id: string, name: string) {
    if (!window.confirm(`Permanently delete the profile "${name}" with all of its plans, workouts and other data? This cannot be undone.`)) return;
    setError(null);
    try {
      await api.profiles.remove(id);
      if (profile?.id === id) select(null);
      setMessage(`Deleted "${name}".`);
      await list.reload();
    } catch (err) {
      setError(err);
    }
  }

  return (
    <div className="card">
      <h2>Delete a profile</h2>
      <p>Deletes one training profile and everything recorded under it. Your other profiles stay.</p>
      {list.data && list.data.length === 0 && <p className="muted">You have no profiles.</p>}
      <ul className="plain">
        {list.data?.map((p) => (
          <li key={p.id} className="row">
            <span>{p.displayName}{profile?.id === p.id && <span className="muted"> (active)</span>}</span>
            <button type="button" className="danger" onClick={() => void remove(p.id, p.displayName)}>Delete {p.displayName}</button>
          </li>
        ))}
      </ul>
      <ErrorBox error={error ?? list.error} />
      {message && <p className="ok">{message}</p>}
    </div>
  );
}

function DeleteAccount() {
  const { forget } = useAuth();
  const [password, setPassword] = useState('');
  const [error, setError] = useState<unknown>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!window.confirm('Permanently delete your account and all of its profiles and data? This cannot be undone.')) return;
    setError(null);
    try {
      await api.account.deleteAccount(password);
      forget();
    } catch (err) {
      setError(err);
    }
  }

  return (
    <form className="card danger-zone" onSubmit={(e) => void submit(e)}>
      <h2>Delete your account</h2>
      <p>Deletes your sign-in and every profile with all of its data. Consider downloading your data first.</p>
      <div className="row wrap">
        <label>Password<input type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} /></label>
        <button type="submit" className="danger">Delete my account</button>
      </div>
      <ErrorBox error={error} />
    </form>
  );
}
