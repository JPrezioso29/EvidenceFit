import { describe, expect, it } from 'vitest';
import { barWeightFrom, isSavableBar, PLATES, platesPerSide } from './plates';
import { mergeDraft } from './draft';
import { addTime, formatClock, secondsLeft, startRest } from './restTimer';

describe('platesPerSide', () => {
  it('loads each side heaviest plate first', () => {
    expect(platesPerSide(100, 20, PLATES.Kg)).toEqual({ perSide: [25, 15], shortBy: 0 });
    expect(platesPerSide(62.5, 20, PLATES.Kg)).toEqual({ perSide: [20, 1.25], shortBy: 0 });
    expect(platesPerSide(225, 45, PLATES.Lb)).toEqual({ perSide: [45, 45], shortBy: 0 });
    expect(platesPerSide(135, 45, PLATES.Lb)).toEqual({ perSide: [45], shortBy: 0 });
  });

  it('needs no plates for the empty bar and refuses less than the bar', () => {
    expect(platesPerSide(20, 20, PLATES.Kg)).toEqual({ perSide: [], shortBy: 0 });
    expect(platesPerSide(15, 20, PLATES.Kg)).toBeNull();
    expect(platesPerSide(Number.NaN, 20, PLATES.Kg)).toBeNull();
  });

  it('says how much a weight the plates cannot make is short by', () => {
    expect(platesPerSide(101, 20, PLATES.Kg)).toEqual({ perSide: [25, 15], shortBy: 1 });
    expect(platesPerSide(137, 45, PLATES.Lb)).toEqual({ perSide: [45], shortBy: 2 });
  });
});

describe('rest timer', () => {
  it('counts down from the prescribed rest to an end time', () => {
    const r = startRest('Squat', 120, 1_000);
    expect(secondsLeft(r, 1_000)).toBe(120);
    expect(secondsLeft(r, 31_500)).toBe(90);
    expect(secondsLeft(r, 500_000)).toBe(0);
  });

  it('adds and removes time without ending in the past', () => {
    const r = startRest('Squat', 60, 0);
    expect(secondsLeft(addTime(r, 30, 0), 0)).toBe(90);
    expect(secondsLeft(addTime(r, -120, 10_000), 10_000)).toBe(0);
  });

  it('formats minutes and seconds', () => {
    expect(formatClock(95)).toBe('1:35');
    expect(formatClock(5)).toBe('0:05');
    expect(formatClock(0)).toBe('0:00');
  });
});

describe('mergeDraft', () => {
  const fresh = { squat: [{ weight: '60', reps: '', rir: '' }], row: [{ weight: '40', reps: '', rir: '' }] };

  it('puts back the typed sets for the same day and keeps fresh rows for the rest', () => {
    const draft = { dayIndex: 1, sets: { squat: [{ weight: '62.5', reps: '8', rir: '2' }, { weight: '62.5', reps: '', rir: '' }], gone: [{ weight: '1', reps: '1', rir: '' }] } };
    const { rows, restored } = mergeDraft(fresh, 1, draft);
    expect(restored).toBe(true);
    expect(rows.squat).toHaveLength(2);
    expect(rows.squat[0].reps).toBe('8');
    expect(rows.row).toEqual(fresh.row);
    expect(rows).not.toHaveProperty('gone');
  });

  it('ignores a draft for another day, or none', () => {
    const draft = { dayIndex: 0, sets: { squat: [{ weight: '62.5', reps: '8', rir: '' }] } };
    expect(mergeDraft(fresh, 1, draft)).toEqual({ rows: fresh, restored: false });
    expect(mergeDraft(fresh, 1, null)).toEqual({ rows: fresh, restored: false });
  });
});

describe('bar weight setting', () => {
  it('uses the saved bar, else the usual one, and saves only sensible weights', () => {
    expect(barWeightFrom({ Kg: 15 }, 'Kg')).toBe(15);
    expect(barWeightFrom({}, 'Lb')).toBe(45);
    expect(isSavableBar(15, 'Kg')).toBe(true);
    expect(isSavableBar(0, 'Kg')).toBe(false);
    expect(isSavableBar(150, 'Kg')).toBe(false);
    expect(isSavableBar(150, 'Lb')).toBe(true);
  });
});
