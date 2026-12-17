import { api } from '../api/client';
import { ErrorBox } from '../components/Evidence';
import { useLoad } from '../profile';

/**
 * Open-source licences: every library the app includes, its licence, copyright line and the full licence texts
 * (licenses/README.md explains how the folder is kept up to date), and EvidenceFit's own licence. Always readable.
 */
export default function LicensesPage() {
  const index = useLoad(() => api.licenses.index(), []);

  return (
    <section>
      <h1>Open-source licences</h1>
      <p className="muted">
        EvidenceFit is built with the open-source software listed below. {index.data?.note} The full Apache License 2.0
        text is <a href={api.licenses.textUrl('Apache-2.0.txt')} target="_blank" rel="noreferrer">here</a>.
      </p>
      <ErrorBox error={index.error} />
      {index.data && (
        <div className="card">
          <h2>EvidenceFit</h2>
          <p>{index.data.app.copyright}. Licensed under the Apache License 2.0.</p>
          <ul className="plain">
            {index.data.app.files.map((f) => (
              <li key={f}><a href={api.licenses.textUrl(f)} target="_blank" rel="noreferrer">{f}</a></li>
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
                      <li key={f}><a href={api.licenses.textUrl(f)} target="_blank" rel="noreferrer">{f}</a></li>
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
