import { useState } from 'react';
import { api } from '../api/client';
import type { ExerciseProgress, Muscle, ProgressView, UnitSystem } from '../api/types';
import { ErrorBox } from '../components/Evidence';
import { useLoad, useProfile } from '../profile';
import { toDisplay, unitLabel } from '../units';

/**
 * Progress charts from the user's own logs. These summarize data by arithmetic only and make no recommendation,
 * so they carry no citations (advice about a stall appears on the Workout page, with its sources).
 * Charts are plain SVG: two simple charts do not justify a charting library. Each has a table view.
 */
export default function ProgressPage() {
  const { profile } = useProfile();
  const userId = profile!.id;
  const units = profile!.units;
  const [weeks, setWeeks] = useState(12);
  const data = useLoad(() => api.workouts.progress(userId, weeks), [userId, weeks]);

  return (
    <section>
      <div className="row spread">
        <h1>Progress</h1>
        <label className="inline">Show the last
          <select value={weeks} onChange={(e) => setWeeks(Number(e.target.value))} aria-label="Time range">
            {[4, 12, 26, 52].map((w) => <option key={w} value={w}>{w} weeks</option>)}
          </select>
        </label>
      </div>
      <ErrorBox error={data.error} />
      {data.loading && <p>Loading…</p>}
      {data.data && (data.data.exercises.length === 0
        ? <div className="card"><p>No workouts logged in this period yet. Log a workout and your progress appears here.</p></div>
        : <>
            <ExerciseChart data={data.data} units={units} />
            <WeeklySetsChart data={data.data} />
          </>)}
    </section>
  );
}

// ---------- Shared chart geometry ----------

const W = 720;
const H = 260;
const PAD = { top: 16, right: 16, bottom: 32, left: 48 };

/** Round "nice" axis ticks covering [min, max]. */
function ticks(min: number, max: number, count = 4): number[] {
  if (max <= min) max = min + 1;
  const raw = (max - min) / count;
  const mag = 10 ** Math.floor(Math.log10(raw));
  const step = [1, 2, 2.5, 5, 10].map((m) => m * mag).find((s) => s >= raw) ?? raw;
  const start = Math.floor(min / step) * step;
  const out: number[] = [];
  for (let v = start; v <= max + step * 0.5; v += step) out.push(Math.round(v * 100) / 100);
  return out;
}

const dateLabel = (iso: string) => new Date(iso).toLocaleDateString(undefined, { month: 'short', day: 'numeric' });
/** Week starts are midnight UTC; showing them in local time would shift them a day west of UTC. */
const weekLabel = (iso: string) => new Date(iso).toLocaleDateString(undefined, { month: 'short', day: 'numeric', timeZone: 'UTC' });

// ---------- Chart 1: top set per session for one exercise ----------

