import { useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api/client';
import { ErrorBox, RecommendationView } from '../components/Evidence';
import { useLoad, useProfile } from '../profile';
import { formatRange, toDisplay, toKg, unitLabel } from '../units';

/** Nutrition, recovery and supplement targets, plus the bodyweight log and trend check. */
export default function GuidancePage() {
  const { profile } = useProfile();
  const userId = profile!.id;
  const units = profile!.units;
  const guidance = useLoad(() => api.guidance.get(userId), [userId]);
  const [date, setDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [weight, setWeight] = useState('');
  const [error, setError] = useState<unknown>(null);

  async function logWeight(ev: FormEvent) {
    ev.preventDefault();
    setError(null);
    try {
      guidance.setData(await api.guidance.logWeight(userId, `${date}T00:00:00Z`, toKg(Number(weight), units)));
      setWeight('');
    } catch (e) {
      setError(e);
    }
  }

  if (guidance.loading) return <p>Loading…</p>;
  if (guidance.error) return <ErrorBox error={guidance.error} />;
  const g = guidance.data!;

  return (
    <section>
      <h1>Nutrition &amp; recovery</h1>
      <p className="muted">
        Targets are calculated from your profile ({toDisplay(profile!.bodyweightKg, units)} {unitLabel(units)}, goal: {profile!.goal === 'BuildMuscle' ? 'build muscle' : 'lose fat'}).
        Keep your bodyweight current on the <Link to="/profile">profile page</Link>.
      </p>

      {g.sections.map((s) => (
        <div className="card" key={s.title}>
          <h2>{s.title}</h2>
          {s.items.map((item, i) => (
            <RecommendationView key={i} rec={item} render={(t) => (t.min === null && t.max === null
              // Advice without numbers (for example the warm-up): the label alone; the cited summary follows.
              ? <strong>{t.label}</strong>
              : <><strong>{t.label}:</strong> {formatRange(t.min, t.max, t.unit, units)}</>)} />
          ))}
        </div>
      ))}

      <div className="card">
        <h2>Bodyweight trend</h2>
        <RecommendationView rec={g.trend} render={(t) => (
          <strong>{t.ratePctPerWeek > 0 ? '+' : ''}{t.ratePctPerWeek}% per week ({t.status === 'WithinTarget' ? 'within target' : t.status === 'AboveTarget' ? 'above target' : 'below target'})</strong>
        )} />
        <form className="row" onSubmit={logWeight}>
          <label>Date<input type="date" value={date} onChange={(e) => setDate(e.target.value)} required /></label>
          <label>Weight ({unitLabel(units)})<input type="number" step="0.1" value={weight} onChange={(e) => setWeight(e.target.value)} required /></label>
          <button className="primary" type="submit">Log weight</button>
        </form>
        <ErrorBox error={error} />
        {g.recentWeights.length > 0 && (
          <p className="muted">Last 4 weeks: {g.recentWeights.map((w) => `${w.dateUtc.slice(5, 10)}: ${toDisplay(w.weightKg, units)}`).join(', ')}</p>
        )}
      </div>
    </section>
  );
}
