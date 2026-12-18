import { useEffect, useRef, useState } from 'react';
import { addTime, formatClock, secondsLeft, type RestState } from './restTimer';

/**
 * The rest timer, pinned to the bottom of the workout screen while it runs. When the rest is over it says so,
 * vibrates (phones that support it) and plays a short tone, then stays until dismissed.
 */
export function RestTimerBar({ rest, onChange, onClose }: { rest: RestState; onChange: (r: RestState) => void; onClose: () => void }) {
  const [now, setNow] = useState(() => Date.now());
  const signalled = useRef<number | null>(null);

  useEffect(() => {
    const id = window.setInterval(() => setNow(Date.now()), 250);
    return () => window.clearInterval(id);
  }, []);

  const left = secondsLeft(rest, now);
  useEffect(() => {
    if (left > 0) { signalled.current = null; return; }
    if (signalled.current === rest.endsAt) return;
    signalled.current = rest.endsAt;
    navigator.vibrate?.([200, 100, 200]);
    playTone();
  }, [left, rest.endsAt]);

  return (
    <div className={`rest-timer${left === 0 ? ' done' : ''}`} role="timer" aria-live={left === 0 ? 'assertive' : 'off'}>
      <div className="rest-text">
        {left === 0
          ? <strong>Rest over: start your next set</strong>
          : <><strong className="rest-clock">{formatClock(left)}</strong> <span className="muted">rest, {rest.exerciseName}</span></>}
      </div>
      <div className="rest-actions">
        {left > 0 && <button type="button" onClick={() => onChange(addTime(rest, -15, Date.now()))}>-15 s</button>}
        <button type="button" onClick={() => onChange(addTime(rest, 15, Date.now()))}>+15 s</button>
        <button type="button" onClick={onClose}>{left === 0 ? 'Done' : 'Stop'}</button>
      </div>
    </div>
  );
}

/** A short, quiet beep. Silently does nothing where audio is not available. */
function playTone() {
  try {
    const Ctx = window.AudioContext ?? (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
    if (!Ctx) return;
    const ctx = new Ctx();
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.frequency.value = 880;
    gain.gain.setValueAtTime(0.15, ctx.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.4);
    osc.connect(gain).connect(ctx.destination);
    osc.start();
    osc.stop(ctx.currentTime + 0.4);
    osc.onended = () => void ctx.close();
  } catch {
    /* no audio: the on-screen message and vibration still show */
  }
}
