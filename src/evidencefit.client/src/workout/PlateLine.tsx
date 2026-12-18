import type { UnitSystem } from '../api/types';
import { unitLabel } from '../units';
import { PLATES, platesPerSide } from './plates';

/** Under a barbell exercise: the plates per side for each weight entered, and the bar weight used. */
export function PlateLine({ weights, units, bar, onBarChange }: {
  weights: number[]; units: UnitSystem; bar: number; onBarChange: (w: number) => void;
}) {
  const u = unitLabel(units);
  const distinct = [...new Set(weights.filter((w) => w > 0))].sort((a, b) => a - b);
  return (
    <div className="plates">
      {bar <= 0 && <div className="muted">Enter your bar's weight to see the plates.</div>}
      {bar > 0 && distinct.map((w) => {
        const load = platesPerSide(w, bar, PLATES[units]);
        let text: string;
        if (!load) text = `less than the bar (${bar} ${u})`;
        else if (load.perSide.length === 0) text = 'empty bar';
        else text = `${load.perSide.join(' + ')} ${u} per side`;
        if (load && load.shortBy > 0) text += ` (${load.shortBy} ${u} short: the closest these plates make)`;
        return <div key={w}><strong>{w} {u}:</strong> {text}</div>;
      })}
      <label className="inline">
        Bar
        <input type="number" min={1} step="0.5" value={bar > 0 ? bar : ''} aria-label={`Bar weight (${u})`}
          onChange={(e) => onBarChange(Number(e.target.value))} />
        {u}
      </label>
    </div>
  );
}
