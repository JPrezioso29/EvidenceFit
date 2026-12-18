import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api/client';
import type { LoggedWorkoutView, NextExerciseView, NextWorkoutView, UnitSystem } from '../api/types';
import { ErrorBox, NoAnswer, RecommendationView } from '../components/Evidence';
import { useLoad, useProfile } from '../profile';
import { toDisplay, toKg, unitLabel } from '../units';
import { PlateLine } from '../workout/PlateLine';
import { RestTimerBar } from '../workout/RestTimerBar';
import { barWeightFrom, DEFAULT_BAR, isSavableBar } from '../workout/plates';
import { mergeDraft } from '../workout/draft';
import { loadSettings, saveSettings } from '../settings';
import { startRest, type RestState } from '../workout/restTimer';

interface SetRow { weight: string; reps: string; rir: string }

/** Reps in reserve options. RPE = 10 - RIR (Zourdos et al. 2016). */
const RIR_OPTIONS = [
  { value: '0', label: '0: could not do another rep (RPE 10)' },
  { value: '1', label: '1 more rep possible (RPE 9)' },
  { value: '2', label: '2 more reps (RPE 8)' },
  { value: '3', label: '3 more reps (RPE 7)' },
  { value: '4', label: '4 more reps (RPE 6)' },
  { value: '5', label: '5 or more (RPE 5 or less)' },
];

/**
 * The training loop: shows today's session with loads adjusted from your last log, lets you record every set
 * (weight, reps, difficulty as reps in reserve), and then shows how each exercise changes next time.
 * Entering a set's reps starts the rest timer at the exercise's prescribed rest; barbell exercises show the plates
 * per side for each weight (workout/). What is typed is saved to the data file as it is typed (a draft, ADR-025),
 * so closing the app mid-workout loses nothing; saving the workout replaces the draft.
 */
