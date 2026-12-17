import type { UnitSystem } from './api/types';

// The API stores and computes every weight in kilograms. Conversion to pounds happens only here, at display
// and input time, so there is exactly one place where units can go wrong.

export const KG_PER_LB = 0.45359237;

export function toDisplay(kg: number, units: UnitSystem): number {
  const v = units === 'Kg' ? kg : kg / KG_PER_LB;
  return Math.round(v * 10) / 10;
}

export function toKg(value: number, units: UnitSystem): number {
  return units === 'Kg' ? value : value * KG_PER_LB;
}

export const unitLabel = (units: UnitSystem) => (units === 'Kg' ? 'kg' : 'lb');

// Height works the same way: the API stores centimeters, and feet/inches exist only in the form.

export const CM_PER_INCH = 2.54;

/** Feet and inches to centimeters, rounded to 0.1 cm (what the API stores). */
export function feetInchesToCm(feet: number, inches: number): number {
  return Math.round((feet * 12 + inches) * CM_PER_INCH * 10) / 10;
}

/** Centimeters to feet and inches, inches rounded to the nearest half inch (5 ft 11.5 in, never 5 ft 12 in). */
export function cmToFeetInches(cm: number): { feet: number; inches: number } {
  const totalHalfInches = Math.round((cm / CM_PER_INCH) * 2);
  return { feet: Math.floor(totalHalfInches / 24), inches: (totalHalfInches % 24) / 2 };
}

/** Formats a target range from the API, converting "kg/week" for pound users. */
export function formatRange(min: number | null, max: number | null, unit: string, units: UnitSystem): string {
  let u = unit;
  let lo = min;
  let hi = max;
  if (unit === 'kg/week' && units === 'Lb') {
    u = 'lb/week';
    lo = min === null ? null : Math.round((min / KG_PER_LB) * 100) / 100;
    hi = max === null ? null : Math.round((max / KG_PER_LB) * 100) / 100;
  }
  const fmt = (n: number) => (Math.abs(n) >= 100 ? Math.round(n).toLocaleString() : String(n));
  if (lo !== null && hi !== null) return lo === hi ? `${fmt(lo)} ${u}` : `${fmt(lo)} to ${fmt(hi)} ${u}`;
  if (lo !== null) return `at least ${fmt(lo)} ${u}`;
  if (hi !== null) return `at most ${fmt(hi)} ${u}`;
  return u;
}
