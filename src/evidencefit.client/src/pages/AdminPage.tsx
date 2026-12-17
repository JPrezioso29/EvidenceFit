import { useEffect, useState, type FormEvent } from 'react';
import { api } from '../api/client';
import {
  ALL_EVIDENCE_TYPES, isFlaggedResearch, verificationLabel, type AdjustmentRequest, type ClaimRevision, type ClaimStatus, type ClaimTopic, type ClaimWithStatus, type ReviewStatus,
  type EvidenceType, type ImportResult, type RuleAction, type SourceRule, type SourceWithTrust,
} from '../api/types';
import { ErrorBox, evidenceTypeLabel } from '../components/Evidence';
import { RuleEditor } from '../components/RuleEditor';

interface AdminData { sources: SourceWithTrust[]; rules: SourceRule[]; claims: ClaimWithStatus[]; notes: AdjustmentRequest[] }

/**
 * Developer tools, for accounts with the Admin role (emails listed in Admin:Emails; the server checks it). The evidence workflow, top to bottom:
 * 1. Import candidate papers from PubMed. 2. Read them. 3. Write or edit a claim citing them.
 * 4. Whitelist the sources. 5. Approve the claim. Nothing reaches users until steps 4 and 5 are done.
 */
export default function AdminPage() {
  const [data, setData] = useState<AdminData | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [message, setMessage] = useState<string | null>(null);

  async function load() {
    setError(null);
    try {
      const [sources, rules, claims, notes] = await Promise.all([api.admin.sources(), api.admin.rules(), api.admin.claims(), api.admin.notes()]);
      setData({ sources, rules, claims, notes });
    } catch (e) {
      setData(null);
      setError(e);
    }
  }

  async function run(action: () => Promise<string>) {
    setError(null);
    setMessage(null);
    try {
      setMessage(await action());
      await load();
    } catch (e) {
      setError(e);
    }
  }

  useEffect(() => { void load(); }, []);

  const describeImport = (r: ImportResult) =>
    `Imported ${r.imported.length}, already present ${r.alreadyPresent.length}, not found ${r.notFound.length}. New sources are untrusted until whitelisted.`;

  return (
    <section>
      <h1>Developer: evidence management</h1>
      <ErrorBox error={error} />
      {message && <div className="ok card">{message}</div>}

      {data && <FlaggedWarning sources={data.sources} claims={data.claims} />}

      {data && (
        <>
          <ImportPanel onImportPmids={(p) => run(async () => describeImport(await api.admin.importPmids(p)))}
            onSearch={(t, n, r) => run(async () => describeImport(await api.admin.search(t, n, r)))}
            onVerify={() => run(async () => {
              const v = await api.admin.verify();
              const fresh = v.newlyFlagged.length > 0 ? ` Newly retracted or flagged: ${v.newlyFlagged.join('; ')}.` : '';
              return `Checked ${v.checked}: ${v.verified} verified, ${v.flagged} retracted or flagged, ${v.mismatch} mismatched, ${v.notFound} not found.${v.skipped > 0 ? ` Skipped ${v.skipped} blacklisted source(s) no claim cites.` : ''}${fresh} ${v.errors.join(' ')}`;
            })} />

          <WebSourcePanel onAdd={(s) => run(async () => { const r = await api.admin.addWebSource(s); return `Added "${r.title}" (${r.verification}). Whitelist it to use it.`; })} />

          <div className="card">
            <h2>Sources (global trust)</h2>
            <table>
              <thead><tr><th>Source</th><th>Verification</th><th>Global trust</th><th /></tr></thead>
              <tbody>
                {data.sources.map(({ source: s, trust }) => (
                  <tr key={s.id}>
                    <td><a href={s.url} target="_blank" rel="noreferrer">{s.title}</a><div className="muted"><code>{s.id}</code> {s.journal} {s.year} · {evidenceTypeLabel(s.evidenceType)}</div></td>
                    <td>
                      {isFlaggedResearch(s.verification) ? <span className="badge untrusted">{verificationLabel(s.verification)}</span> : verificationLabel(s.verification)}
                      <div className="muted">{s.verificationNote}</div>
                    </td>
                    <td><span className={`badge ${trust.isTrusted ? 'trusted' : 'untrusted'}`}>{trust.isTrusted ? 'Trusted' : 'Not used'}</span><div className="muted">{trust.reason}</div></td>
                    <td className="actions">
                      {((isFlaggedResearch(s.verification) ? ['Blacklist'] : ['Whitelist', 'Blacklist']) as RuleAction[]).map((a) => (
                        <button key={a} type="button" onClick={() => void run(async () => {
                          await api.admin.addRule({ target: 'Source', value: s.id, action: a, reason: `${a}ed by developer after review.` });
                          return `${a}ed "${s.title}".`;
                        })}>{a}</button>
                      ))}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <div className="card">
            <h2>Global rules (apply to every user)</h2>
            <RuleEditor rules={data.rules}
              sourceTitle={(id) => data.sources.find((s) => s.source.id === id)?.source.title ?? id}
              onAdd={async (r) => { await api.admin.addRule(r); await load(); }}
              onDelete={async (id) => { await api.admin.deleteRule(id); await load(); }} />
          </div>

          <ClaimEditor claims={data.claims}
            onSave={(id, c) => run(async () => { await api.admin.saveClaim(id, c); return `Saved claim ${id}.`; })}
            onReReview={(id, note) => run(async () => { await api.admin.reReview(id, note); return `Recorded the re-review of ${id}.`; })} />

          <div className="card">
            <h2>User notes awaiting review</h2>
            {data.notes.length === 0 ? <p className="muted">None.</p> : (
              <ul>{data.notes.map((n) => <li key={n.id}>{new Date(n.createdAtUtc).toLocaleString()}: {n.userNote}</li>)}</ul>
            )}
          </div>
        </>
      )}
    </section>
  );
}

function ImportPanel({ onImportPmids, onSearch, onVerify }: {
  onImportPmids: (pmids: string[]) => void; onSearch: (term: string, max: number, reviewsOnly: boolean) => void; onVerify: () => void;
}) {
  const [pmids, setPmids] = useState('');
  const [term, setTerm] = useState('');
  const [max, setMax] = useState(10);
  const [reviewsOnly, setReviewsOnly] = useState(true);
  return (
    <div className="card">
      <h2>Import from PubMed</h2>
      <form className="row wrap" onSubmit={(e) => { e.preventDefault(); onSearch(term, max, reviewsOnly); }}>
        <label>Search PubMed<input required value={term} placeholder="resistance training hypertrophy" onChange={(e) => setTerm(e.target.value)} /></label>
        <label>Max<input type="number" min={1} max={50} value={max} onChange={(e) => setMax(Number(e.target.value))} /></label>
        <label className="check"><input type="checkbox" checked={reviewsOnly} onChange={(e) => setReviewsOnly(e.target.checked)} /> Meta-analyses, systematic reviews and guidelines only</label>
        <button type="submit">Search and import</button>
      </form>
      <form className="row wrap" onSubmit={(e) => { e.preventDefault(); onImportPmids(pmids.split(/[\s,]+/).filter(Boolean)); }}>
        <label>PMIDs<input required value={pmids} placeholder="27433992, 28698222" onChange={(e) => setPmids(e.target.value)} /></label>
        <button type="submit">Import</button>
        <button type="button" onClick={onVerify}>Re-verify all PubMed sources</button>
      </form>
    </div>
  );
}

function WebSourcePanel({ onAdd }: { onAdd: (s: { url: string; title: string; authors: string; publisher: string; year: number | null; evidenceType: EvidenceType; developerVerified: boolean }) => void }) {
  const [s, setS] = useState({ url: '', title: '', authors: '', publisher: '', year: '', evidenceType: 'PositionStand' as EvidenceType, developerVerified: false });
  const submit = (e: FormEvent) => { e.preventDefault(); onAdd({ ...s, year: s.year ? Number(s.year) : null }); };
  return (
    <details className="card">
      <summary><h2 className="inline">Add a non-PubMed source (for example a government guideline)</h2></summary>
      <form className="form-grid" onSubmit={submit}>
        <label>URL<input required type="url" value={s.url} onChange={(e) => setS({ ...s, url: e.target.value })} /></label>
        <label>Title<input required value={s.title} onChange={(e) => setS({ ...s, title: e.target.value })} /></label>
        <label>Authors<input value={s.authors} onChange={(e) => setS({ ...s, authors: e.target.value })} /></label>
        <label>Publisher<input required value={s.publisher} onChange={(e) => setS({ ...s, publisher: e.target.value })} /></label>
        <label>Year<input type="number" value={s.year} onChange={(e) => setS({ ...s, year: e.target.value })} /></label>
        <label>Type<select value={s.evidenceType} onChange={(e) => setS({ ...s, evidenceType: e.target.value as EvidenceType })}>{ALL_EVIDENCE_TYPES.map((t) => <option key={t} value={t}>{evidenceTypeLabel(t)}</option>)}</select></label>
        <label className="check span-2"><input type="checkbox" checked={s.developerVerified} onChange={(e) => setS({ ...s, developerVerified: e.target.checked })} /> I opened this page and confirmed its details</label>
        <button className="span-2" type="submit">Add source</button>
      </form>
    </details>
  );
}

const TOPICS: ClaimTopic[] = ['Training', 'Progression', 'Nutrition', 'Recovery', 'Supplements'];
const STATUSES: ClaimStatus[] = ['Draft', 'Approved', 'Retired'];

/** Edit a claim as plain text: parameters as "name = value" lines, citations as "sourceId | where in the source" lines. */
function ClaimEditor({ claims, onSave, onReReview }: {
  claims: ClaimWithStatus[];
  onSave: (id: string, c: Parameters<typeof api.admin.saveClaim>[1]) => void;
  onReReview: (id: string, note: string) => void;
}) {
  const [id, setId] = useState('');
  const [topic, setTopic] = useState<ClaimTopic>('Training');
  const [statement, setStatement] = useState('');
  const [params, setParams] = useState('');
  const [notes, setNotes] = useState('');
  const [citations, setCitations] = useState('');
  const [status, setStatus] = useState<ClaimStatus>('Draft');
  const [searchTerm, setSearchTerm] = useState('');
  const [changeNote, setChangeNote] = useState('');
  const [error, setError] = useState<string | null>(null);
  const selected = claims.find((c) => c.claim.id === id);
  // The review queue first: overdue, due, then claims with newer research to read; the rest in id order.
  const rank = (c: ClaimWithStatus) => (c.review.state === 'Overdue' ? 0 : c.review.state === 'Due' ? 1 : c.claim.newerEvidence.length > 0 ? 2 : 3);
  const sorted = [...claims].sort((a, b) => rank(a) - rank(b) || a.claim.id.localeCompare(b.claim.id));

  function pick(claimId: string) {
    const c = claims.find((x) => x.claim.id === claimId)?.claim;
    setId(claimId);
    if (!c) return;
    setTopic(c.topic);
    setStatement(c.statement);
    setParams(Object.entries(c.parameters).map(([k, v]) => `${k} = ${v}`).join('\n'));
    setNotes(c.parameterNotes ?? '');
    setCitations(c.citations.map((x) => `${x.sourceId} | ${x.locator}`).join('\n'));
    setStatus(c.status);
    setSearchTerm(c.reviewSearchTerm ?? '');
    setChangeNote('');
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    const parameters: Record<string, number> = {};
    for (const line of params.split('\n').map((l) => l.trim()).filter(Boolean)) {
      const [k, v] = line.split('=').map((x) => x.trim());
      if (!k || v === undefined || Number.isNaN(Number(v))) return setError(`Bad parameter line: "${line}"`);
      parameters[k] = Number(v);
    }
    const cites = citations.split('\n').map((l) => l.trim()).filter(Boolean).map((l) => {
      const [sourceId, ...rest] = l.split('|');
      return { sourceId: sourceId.trim(), locator: rest.join('|').trim() };
    });
    onSave(id, { topic, statement, parameters, parameterNotes: notes || null, citations: cites, status, reviewSearchTerm: searchTerm || null, note: changeNote || null });
  }

  return (
    <div className="card">
      <h2>Claims</h2>
      <table>
        <thead><tr><th>Claim</th><th>Status</th><th>Review</th><th>Usable</th><th /></tr></thead>
        <tbody>
          {sorted.map((c) => (
            <tr key={c.claim.id}>
              <td><code>{c.claim.id}</code>{c.claim.parameterNotes && <span className="badge review" title={c.claim.parameterNotes}>operational numbers</span>}</td>
              <td>{c.claim.status} <span className="muted">v{c.claim.version}</span></td>
              <td><ReviewBadge review={c.review} />{c.claim.newerEvidence.length > 0 && <span className="badge review" title="Newer reviews found since the last review">{c.claim.newerEvidence.length} newer</span>}</td>
              <td>{c.isSupported ? 'yes' : <span className="muted">{c.reason}</span>}</td>
              <td><button type="button" onClick={() => pick(c.claim.id)}>Edit</button></td>
            </tr>
          ))}
        </tbody>
      </table>

      <form className="form-grid" onSubmit={submit}>
        <h3 className="span-2">{claims.some((c) => c.claim.id === id) ? `Edit ${id}` : 'New claim'}</h3>
        <label>Claim id<input required pattern="[a-z0-9][a-z0-9.\-]{2,80}" value={id} onChange={(e) => setId(e.target.value)} placeholder="nutrition.protein.build" /></label>
        <label>Topic<select value={topic} onChange={(e) => setTopic(e.target.value as ClaimTopic)}>{TOPICS.map((t) => <option key={t}>{t}</option>)}</select></label>
        <label className="span-2">Statement (paraphrase only what the sources say)<textarea required minLength={10} value={statement} onChange={(e) => setStatement(e.target.value)} /></label>
        <label>Parameters (one "name = value" per line)<textarea value={params} onChange={(e) => setParams(e.target.value)} /></label>
        <label>Citations (one "sourceId | where in source" per line)<textarea required value={citations} onChange={(e) => setCitations(e.target.value)} /></label>
        <label className="span-2">Parameter notes (required if any number is not stated by a source)<textarea value={notes} onChange={(e) => setNotes(e.target.value)} /></label>
        <label>PubMed search for newer reviews<input value={searchTerm} onChange={(e) => setSearchTerm(e.target.value)} placeholder="protein intake resistance training muscle mass" /></label>
        <label>Note for this change (kept in the history)<input value={changeNote} maxLength={1000} onChange={(e) => setChangeNote(e.target.value)} placeholder="Why it changed" /></label>
        <label>Status<select value={status} onChange={(e) => setStatus(e.target.value as ClaimStatus)}>{STATUSES.map((s) => <option key={s}>{s}</option>)}</select></label>
        <button type="submit" className="primary">Save claim</button>
        {error && <div className="error span-2">{error}</div>}
      </form>

      {selected && <ReviewPanel key={`${selected.claim.id}-${selected.claim.version}`} item={selected} onReReview={onReReview} />}
    </div>
  );
}

/** Review dates are whole days in UTC; showing them in local time would move them a day west of Greenwich. */
function utcDate(iso: string) {
  return new Date(iso).toLocaleDateString(undefined, { timeZone: 'UTC' });
}

function ReviewBadge({ review }: { review: ReviewStatus }) {
  if (review.state === 'NotApplicable') return <span className="muted">none</span>;
  const due = review.dueUtc ? utcDate(review.dueUtc) : '';
  if (review.state === 'Overdue') return <span className="badge bad" title="Withheld from users until re-reviewed">overdue, withheld</span>;
  if (review.state === 'Due') return <span className="badge review" title={`Withheld from ${utcDate(review.withheldFromUtc!)} unless re-reviewed`}>due since {due}</span>;
  // With no review calendar configured (the default), reviews are triggered by events, so there is no due date.
  return review.dueUtc ? <span className="muted">due {due}</span> : <span className="muted">up to date</span>;
}

/**
 * The approval record of one claim (ADR-016): who reviewed it last, newer reviews to read, a way to record that
 * it still stands, and every earlier version with who changed it and why.
 */
function ReviewPanel({ item, onReReview }: { item: ClaimWithStatus; onReReview: (id: string, note: string) => void }) {
  const c = item.claim;
  const [note, setNote] = useState('');
  const [history, setHistory] = useState<ClaimRevision[] | null>(null);
  const [error, setError] = useState<unknown>(null);

  async function loadHistory() {
    try {
      setHistory(await api.admin.revisions(c.id));
    } catch (e) {
      setError(e);
    }
  }

  return (
    <div className="review-panel">
      <h3>Review record for <code>{c.id}</code></h3>
      <p>
        {c.reviewedAtUtc ? <>Last reviewed by {c.reviewedBy} on {utcDate(c.reviewedAtUtc)}. </> : 'Not reviewed. '}
        Current version: {c.version}.
      </p>
      {c.newerEvidence.length > 0 && (
        <>
          <p>Reviews and guidelines published since then (read them before re-reviewing):</p>
          <ul>
            {c.newerEvidence.map((n) => (
              <li key={n.pmid}>
                <a href={`https://pubmed.ncbi.nlm.nih.gov/${n.pmid}/`} target="_blank" rel="noreferrer">{n.title}</a>
                {n.year && <span className="muted"> ({n.year})</span>}
              </li>
            ))}
          </ul>
        </>
      )}
      {c.status === 'Approved' && (
        <form className="row wrap" onSubmit={(e) => { e.preventDefault(); onReReview(c.id, note); }}>
          <label className="grow">What did you check?<input required minLength={10} maxLength={1000} value={note} onChange={(e) => setNote(e.target.value)} placeholder="Re-read both sources and the newer review; conclusions unchanged." /></label>
          <button type="submit">Still stands: record re-review</button>
        </form>
      )}
      {history === null ? (
        <button type="button" onClick={() => void loadHistory()}>Show history</button>
      ) : (
        <table>
          <thead><tr><th>Version</th><th>Change</th><th>By</th><th>When</th><th>Note</th><th>Statement then</th></tr></thead>
          <tbody>
            {history.map((r) => (
              <tr key={r.id}>
                <td>{r.version}</td>
                <td>{r.change}</td>
                <td>{r.changedBy}</td>
                <td>{new Date(r.changedAtUtc).toLocaleString()}</td>
                <td>{r.note ?? ''}</td>
                <td className="muted">{r.snapshot.statement}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <ErrorBox error={error} />
    </div>
  );
}

/**
 * Shown at the top of the Developer page when PubMed marks any source as retracted or under an expression of
 * concern. Those claims are already withheld from users; this lists what needs re-review.
 */
function FlaggedWarning({ sources, claims }: { sources: SourceWithTrust[]; claims: ClaimWithStatus[] }) {
  const flagged = sources.filter(({ source }) => isFlaggedResearch(source.verification)).map(({ source }) => source);
  if (flagged.length === 0) return null;
  const ids = new Set(flagged.map((s) => s.id));
  const affected = claims.filter((c) => c.claim.citations.some((ct) => ids.has(ct.sourceId)));
  return (
    <div className="warning" role="alert">
      <strong>{flagged.length === 1 ? '1 source is' : `${flagged.length} sources are`} retracted or flagged by the journal.</strong>{' '}
      Claims citing {flagged.length === 1 ? 'it' : 'them'} are withheld from users until you remove the citation or retire the claim.
      <ul>
        {flagged.map((s) => <li key={s.id}>{verificationLabel(s.verification)}: {s.title}</li>)}
      </ul>
      {affected.length > 0 && <div>Claims to re-review: {affected.map((c) => <code key={c.claim.id}>{c.claim.id} </code>)}</div>}
    </div>
  );
}
