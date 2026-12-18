import type { WorkoutDraftSet } from '../api/types';

/**
 * Puts back the sets entered earlier and not saved yet (ADR-025). Only for the same day of the plan; exercises
 * that are no longer in it are dropped and new ones keep their fresh rows.
 */
export function mergeDraft(
  fresh: Record<string, WorkoutDraftSet[]>,
  dayIndex: number,
  draft: { dayIndex: number; sets: Record<string, WorkoutDraftSet[]> } | null,
): { rows: Record<string, WorkoutDraftSet[]>; restored: boolean } {
  if (!draft || draft.dayIndex !== dayIndex) return { rows: fresh, restored: false };
  const rows = { ...fresh };
  let restored = false;
  for (const id of Object.keys(fresh)) {
    const saved = draft.sets[id];
    if (saved && saved.length > 0) {
      rows[id] = saved.map((s) => ({ weight: s.weight ?? '', reps: s.reps ?? '', rir: s.rir ?? '' }));
      restored ||= saved.some((s) => (s.reps ?? '') !== '');
    }
  }
  return { rows, restored };
}