export default function WorkoutPage() {
  const { profile } = useProfile();
  const userId = profile!.id;
  const units = profile!.units;
  const [day, setDay] = useState<number | undefined>(undefined);
  const next = useLoad(() => api.workouts.next(userId, day), [userId, day]);
  const [rows, setRows] = useState<Record<string, SetRow[]>>({});
  const [result, setResult] = useState<LoggedWorkoutView | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [saving, setSaving] = useState(false);
  const [swapping, setSwapping] = useState(false);
  const [rest, setRest] = useState<RestState | null>(null);
  const [bar, setBar] = useState(DEFAULT_BAR[units]);
  const [restored, setRestored] = useState(false);
  const draftTimer = useRef<number | undefined>(undefined);
  const draftSaving = useRef<Promise<unknown>>(Promise.resolve());
  const barTimer = useRef<number | undefined>(undefined);

  useEffect(() => {
    let current = true;
    void loadSettings().then((s) => { if (current) setBar(barWeightFrom(s.barWeight, units)); });
    return () => { current = false; };
  }, [units]);

  // Fresh rows for the day, with any unsaved entries from earlier put back.
  useEffect(() => {
    if (!next.data) return;
    const workout = next.data;
    let current = true;
    void api.workouts.draft(userId).catch(() => null).then((draft) => {
      if (!current) return;
      const merged = mergeDraft(initialRows(workout, units), workout.dayIndex, draft);
      setRows(merged.rows);
      setRestored(merged.restored);
    });
    return () => { current = false; };
  }, [next.data, units, userId]);

  // Sends the entries shortly after the last keystroke; leaving the page sends any that are waiting.
  const pendingDraft = useRef<(() => void) | null>(null);
  const saveDraftSoon = (planId: string, dayIndex: number, sets: Record<string, SetRow[]>) => {
    window.clearTimeout(draftTimer.current);
    const send = () => {
      pendingDraft.current = null;
      draftSaving.current = api.workouts.saveDraft(userId, { planId, dayIndex, sets }).catch(() => {});
    };
    pendingDraft.current = send;
    draftTimer.current = window.setTimeout(send, 400);
  };
  const flushDraft = async () => {
    window.clearTimeout(draftTimer.current);
    pendingDraft.current?.();
    await draftSaving.current;
  };
  useEffect(() => {
    const onHide = () => { window.clearTimeout(draftTimer.current); pendingDraft.current?.(); };
    window.addEventListener('pagehide', onHide);
    return () => { window.removeEventListener('pagehide', onHide); onHide(); };
  }, []);

  const changeBar = (w: number) => {
    setBar(w);
    window.clearTimeout(barTimer.current);
    if (isSavableBar(w, units)) barTimer.current = window.setTimeout(() => void saveSettings({ barWeight: { [units]: w } }).catch(() => {}), 400);
  };

  if (next.loading) return <p>Loading…</p>;
  if (next.error) return <ErrorBox error={next.error} />;
  if (!next.data) return <div className="card"><p>No plan yet. <Link to="/plan">Generate your plan</Link> first.</p></div>;

  const workout = next.data;

  // A stalled exercise can be swapped out: this is the same "remove an exercise" request as on the Plan page,
  // so the plan is regenerated with another exercise for that muscle, and the change is recorded in the history.
  async function swap(x: NextExerciseView) {
    if (!window.confirm(`Remove ${x.exerciseName} from your plan? Your plan is regenerated with another exercise for the same muscle. You can add it back on the Plan page.`)) return;
    setSwapping(true);
    setError(null);
    try {
      await flushDraft(); // the new plan reloads the page; the entries come back from the draft
      const outcome = await api.plan.adjust(userId, { type: 'ExcludeExercise', exerciseId: x.exerciseId });
      if (!outcome.plan) throw new Error(outcome.request.outcome ?? 'The plan could not be changed.');
      await next.reload();
    } catch (e) {
      setError(e);
    } finally {
      setSwapping(false);
    }
  }
  // Every change to the rows also goes to the draft.
  const changeRows = (change: (r: Record<string, SetRow[]>) => Record<string, SetRow[]>) => {
    const changed = change(rows);
    setRows(changed);
    saveDraftSoon(workout.planId, workout.dayIndex, changed);
  };
  const update = (id: string, i: number, field: keyof SetRow, value: string) =>
    changeRows((r) => ({ ...r, [id]: r[id].map((row, j) => (j === i ? { ...row, [field]: value } : row)) }));

  async function startOver() {
    if (!window.confirm('Clear the sets you entered for this workout?')) return;
    window.clearTimeout(draftTimer.current);
    pendingDraft.current = null;
    await draftSaving.current;
    await api.workouts.discardDraft(userId).catch(() => {});
    setRows(initialRows(workout, units));
    setRestored(false);
  }

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    setError(null);
    setSaving(true);
    try {
      const exercises = workout.exercises
        .map((x) => ({
          exerciseId: x.exerciseId,
          sets: rows[x.exerciseId]
            .filter((r) => r.reps !== '' && Number(r.reps) > 0)
            .map((r) => ({ weightKg: toKg(Number(r.weight || 0), units), reps: Number(r.reps), rir: r.rir === '' ? null : Number(r.rir) })),
        }))
        .filter((x) => x.sets.length > 0);
      if (exercises.length === 0) throw new Error('Enter reps for at least one set.');
      // A draft still on its way must arrive before the workout, which removes it; otherwise it would come back.
      await flushDraft();
      setResult(await api.workouts.log(userId, { dayIndex: workout.dayIndex, exercises }));
      window.scrollTo({ top: 0, behavior: 'smooth' });
    } catch (e) {
      setError(e);
    } finally {
      setSaving(false);
    }
  }

  if (result) {
    return (
      <section>
        <h1>Saved. Here is what changes next time</h1>
        {result.nextTime.map((x) => (
          <div className="card" key={x.exerciseId}>
            <h2>{x.exerciseName}</h2>
            <RecommendationView rec={x.load} render={(d) => <strong>{d.instruction}</strong>} />
          </div>
        ))}
        <button className="primary" onClick={() => { setResult(null); setDay(undefined); void next.reload(); }}>Show my next workout</button>
      </section>
    );
  }

  return (
    <section>
      <div className="row spread">
        <h1>Day {workout.dayIndex + 1}: {workout.dayName}</h1>
        <label>Switch day{' '}
          <select value={workout.dayIndex} onChange={(e) => setDay(Number(e.target.value))}>
            {Array.from({ length: workout.dayCount }, (_, i) => <option key={i} value={i}>Day {i + 1}</option>)}
          </select>
        </label>
      </div>
      <p className="muted">
        For each set, record the weight, the reps you did, and how many more reps you could have done (reps in reserve).
        The app uses this to set the next session's load. Leave a set's reps empty to skip it.
      </p>

      {restored && (
        <div className="ok card row spread">
          <span>The sets you entered earlier are back. They are not part of your history until you press Save.</span>
          <button type="button" onClick={() => void startOver()}>Clear them</button>
        </div>
      )}
      <form onSubmit={submit}>
        {workout.exercises.map((x) => (
          <ExerciseCard key={x.exerciseId} x={x} units={units} rows={rows[x.exerciseId] ?? []} onSwap={() => void swap(x)} swapping={swapping}
            bar={bar} onBarChange={changeBar}
            onRest={(seconds) => setRest(startRest(x.exerciseName, seconds, Date.now()))}
            onChange={(i, f, v) => update(x.exerciseId, i, f, v)}
            onAddSet={() => changeRows((r) => ({ ...r, [x.exerciseId]: [...(r[x.exerciseId] ?? []), { ...(r[x.exerciseId]?.at(-1) ?? { weight: '', reps: '', rir: '' }), reps: '', rir: '' }] }))} />
        ))}
        <ErrorBox error={error} />
        <button className="primary" type="submit" disabled={saving}>Save workout</button>
      </form>
      {rest && <RestTimerBar rest={rest} onChange={setRest} onClose={() => setRest(null)} />}
    </section>
  );
}

