import type { UnitSystem } from '../api/types';

/**
 * Plate calculator for barbell exercises: which plates to put on each side of the bar for a total weight.
 * This is arithmetic, not advice, so it needs no citation. Plates are the common gym set for each unit system;
 * the bar weight can be changed on the workout screen (gyms differ) and is remembered on this device.
 */
export const DEFAULT_BAR: Record<UnitSystem, number> = { Kg: 20, Lb: 45 };
export const PLATES: Record<UnitSystem, number[]> = {
  Kg: [25, 20, 15, 10, 5, 2.5, 1.25],
  Lb: [45, 35, 25, 10, 5, 2.5],
};

export interface PlateLoad {
  /** Plates for one side, heaviest first. */
  perSide: number[];
  /** Total that can't be made with these plates (0 when exact); the plates shown add up to the total minus this. */
  shortBy: number;
}

/**
 * Greedy, heaviest plate first, which is exact for these plate sets. Works in hundredths to avoid
 * floating-point drift (2.5 + 1.25 ...). Returns null when the total is less than the bar.
 */
export function platesPerSide(total: number, bar: number, plates: number[]): PlateLoad | null {
  if (!(total >= bar)) return null;
  let side = Math.round(((total - bar) / 2) * 100);
  const perSide: number[] = [];
  for (const p of [...plates].sort((a, b) => b - a)) {
    const c = Math.round(p * 100);
    while (c > 0 && side >= c) {
      perSide.push(p);
      side -= c;
    }
  }
  return { perSide, shortBy: (side * 2) / 100 };
}

const BAR_KEY = (units: UnitSystem) => `evidencefit.barWeight.${units}`;

export function readBarWeight(units: UnitSystem): number {
  const saved = Number(localStorage.getItem(BAR_KEY(units)));
  return saved > 0 ? saved : DEFAULT_BAR[units];
}

export function saveBarWeight(units: UnitSystem, weight: number) {
  if (weight > 0 && weight !== DEFAULT_BAR[units]) localStorage.setItem(BAR_KEY(units), String(weight));
  else localStorage.removeItem(BAR_KEY(units));
}
