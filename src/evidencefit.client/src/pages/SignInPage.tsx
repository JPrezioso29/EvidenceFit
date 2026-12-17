import { useState, type FormEvent } from 'react';
import { useAuth } from '../auth';
import { ErrorBox } from '../components/Evidence';

/**
 * Shown instead of the app whenever nobody is signed in. One form, two modes: sign in, or create an account.
 * Password rules (at least 10 characters, no forced symbols) are enforced by the server; the hint here only
 * saves a round trip.
 */
export default function SignInPage() {
  const { signIn, register } = useAuth();
  const [mode, setMode] = useState<'signIn' | 'register'>('signIn');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [rememberMe, setRememberMe] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const creating = mode === 'register';

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    if (creating && password.length < 10) {
      setError(new Error('Use a password of at least 10 characters. A few unrelated words work well.'));
      return;
    }
    setBusy(true);
    try {
      await (creating ? register : signIn)(email, password, rememberMe);
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  function switchMode() {
    setMode(creating ? 'signIn' : 'register');
    setError(null);
  }

  return (
    <section className="sign-in">
      <h1>{creating ? 'Create your account' : 'Sign in'}</h1>
      <form className="card" onSubmit={(e) => void submit(e)}>
        <label>Email
          <input type="email" required autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} />
        </label>
        <label>Password
          <input type="password" required autoComplete={creating ? 'new-password' : 'current-password'} minLength={creating ? 10 : undefined}
            value={password} onChange={(e) => setPassword(e.target.value)} aria-describedby={creating ? 'password-hint' : undefined} />
        </label>
        {creating && <p id="password-hint" className="muted">At least 10 characters. A few unrelated words work well.</p>}
        <label className="check">
          <input type="checkbox" checked={rememberMe} onChange={(e) => setRememberMe(e.target.checked)} /> Keep me signed in on this device
        </label>
        <ErrorBox error={error} />
        <div className="row">
          <button type="submit" className="primary" disabled={busy}>{creating ? 'Create account' : 'Sign in'}</button>
          <button type="button" onClick={switchMode} disabled={busy}>{creating ? 'I already have an account' : 'Create an account'}</button>
        </div>
      </form>
      <p className="muted">
        There is no password reset yet, so keep your password somewhere safe, such as a password manager.
      </p>
      <p className="muted">
        The evidence summaries were written by an AI (Claude) from the cited PubMed abstracts and are not reviewed by a human expert. Sources are checked against PubMed daily, and advice based on retracted research is withdrawn automatically. This app is general information, not medical advice.
      </p>
      {/* A full page load, not a router link: the sign-in gate (main.tsx) checks the address when it renders. */}
      <p className="muted"><a href="/licenses">Open-source licences</a></p>
    </section>
  );
}