function ExerciseCard({ x, units, rows, onChange, onAddSet, onSwap, swapping, onRest, bar, onBarChange }: {
  x: NextExerciseView; units: UnitSystem; rows: SetRow[];
  onChange: (i: number, field: keyof SetRow, value: string) => void; onAddSet: () => void;
  onSwap: () => void; swapping: boolean; onRest: (seconds: number) => void;
  bar: number; onBarChange: (w: number) => void;
}) {
  const p = x.prescription.value;
  const restSeconds = p?.restSeconds ?? null;
  // Reps typed into a set that was empty mean the set is done: start the rest when the person moves on.
  // Correcting a set that already had reps does not restart it.
  const repsAtFocus = useRef<string>('');
  return (
    <div className="card">
      <h2>{x.exerciseName}</h2>
      {p && (
        <p className="target">
          Target: {p.sets} sets of {p.repMin}-{p.repMax} reps
          {p.targetRirMin !== null && `, ${p.targetRirMin}-${p.targetRirMax} reps in reserve`}
          {p.restSeconds !== null && `, rest ${p.restSeconds / 60} min`}
        </p>
      )}
      {/* With no supported prescription the load advice is withheld too; show the prescription's own reason,
          which names the excluded sources (for example a source the user blacklisted). */}
      {x.prescription.hasAnswer
        ? <RecommendationView rec={x.load} render={(d) => <strong>{d.instruction}</strong>} />
        : <NoAnswer reason={x.prescription.noAnswerReason} excluded={x.prescription.excludedCitations} />}
      {x.stall && (
        <div className="stall">
          <h3>Progress has stalled</h3>
          <RecommendationView rec={x.stall} render={(s) => (
            <ul>{s.options.map((o) => <li key={o}>{o}</li>)}</ul>
          )} />
          {x.stall.value && x.stall.value.alternatives.length > 0 && (
            <button type="button" onClick={onSwap} disabled={swapping}>Swap {x.exerciseName} out of my plan</button>
          )}
        </div>
      )}
      {x.lastSets.length > 0 && (
        <p className="muted">Last time: {x.lastSets.map((s) => `${toDisplay(s.weightKg, units)}${unitLabel(units)} x ${s.reps}${s.rir !== null ? ` @${s.rir} RIR` : ''}`).join(', ')}</p>
      )}
      <table className="sets">
        <thead><tr><th>Set</th><th>Weight ({unitLabel(units)})</th><th>Reps</th><th>Reps in reserve</th></tr></thead>
        <tbody>
          {rows.map((r, i) => (
            <tr key={i}>
              <td>{i + 1}</td>
              <td><input aria-label={`${x.exerciseName}, set ${i + 1} weight`} type="number" step="0.5" min={0} value={r.weight} onChange={(e) => onChange(i, 'weight', e.target.value)} /></td>
              <td><input aria-label={`${x.exerciseName}, set ${i + 1} reps`} type="number" min={0} max={100} value={r.reps}
                onFocus={(e) => { repsAtFocus.current = e.target.value; }}
                onBlur={(e) => { if (restSeconds !== null && repsAtFocus.current === '' && Number(e.target.value) > 0) onRest(restSeconds); }}
                onChange={(e) => onChange(i, 'reps', e.target.value)} /></td>
              <td>
                <select aria-label={`${x.exerciseName}, set ${i + 1} reps in reserve`} value={r.rir} onChange={(e) => onChange(i, 'rir', e.target.value)}>
                  <option value="">not recorded</option>
                  {RIR_OPTIONS.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
                </select>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {x.usesBarbell && <PlateLine weights={rows.map((r) => Number(r.weight))} units={units} bar={bar} onBarChange={onBarChange} />}
      <div className="row wrap">
        <button type="button" onClick={onAddSet}>Add set</button>
        {restSeconds !== null && <button type="button" onClick={() => onRest(restSeconds)}>Start rest timer ({restSeconds / 60} min)</button>}
      </div>
    </div>
  );
}

/** One row per planned set, pre-filled with the recommended load (or last load, or 0 for body-weight moves). */
function initialRows(w: NextWorkoutView, units: UnitSystem): Record<string, SetRow[]> {
  const out: Record<string, SetRow[]> = {};
  for (const x of w.exercises) {
    const sets = x.prescription.value?.sets ?? Math.max(x.lastSets.length, 3);
    const kg = x.load.value?.loadKg ?? x.lastSets[0]?.weightKg ?? (x.isBodyweight ? 0 : null);
    const weight = kg === null ? '' : String(toDisplay(kg, units));
    out[x.exerciseId] = Array.from({ length: sets }, () => ({ weight, reps: '', rir: '' }));
  }
  return out;
}
