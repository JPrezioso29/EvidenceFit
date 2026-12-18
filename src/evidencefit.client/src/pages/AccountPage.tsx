import { applySavedTheme } from '../theme';
import { useRef, useState, type FormEvent } from 'react';
import { api } from '../api/client';
import { ErrorBox } from '../components/Evidence';
import { useLoad, useProfile } from '../profile';

/**
 * "Your data" (ADR-020, ADR-022): there are no accounts. Data lives in a file on this computer, backed up daily;
 * people can also save a backup anywhere and restore one, including a "Download my data" file from the former
 * website accounts. Deleting a profile is permanent, so it asks for an explicit confirmation (ADR-014).
 */
export default function AccountPage() {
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
  const { reloadSettings } = useProfile();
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
      // The restored file has its own settings (active profile, theme, bar weight): use them.
      reloadSettings();
      void applySavedTheme();
      setMessage(`Restored ${result.profiles} profile(s) and ${result.workouts} workout(s).`);
      onRestored();
    } catch (err) {
      setError(err);
    }
  }

  return (
    <form className="card" onSubmit={(e) => void submit(e)}>
      <h2>Restore a backup</h2>
      <p>Replaces the data on this computer with a backup from this app, or with a "Download my data" file from the former EvidenceFit website.</p>
      <div className="row wrap">
        <label>Backup file<input ref={fileInput} type="file" accept=".json,application/json" required /></label>
        <button type="submit">Restore</button>
      </div>
      <ErrorBox error={error} />
      {message && <p className="ok">{message}</p>}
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
