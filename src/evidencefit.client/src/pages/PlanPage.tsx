import { useState, type FormEvent } from 'react';
import { api } from '../api/client';
import { ALL_EQUIPMENT, ALL_MUSCLES, type AdjustmentInput, type AdjustmentType, type PlanView } from '../api/types';
import { ErrorBox, NoAnswer, RecommendationView } from '../components/Evidence';
import { useLoad, useProfile } from '../profile';

const ADJUSTMENT_LABELS: Record<AdjustmentType, string> = {
  ChangeDaysPerWeek: 'Change training days per week',
  ExcludeExercise: 'Remove an exercise (pain, no access, dislike)',
  IncludeExercise: 'Allow a removed exercise again',
  SetEquipment: 'Change available equipment',
  EmphasizeMuscle: 'Emphasize a muscle (more weekly sets)',
  RemoveEmphasis: 'Stop emphasizing a muscle',
  Note: 'Something else (saved as a note; not read by a person)',
};

/** The active plan, its evidence, and the adjustment request form. */
export default function PlanPage() {
  const { profile, refresh } = useProfile();
  const userId = profile!.id;
  const plan = useLoad(() => api.plan.active(userId), [userId]);
  const history = useLoad(() => api.plan.adjustments(userId), [userId]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  async function generate() {
    setBusy(true);
    setError(null);
    try {
      plan.setData(await api.plan.generate(userId));
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <section>
      <h1>Your plan</h1>
      <ErrorBox error={plan.error ?? error} />
      {plan.loading && <p>Loading…</p>}

      {!plan.loading && !plan.data && (
        <div className="card">
          <p>No plan yet. The plan is built from your profile and only from evidence that is currently trusted.</p>
          <button className="primary" disabled={busy} onClick={generate}>Generate my plan</button>
        </div>
      )}

      {plan.data && <PlanDetails plan={plan.data} onRegenerate={generate} busy={busy} />}

      {plan.data && (
        <AdjustmentForm
          userId={userId}
          plan={plan.data}
          onDone={async (newPlan) => {
            if (newPlan) plan.setData(newPlan);
            await refresh();
            await history.reload();
          }}
        />
      )}

      {history.data && history.data.length > 0 && (
        <div className="card">
          <h2>Your requests</h2>
          <table>
            <thead><tr><th>When</th><th>Request</th><th>Result</th><th>Details</th></tr></thead>
            <tbody>
              {history.data.map((a) => (
                <tr key={a.id}>
                  <td>{new Date(a.createdAtUtc).toLocaleString()}</td>
                  <td>{ADJUSTMENT_LABELS[a.type]}{a.userNote ? `: "${a.userNote}"` : ''}</td>
                  <td><span className={`badge ${a.status.toLowerCase()}`}>{a.status}</span></td>
                  <td>{a.outcome}{a.resultingPlanVersion ? ` (plan v${a.resultingPlanVersion})` : ''}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

function PlanDetails({ plan, onRegenerate, busy }: { plan: PlanView; onRegenerate: () => void; busy: boolean }) {
  return (
    <>
      <div className="card">
        <div className="row spread">
          <div>
            <h2>{plan.splitName} · version {plan.version}</h2>
            <p className="muted">{plan.origin} · {new Date(plan.createdAtUtc).toLocaleDateString()}</p>
          </div>
          <button disabled={busy} onClick={onRegenerate}>Regenerate from profile</button>
        </div>
        {plan.hasUnsupportedParts && (
          <div className="warning">Part of this plan relies on evidence that is no longer trusted (for example a source you blacklisted). Those parts are hidden below. Regenerate to get a plan built only from trusted evidence.</div>
        )}
        {plan.warnings.map((w) => <div key={w} className="warning">{w}</div>)}
        <h3>Why the plan looks like this</h3>
        {plan.rationale.map((r, i) => <RecommendationView key={i} rec={r} />)}
      </div>

      {plan.days.map((d) => (
        <div className="card" key={d.index}>
          <h2>Day {d.index + 1}: {d.name}</h2>
          <table>
            <thead><tr><th>Exercise</th><th>Sets x reps</th><th>Effort</th><th>Rest</th></tr></thead>
            <tbody>
              {d.exercises.map((x) => (
                <tr key={x.exerciseId}>
                  <td>{x.exerciseName}<div className="muted">{x.primaryMuscle}{x.isCompound ? ' · multi-joint' : ''}</div></td>
                  {x.prescription.hasAnswer && x.prescription.value ? (
                    <>
                      <td>{x.prescription.value.sets} x {x.prescription.value.repMin}-{x.prescription.value.repMax}</td>
                      <td>{x.prescription.value.targetRirMin !== null ? `${x.prescription.value.targetRirMin}-${x.prescription.value.targetRirMax} reps in reserve` : <span className="muted">no trusted guidance</span>}</td>
                      <td>{x.prescription.value.restSeconds !== null ? `${x.prescription.value.restSeconds / 60} min` : <span className="muted">no trusted guidance</span>}</td>
                    </>
                  ) : (
                    <td colSpan={3}><NoAnswer reason={x.prescription.noAnswerReason} /></td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
          <details className="citations">
            <summary>Sources for this day's prescriptions</summary>
            {d.exercises.filter((x) => x.prescription.hasAnswer).slice(0, 1).map((x) => <RecommendationView key={x.exerciseId} rec={x.prescription} />)}
          </details>
        </div>
      ))}
    </>
  );
}

function AdjustmentForm({ userId, plan, onDone }: { userId: string; plan: PlanView; onDone: (p: PlanView | null) => Promise<void> }) {
  const { profile } = useProfile();
  const exercises = useLoad(() => api.exercises(), []);
  const [type, setType] = useState<AdjustmentType>('ExcludeExercise');
  const [input, setInput] = useState<AdjustmentInput>({ type: 'ExcludeExercise' });
  const [result, setResult] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);

  const inPlan = new Set(plan.days.flatMap((d) => d.exercises.map((x) => x.exerciseId)));
  const excluded = profile?.excludedExerciseIds ?? [];

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    setError(null);
    setResult(null);
    try {
      const out = await api.plan.adjust(userId, { ...input, type });
      setResult(`${out.request.status}: ${out.request.outcome}`);
      await onDone(out.plan);
    } catch (e) {
      setError(e);
    }
  }

  return (
    <form className="card form-grid" onSubmit={submit}>
      <h2 className="span-2">Request a change</h2>
      <label className="span-2">What would you like to change?
        <select value={type} onChange={(e) => { setType(e.target.value as AdjustmentType); setInput({ type: e.target.value as AdjustmentType }); }}>
          {Object.entries(ADJUSTMENT_LABELS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </select>
      </label>

      {type === 'ChangeDaysPerWeek' && (
        <label>Days per week
          <select value={input.daysPerWeek ?? ''} required onChange={(e) => setInput({ ...input, daysPerWeek: Number(e.target.value) })}>
            <option value="" disabled>Choose…</option>
            {[2, 3, 4, 5, 6].map((d) => <option key={d} value={d}>{d}</option>)}
          </select>
        </label>
      )}

      {(type === 'ExcludeExercise' || type === 'IncludeExercise') && exercises.data && (
        <label>Exercise
          <select value={input.exerciseId ?? ''} required onChange={(e) => setInput({ ...input, exerciseId: e.target.value })}>
            <option value="" disabled>Choose…</option>
            {exercises.data
              .filter((x) => (type === 'ExcludeExercise' ? inPlan.has(x.id) : excluded.includes(x.id)))
              .map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}
          </select>
        </label>
      )}

      {type === 'SetEquipment' && (
        <fieldset className="span-2">
          <legend>Equipment available</legend>
          {ALL_EQUIPMENT.map((e) => (
            <label key={e} className="check">
              <input type="checkbox" checked={input.equipment?.includes(e) ?? false}
                onChange={() => setInput({ ...input, equipment: input.equipment?.includes(e) ? input.equipment.filter((x) => x !== e) : [...(input.equipment ?? []), e] })} /> {e}
            </label>
          ))}
        </fieldset>
      )}

      {(type === 'EmphasizeMuscle' || type === 'RemoveEmphasis') && (
        <label>Muscle
          <select value={input.muscle ?? ''} required onChange={(e) => setInput({ ...input, muscle: e.target.value as AdjustmentInput['muscle'] })}>
            <option value="" disabled>Choose…</option>
            {ALL_MUSCLES.map((m) => <option key={m} value={m}>{m}</option>)}
          </select>
        </label>
      )}

      <label className="span-2">Reason or note {type === 'Note' ? '(required)' : '(optional)'}
        <textarea required={type === 'Note'} maxLength={1000} value={input.userNote ?? ''} onChange={(e) => setInput({ ...input, userNote: e.target.value })} />
      </label>
      <div className="span-2 row">
        <button className="primary" type="submit">Submit request</button>
        {result && <span className="ok">{result}</span>}
      </div>
      <p className="span-2 muted">Changes are only made with rules backed by trusted evidence. If a request would leave you without a valid plan, nothing changes and you'll see why.</p>
      <ErrorBox error={error} />
    </form>
  );
}

