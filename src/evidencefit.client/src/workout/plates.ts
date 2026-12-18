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

/** The bar weight from the settings (settings.ts), or the usual bar. */
export function barWeightFrom(saved: Partial<Record<UnitSystem, number>>, units: UnitSystem): number {
  const w = saved[units];
  return w && w > 0 ? w : DEFAULT_BAR[units];
}

/** The server accepts 1-100 kg or 1-225 lb; anything else is being typed and is not saved. */
export function isSavableBar(weight: number, units: UnitSystem): boolean {
  return weight >= 1 && weight <= (units === 'Kg' ? 100 : 225);
}
