import { useState, type FormEvent } from 'react';
import { ALL_EVIDENCE_TYPES, type RuleAction, type RuleInput, type RuleTarget, type SourceRule } from '../api/types';
import { ErrorBox } from './Evidence';

/** Shared by the user's Sources page and the developer page: add a rule by journal, domain or evidence type, and list/delete rules. */
export function RuleEditor({ rules, onAdd, onDelete, sourceTitle }: {
  rules: SourceRule[];
  onAdd: (r: RuleInput) => Promise<void>;
  onDelete: (id: string) => Promise<void>;
  sourceTitle: (id: string) => string;
}) {
  const [target, setTarget] = useState<RuleTarget>('Journal');
  const [value, setValue] = useState('');
  const [action, setAction] = useState<RuleAction>('Blacklist');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<unknown>(null);

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    setError(null);
    try {
      await onAdd({ target, value, action, reason });
      setValue('');
      setReason('');
    } catch (e) {
      setError(e);
    }
  }

  return (
    <>
      {rules.length === 0 ? <p className="muted">No rules yet.</p> : (
        <table>
          <thead><tr><th>Rule</th><th>Applies to</th><th>Reason</th><th /></tr></thead>
          <tbody>
            {rules.map((r) => (
              <tr key={r.id}>
                <td><span className={`badge ${r.action.toLowerCase()}`}>{r.action}</span></td>
                <td>{r.target}: {r.target === 'Source' ? sourceTitle(r.value) : r.value}</td>
                <td>{r.reason}</td>
                <td><button type="button" onClick={() => void onDelete(r.id).catch(setError)}>Remove</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      <form className="row wrap" onSubmit={submit}>
        <label>Action
          <select value={action} onChange={(e) => setAction(e.target.value as RuleAction)}>
            <option value="Blacklist">Blacklist (never use)</option>
            <option value="Whitelist">Whitelist (trust)</option>
          </select>
        </label>
        <label>Match by
          <select value={target} onChange={(e) => { setTarget(e.target.value as RuleTarget); setValue(''); }}>
            <option value="Journal">Journal or publisher</option>
            <option value="Domain">Web domain</option>
            <option value="EvidenceType">Study type</option>
          </select>
        </label>
        <label>Value
          {target === 'EvidenceType' ? (
            <select required value={value} onChange={(e) => setValue(e.target.value)}>
              <option value="" disabled>Choose…</option>
              {ALL_EVIDENCE_TYPES.map((t) => <option key={t} value={t}>{t}</option>)}
            </select>
          ) : (
            <input required value={value} placeholder={target === 'Domain' ? 'example.com' : 'J Sports Sci'} onChange={(e) => setValue(e.target.value)} />
          )}
        </label>
        <label>Reason<input required minLength={3} value={reason} onChange={(e) => setReason(e.target.value)} /></label>
        <button type="submit">Add rule</button>
      </form>
      <ErrorBox error={error} />
    </>
  );
}
