import { describe, expect, it } from 'vitest';
import { cmToFeetInches, feetInchesToCm, formatRange, toDisplay, toKg } from './units';

describe('units', () => {
  it('round-trips pounds through kilograms', () => {
    expect(toDisplay(toKg(225, 'Lb'), 'Lb')).toBe(225);
  });

  it('leaves kilograms alone', () => {
    expect(toDisplay(102.5, 'Kg')).toBe(102.5);
  });

  it('converts weekly bodyweight targets for pound users only', () => {
    expect(formatRange(0.2, 0.4, 'kg/week', 'Lb')).toBe('0.44 to 0.88 lb/week');
    expect(formatRange(120, 165, 'g/day', 'Lb')).toBe('120 to 165 g/day');
  });

  it('converts feet and inches to centimeters', () => {
    expect(feetInchesToCm(5, 10)).toBe(177.8);
    expect(feetInchesToCm(6, 0)).toBe(182.9);
    expect(feetInchesToCm(5, 7.5)).toBe(171.5);
  });

  it('converts centimeters to feet and inches without ever showing 12 inches', () => {
    expect(cmToFeetInches(177.8)).toEqual({ feet: 5, inches: 10 });
    expect(cmToFeetInches(182.8)).toEqual({ feet: 6, inches: 0 }); // 71.97 in rounds up to 72 in: 6 ft 0, not 5 ft 12
    expect(cmToFeetInches(182)).toEqual({ feet: 5, inches: 11.5 }); // 71.65 in, to the nearest half inch
    expect(cmToFeetInches(171.5)).toEqual({ feet: 5, inches: 7.5 });
  });

  it('round-trips heights entered in feet and inches', () => {
    for (const [ft, inch] of [[4, 11], [5, 4.5], [6, 2], [7, 0]]) {
      expect(cmToFeetInches(feetInchesToCm(ft, inch))).toEqual({ feet: ft, inches: inch });
    }
  });

  it('describes open-ended targets', () => {
    expect(formatRange(7, null, 'h/night', 'Kg')).toBe('at least 7 h/night');
  });
});
