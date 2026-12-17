import { api } from '../api/client';
import { ErrorBox } from '../components/Evidence';
import { useLoad, useProfile } from '../profile';
import { toDisplay, unitLabel } from '../units';

/** Past sessions, newest first. */
export default function HistoryPage() {
  const { profile } = useProfile();
  const units = profile!.units;
  const history = useLoad(() => api.workouts.history(profile!.id), [profile!.id]);
  const exercises = useLoad(() => api.exercises(), []);
  const name = (id: string) => exercises.data?.find((e) => e.id === id)?.name ?? id;

  return (
    <section>
      <h1>Workout history</h1>
      <ErrorBox error={history.error} />
      {history.data?.length === 0 && <p>No workouts logged yet.</p>}
      {history.data?.map((w) => (
        <div className="card" key={w.id}>
          <h2>{new Date(w.performedAtUtc).toLocaleString()}: day {w.dayIndex + 1} (plan v{w.planVersion})</h2>
          <ul>
            {w.exercises.map((e) => (
              <li key={e.exerciseId}>
                <strong>{name(e.exerciseId)}</strong>:{' '}
                {e.sets.map((s) => `${toDisplay(s.weightKg, units)}${unitLabel(units)} x ${s.reps}${s.rir !== null ? ` @${s.rir} RIR` : ''}`).join(', ')}
              </li>
            ))}
          </ul>
        </div>
      ))}
    </section>
  );
}
