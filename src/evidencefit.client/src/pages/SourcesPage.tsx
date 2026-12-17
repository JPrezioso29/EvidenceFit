import { useState } from 'react';
import { api } from '../api/client';
import { isFlaggedResearch, verificationLabel, type RuleAction } from '../api/types';
import { Citations, ErrorBox, evidenceTypeLabel } from '../components/Evidence';
import { RuleEditor } from '../components/RuleEditor';
import { useLoad, useProfile } from '../profile';

/**
 * The user's control over evidence: see every source and whether it is trusted for them (and why), whitelist or
 * blacklist sources, journals, domains or study types, and see which claims are currently usable.
 * Changes apply to the very next request, including to an existing plan.
 */
export default function SourcesPage() {
  const { profile } = useProfile();
  const userId = profile!.id;
  const sources = useLoad(() => api.evidence.sources(userId), [userId]);
  const rules = useLoad(() => api.evidence.rules(userId), [userId]);
  const claims = useLoad(() => api.evidence.claims(userId), [userId]);
  const [error, setError] = useState<unknown>(null);

  const reloadAll = async () => {
    await Promise.all([sources.reload(), rules.reload(), claims.reload()]);
  };

  async function quickRule(sourceId: string, action: RuleAction) {
    setError(null);
    try {
      await api.evidence.addRule(userId, {
        target: 'Source',
        value: sourceId,
        action,
        reason: action === 'Blacklist' ? 'I do not trust this source.' : 'I trust this source.',
      });
      await reloadAll();
    } catch (e) {
      setError(e);
    }
  }

  const title = (id: string) => sources.data?.find((s) => s.source.id === id)?.source.title ?? id;

  return (
    <section>
      <h1>Sources and evidence</h1>
      <p className="muted">
        A source is used only if it is verified, not blacklisted (by the developer or you), and whitelisted (by the developer or you).
        Blacklists always win. If every source behind a piece of advice is excluded, the app gives no answer for it.
      </p>
      <ErrorBox error={error ?? sources.error ?? rules.error ?? claims.error} />

      <div className="card">
        <h2>Your rules</h2>
        {rules.data && (
          <RuleEditor
            rules={rules.data}
            sourceTitle={title}
            onAdd={async (r) => { await api.evidence.addRule(userId, r); await reloadAll(); }}
            onDelete={async (id) => { await api.evidence.deleteRule(userId, id); await reloadAll(); }}
          />
        )}
      </div>

      <div className="card">
        <h2>Sources</h2>
        <table>
          <thead><tr><th>Source</th><th>Type</th><th>Status for you</th><th /></tr></thead>
          <tbody>
            {sources.data?.map(({ source: s, trust }) => (
              <tr key={s.id}>
                <td>
                  <a href={s.url} target="_blank" rel="noreferrer">{s.title}</a>
                  <div className="muted">{s.authors} ({s.year}) <em>{s.journal}</em></div>
                </td>
                <td>{evidenceTypeLabel(s.evidenceType)}</td>
                <td>
                  <span className={`badge ${trust.isTrusted ? 'trusted' : 'untrusted'}`}>
                    {isFlaggedResearch(s.verification) ? verificationLabel(s.verification) : trust.isTrusted ? 'Trusted' : 'Not used'}
                  </span>
                  <div className="muted">{trust.reason}</div>
                </td>
                <td className="actions">
                  <button type="button" onClick={() => void quickRule(s.id, 'Blacklist')}>Blacklist</button>
                  {!trust.isTrusted && !isFlaggedResearch(s.verification) && <button type="button" onClick={() => void quickRule(s.id, 'Whitelist')}>Whitelist</button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div className="card">
        <h2>Claims the app can use</h2>
        {claims.data?.map((c) => (
          <div key={c.claim.id} className={`claim ${c.isSupported ? '' : 'unsupported'}`}>
            <div className="row spread">
              <code>{c.claim.id}</code>
              <span className={`badge ${c.isSupported ? 'trusted' : 'untrusted'}`}>{c.isSupported ? 'In use' : 'Not in use'}</span>
            </div>
            <p>{c.claim.statement}</p>
            {c.claim.parameterNotes && <p className="caveat"><strong>How the app uses these numbers:</strong> {c.claim.parameterNotes}</p>}
            {!c.isSupported && <p className="muted">{c.reason}</p>}
            <Citations citations={c.trustedCitations} excluded={c.excludedCitations} />
          </div>
        ))}
      </div>
    </section>
  );
}
