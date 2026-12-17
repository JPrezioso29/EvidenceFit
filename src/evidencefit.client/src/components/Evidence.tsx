import type { ReactNode } from 'react';
import type { CitationView, ExcludedCitation, NewerEvidence, Recommendation } from '../api/types';

/** "MetaAnalysis" -> "Meta analysis". The one place evidence types are turned into display text. */
export function evidenceTypeLabel(type: string): string {
  const words = type.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

/** One citation, formatted like a reference list entry, with links to PubMed and the DOI. */
export function Citation({ c }: { c: CitationView }) {
  return (
    <li className="citation">
      <span>{c.authors}{c.year ? ` (${c.year})` : ''}. </span>
      <a href={c.url} target="_blank" rel="noreferrer">{c.title}</a>
      <span> <em>{c.journal}</em>.</span>
      {c.doi && <span> <a href={`https://doi.org/${c.doi}`} target="_blank" rel="noreferrer">doi:{c.doi}</a></span>}
      <span className="muted"> [{evidenceTypeLabel(c.evidenceType)}; {c.locator}]</span>
    </li>
  );
}

/** The sources behind a recommendation, plus any the user's or developer's rules excluded. Always visible. */
export function Citations({ citations, excluded }: { citations: CitationView[]; excluded?: ExcludedCitation[] }) {
  return (
    <details className="citations" open={citations.length <= 2}>
      <summary>Sources ({citations.length})</summary>
      <ol>{citations.map((c) => <Citation key={c.sourceId + c.locator} c={c} />)}</ol>
      {excluded && excluded.length > 0 && <Excluded items={excluded} />}
    </details>
  );
}

function Excluded({ items }: { items: ExcludedCitation[] }) {
  return (
    <div className="excluded">
      <strong>Not used ({items.length}):</strong>
      <ul>{items.map((e) => <li key={e.sourceId}>{e.title.replace(/\.$/, '')}: {e.reason}</li>)}</ul>
    </div>
  );
}

/** Shown instead of advice when no trusted evidence supports it. "Better no answer than a wrong one." */
export function NoAnswer({ reason, excluded }: { reason: string | null; excluded?: ExcludedCitation[] }) {
  return (
    <div className="no-answer" role="note">
      <strong>No answer.</strong> {reason ?? 'No trusted evidence supports a recommendation here.'}
      {excluded && excluded.length > 0 && <Excluded items={excluded} />}
    </div>
  );
}

/**
 * Renders any Recommendation: the value (via `render`), its summary, caveats and citations; or a NoAnswer.
 * Every page shows advice through this component, so citations can never be left off by accident.
 */
export function RecommendationView<T>({ rec, render }: { rec: Recommendation<T>; render?: (value: T) => ReactNode }) {
  if (!rec.hasAnswer || rec.value === null) return <NoAnswer reason={rec.noAnswerReason} excluded={rec.excludedCitations} />;
  return (
    <div className="recommendation">
      {render && <div className="rec-value">{render(rec.value)}</div>}
      {rec.summary && <p className="rec-summary">{rec.summary}</p>}
      {rec.caveats.map((c) => <p key={c} className="caveat">{c}</p>)}
      <Citations citations={rec.citations} excluded={rec.excludedCitations} />
      <NewerResearch papers={rec.newerResearch ?? []} />
    </div>
  );
}

/** Newer reviews on the topic, linked to PubMed, for the user to read; the app does not interpret them. */
function NewerResearch({ papers }: { papers: NewerEvidence[] }) {
  if (papers.length === 0) return null;
  return (
    <details className="citations newer">
      <summary>Newer research ({papers.length}), not compared with this advice</summary>
      <ol>
        {papers.map((n) => (
          <li key={n.pmid}>
            <a href={`https://pubmed.ncbi.nlm.nih.gov/${n.pmid}/`} target="_blank" rel="noreferrer">{n.title}</a>
            {n.year && <span className="muted"> ({n.year})</span>}
          </li>
        ))}
      </ol>
    </details>
  );
}

export function ErrorBox({ error }: { error: unknown }) {
  if (!error) return null;
  return <div className="error" role="alert">{error instanceof Error ? error.message : String(error)}</div>;
}
