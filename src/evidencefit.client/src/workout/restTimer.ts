/**
 * Rest timer arithmetic. The timer counts to a fixed end time rather than ticking a counter down, so it stays
 * right when a phone slows down or pauses the page in the background.
 */
export interface RestState {
  exerciseName: string;
  /** The rest the plan prescribes for this exercise (cited on the exercise card), in seconds. */
  seconds: number;
  /** Date.now() value when the rest is over. */
  endsAt: number;
}

export function startRest(exerciseName: string, seconds: number, now: number): RestState {
  return { exerciseName, seconds, endsAt: now + seconds * 1000 };
}

/** Whole seconds left, never below 0. */
export function secondsLeft(rest: RestState, now: number): number {
  return Math.max(0, Math.ceil((rest.endsAt - now) / 1000));
}

/** Adds (or with a negative number, removes) time, never ending before now. */
export function addTime(rest: RestState, seconds: number, now: number): RestState {
  return { ...rest, endsAt: Math.max(now, rest.endsAt + seconds * 1000) };
}

/** 95 -> "1:35". */
export function formatClock(totalSeconds: number): string {
  const m = Math.floor(totalSeconds / 60);
  const s = totalSeconds % 60;
  return `${m}:${String(s).padStart(2, '0')}`;
}