function ExerciseChart({ data, units }: { data: ProgressView; units: UnitSystem }) {
  const [exerciseId, setExerciseId] = useState(data.exercises[0].exerciseId);
  const [hover, setHover] = useState<number | null>(null);
  const [asTable, setAsTable] = useState(false);
  const ex: ExerciseProgress = data.exercises.find((e) => e.exerciseId === exerciseId) ?? data.exercises[0];

  // Body-weight exercises are charted by reps; everything else by the heaviest set's weight.
  const byReps = ex.isBodyweight || ex.points.every((p) => p.topWeightKg === 0);
  const value = (p: ExerciseProgress['points'][number]) => (byReps ? p.topReps : toDisplay(p.topWeightKg, units));
  const yName = byReps ? 'Reps (best set)' : `Heaviest set (${unitLabel(units)})`;

  const values = ex.points.map(value);
  const yTicks = ticks(Math.min(...values) * 0.9, Math.max(...values) * 1.05);
  const [y0, y1] = [yTicks[0], yTicks[yTicks.length - 1]];
  const times = ex.points.map((p) => new Date(p.performedAtUtc).getTime());
  const [t0, t1] = [Math.min(...times), Math.max(...times)];
  const x = (t: number) => PAD.left + (t1 === t0 ? (W - PAD.left - PAD.right) / 2 : ((t - t0) / (t1 - t0)) * (W - PAD.left - PAD.right));
  const y = (v: number) => H - PAD.bottom - ((v - y0) / (y1 - y0)) * (H - PAD.top - PAD.bottom);
  const pts = ex.points.map((p, i) => ({ p, cx: x(times[i]), cy: y(values[i]) }));
  const tip = hover !== null ? pts[hover] : null;

  return (
    <div className="card">
      <div className="row spread">
        <h2>Best set per session</h2>
        <div className="row">
          <select value={ex.exerciseId} onChange={(e) => { setExerciseId(e.target.value); setHover(null); }} aria-label="Exercise">
            {data.exercises.map((e) => <option key={e.exerciseId} value={e.exerciseId}>{e.exerciseName}</option>)}
          </select>
          <button type="button" onClick={() => setAsTable(!asTable)}>{asTable ? 'Show chart' : 'Show table'}</button>
        </div>
      </div>
      <p className="muted">{yName}. A rising line means you lifted more. Logged sets only; this is your data, not advice.</p>

      {asTable ? (
        <table>
          <thead><tr><th>Date</th><th>Best set</th><th>Sets</th>{!byReps && <th>Volume ({unitLabel(units)})</th>}</tr></thead>
          <tbody>
            {ex.points.map((p) => (
              <tr key={p.performedAtUtc}>
                <td>{dateLabel(p.performedAtUtc)}</td>
                <td>{byReps ? `${p.topReps} reps` : `${toDisplay(p.topWeightKg, units)} ${unitLabel(units)} x ${p.topReps}`}</td>
                <td>{p.sets}</td>
                {!byReps && <td>{toDisplay(p.volumeKg, units)}</td>}
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <div className="chart">
          <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={`${yName} for ${ex.exerciseName} over time`} onMouseLeave={() => setHover(null)}>
            {yTicks.map((t) => (
              <g key={t}>
                <line className="grid" x1={PAD.left} x2={W - PAD.right} y1={y(t)} y2={y(t)} />
                <text className="axis" x={PAD.left - 8} y={y(t)} textAnchor="end" dominantBaseline="middle">{t}</text>
              </g>
            ))}
            {pts.length > 0 && (
              <>
                <text className="axis" x={pts[0].cx} y={H - 10} textAnchor="start">{dateLabel(pts[0].p.performedAtUtc)}</text>
                {pts.length > 1 && <text className="axis" x={pts[pts.length - 1].cx} y={H - 10} textAnchor="end">{dateLabel(pts[pts.length - 1].p.performedAtUtc)}</text>}
              </>
            )}
            {tip && <line className="crosshair" x1={tip.cx} x2={tip.cx} y1={PAD.top} y2={H - PAD.bottom} />}
            <polyline className="series-line" points={pts.map((q) => `${q.cx},${q.cy}`).join(' ')} />
            {pts.map((q, i) => (
              <g key={q.p.performedAtUtc}>
                <circle className="series-dot" cx={q.cx} cy={q.cy} r={hover === i ? 6 : 4} />
                {/* Larger invisible hit target than the mark. */}
                <rect className="hit" x={q.cx - 14} y={PAD.top} width={28} height={H - PAD.top - PAD.bottom}
                  onMouseEnter={() => setHover(i)} onFocus={() => setHover(i)} tabIndex={0}
                  aria-label={`${dateLabel(q.p.performedAtUtc)}: ${values[i]}`} />
              </g>
            ))}
          </svg>
          {tip && (
            <div className="tooltip" style={{ left: `${(tip.cx / W) * 100}%`, top: `${(tip.cy / H) * 100}%` }}>
              <strong>{dateLabel(tip.p.performedAtUtc)}</strong>
              <div>Best set: {byReps ? `${tip.p.topReps} reps` : `${toDisplay(tip.p.topWeightKg, units)} ${unitLabel(units)} x ${tip.p.topReps}`}</div>
              <div>{tip.p.sets} sets{!byReps && `, volume ${toDisplay(tip.p.volumeKg, units)} ${unitLabel(units)}`}</div>
            </div>
          )}
        </div>
      )}
    </div>
  );
}

// ---------- Chart 2: sets per muscle in one week, against the plan ----------

const MUSCLE_ORDER: Muscle[] = ['Chest', 'Back', 'Shoulders', 'Biceps', 'Triceps', 'Quads', 'Hamstrings', 'Glutes', 'Calves', 'Abs'];

function WeeklySetsChart({ data }: { data: ProgressView }) {
  const [weekIndex, setWeekIndex] = useState(data.weeks.length - 1);
  const [hover, setHover] = useState<Muscle | null>(null);
  const [asTable, setAsTable] = useState(false);
  const week = data.weeks[Math.min(weekIndex, data.weeks.length - 1)];
  const planned = data.plannedSetsByMuscle;
  const muscles = MUSCLE_ORDER.filter((m) => (week?.setsByMuscle[m] ?? 0) > 0 || (planned[m] ?? 0) > 0);
  if (!week || muscles.length === 0) return null;

  const max = Math.max(...muscles.map((m) => Math.max(week.setsByMuscle[m] ?? 0, planned[m] ?? 0)));
  const xTicks = ticks(0, max * 1.15);
  const xMax = xTicks[xTicks.length - 1];
  const rowH = 28;
  const left = 96;
  const height = PAD.top + muscles.length * rowH + PAD.bottom;
  const x = (v: number) => left + (v / xMax) * (W - left - PAD.right);
  const hasPlan = Object.keys(planned).length > 0;

  return (
    <div className="card">
      <div className="row spread">
        <h2>Sets per muscle in a week</h2>
        <div className="row">
          <select value={weekIndex} onChange={(e) => setWeekIndex(Number(e.target.value))} aria-label="Week">
            {data.weeks.map((w, i) => <option key={w.weekStartUtc} value={i}>Week of {weekLabel(w.weekStartUtc)}</option>)}
          </select>
          <button type="button" onClick={() => setAsTable(!asTable)}>{asTable ? 'Show chart' : 'Show table'}</button>
        </div>
      </div>
      <p className="muted">
        Sets you logged (bars){hasPlan && ', and what your current plan prescribes for a full week (marks)'}.
        Sets count toward each exercise's main muscle only.
      </p>

      {asTable ? (
        <table>
          <thead><tr><th>Muscle</th><th>Sets logged</th>{hasPlan && <th>Planned per week</th>}</tr></thead>
          <tbody>
            {muscles.map((m) => <tr key={m}><td>{m}</td><td>{week.setsByMuscle[m] ?? 0}</td>{hasPlan && <td>{planned[m] ?? 0}</td>}</tr>)}
          </tbody>
        </table>
      ) : (
        <div className="chart">
          <svg viewBox={`0 0 ${W} ${height}`} role="img" aria-label={`Sets per muscle, week of ${weekLabel(week.weekStartUtc)}`} onMouseLeave={() => setHover(null)}>
            {xTicks.map((t) => (
              <g key={t}>
                <line className="grid" x1={x(t)} x2={x(t)} y1={PAD.top} y2={height - PAD.bottom} />
                <text className="axis" x={x(t)} y={height - 10} textAnchor="middle">{t}</text>
              </g>
            ))}
            {muscles.map((m, i) => {
              const done = week.setsByMuscle[m] ?? 0;
              const plan = planned[m];
              const yMid = PAD.top + i * rowH + rowH / 2;
              return (
                <g key={m} onMouseEnter={() => setHover(m)}>
                  <text className="axis label" x={left - 8} y={yMid} textAnchor="end" dominantBaseline="middle">{m}</text>
                  {done > 0 && <rect className="series-bar" x={left} y={yMid - 8} width={Math.max(4, x(done) - left)} height={16} rx={4} />}
                  {plan !== undefined && <line className="target-mark" x1={x(plan)} x2={x(plan)} y1={yMid - 12} y2={yMid + 12} />}
                  <rect className="hit" x={0} y={yMid - rowH / 2} width={W} height={rowH} tabIndex={0}
                    onFocus={() => setHover(m)} aria-label={`${m}: ${done} sets${plan !== undefined ? `, plan ${plan}` : ''}`} />
                </g>
              );
            })}
          </svg>
          {hover && (
            <div className="tooltip" style={{ left: '50%', top: `${((PAD.top + muscles.indexOf(hover) * rowH) / height) * 100}%` }}>
              <strong>{hover}</strong>
              <div>{week.setsByMuscle[hover] ?? 0} sets logged</div>
              {planned[hover] !== undefined && <div>Plan: {planned[hover]} sets per week</div>}
            </div>
          )}
        </div>
      )}
    </div>
  );
}
