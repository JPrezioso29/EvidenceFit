import { useState } from 'react';
import { api, isPhoneApp } from '../api/client';
import { ErrorBox } from '../components/Evidence';
import { useLoad } from '../profile';

/**
 * Open-source licences: every library the app includes, its licence, copyright line and the full licence texts
 * (licenses/README.md explains how the folder is kept up to date), and EvidenceFit's own licence. Always readable.
 * The Android app has no tabs to open a text in, so there a licence text opens inside this page instead.
 */
export default function LicensesPage() {
  const index = useLoad(() => api.licenses.index(), []);
  const [open, setOpen] = useState<{ file: string; text?: string; error?: unknown } | null>(null);

  // In a browser and the desktop app: a link to the text. In the Android app: a button showing it below.
  const textLink = (file: string, label: string = file) =>
    isPhoneApp() ? (
      <button type="button" className="link" onClick={() => {
        setOpen({ file });
        api.licenses.text(file).then((text) => setOpen({ file, text }), (error: unknown) => setOpen({ file, error }));
      }}>{label}</button>
    ) : (
      <a href={api.licenses.textUrl(file)} target="_blank" rel="noreferrer">{label}</a>
    );

  return (
    <section>
      <h1>Open-source licences</h1>
      <p className="muted">
        EvidenceFit is built with the open-source software listed below. {index.data?.note} The full Apache License 2.0
        text is {textLink('Apache-2.0.txt', 'here')}.
      </p>
      <ErrorBox error={index.error} />
      {open && (
        <div className="card">
          <div className="row wrap">
            <h2>{open.file}</h2>
            <button type="button" onClick={() => setOpen(null)}>Close</button>
          </div>
          <ErrorBox error={open.error} />
          {open.text === undefined && !open.error ? <p className="muted">Loading...</p> : <pre className="license-text">{open.text}</pre>}
        </div>
      )}
      {index.data && (
        <div className="card">
          <h2>EvidenceFit</h2>
          <p>{index.data.app.copyright}. Licensed under the Apache License 2.0.</p>
          <ul className="plain">
            {index.data.app.files.map((f) => (
              <li key={f}>{textLink(f)}</li>
            ))}
          </ul>
        </div>
      )}

      <div className="card">
        <h2>Included software</h2>
        <table>
          <thead><tr><th>Software</th><th>Licence</th><th>Used for</th><th>Licence files</th></tr></thead>
          <tbody>
            {index.data?.components.map((c) => (
              <tr key={c.name}>
                <td>
                  <a href={c.url} target="_blank" rel="noreferrer">{c.name}</a> <span className="muted">{c.version}</span>
                  <div className="muted">{c.copyright}</div>
                </td>
                <td>{c.license}</td>
                <td>{c.usedFor}</td>
                <td>
                  <ul className="plain">
                    {c.files.map((f) => (
                      <li key={f}>{textLink(f)}</li>
                    ))}
                  </ul>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
