import { useEffect, useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { api } from '../api/client';
import { ALL_EQUIPMENT, type Equipment, type ProfileInput } from '../api/types';
import { ErrorBox } from '../components/Evidence';
import { useLoad, useProfile } from '../profile';
import { cmToFeetInches, feetInchesToCm, toDisplay, toKg, unitLabel } from '../units';

/** How height is typed. Form-only: the API always receives centimeters. Defaults to match the weight units. */
type HeightUnit = 'Cm' | 'FtIn';
const defaultHeightUnit = (units: ProfileInput['units']): HeightUnit => (units === 'Lb' ? 'FtIn' : 'Cm');

const blank: ProfileInput = {
  displayName: '',
  sex: 'Male',
  birthYear: 1995,
  heightCm: 178,
  bodyweightKg: 80,
  experience: 'Novice',
  goal: 'BuildMuscle',
  daysPerWeek: 3,
  units: 'Kg',
  availableEquipment: [...ALL_EQUIPMENT],
  maintenanceCaloriesKcal: null,
};

/**
 * Create, edit and switch local profiles. Weights are typed in the user's units and stored in kg; height is
 * typed in cm or in feet and inches and stored in cm. `form.heightCm` is always the value that gets saved;
 * the feet/inches boxes only feed it.
 */
export default function ProfilePage() {
  const { profile, select, setProfile } = useProfile();
  const navigate = useNavigate();
  const profiles = useLoad(() => api.profiles.list(), [profile?.id]);
  const [form, setForm] = useState<ProfileInput>(blank);
  const [weightText, setWeightText] = useState('80');
  const [heightUnit, setHeightUnit] = useState<HeightUnit>('Cm');
  const [feetText, setFeetText] = useState('');
  const [inchesText, setInchesText] = useState('');
  const [creatingNew, setCreatingNew] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [saved, setSaved] = useState(false);

  const editing = profile && !creatingNew ? profile : null;

  useEffect(() => {
    const source = editing ?? blank;
    setForm({ ...source, maintenanceCaloriesKcal: source.maintenanceCaloriesKcal ?? null });
    setWeightText(String(toDisplay(source.bodyweightKg, source.units)));
    setHeightUnit(defaultHeightUnit(source.units));
    showFeetInches(source.heightCm);
  }, [editing]);

  const set = <K extends keyof ProfileInput>(key: K, value: ProfileInput[K]) => setForm((f) => ({ ...f, [key]: value }));

  function showFeetInches(cm: number) {
    const { feet, inches } = cmToFeetInches(cm);
    setFeetText(String(feet));
    setInchesText(String(inches));
  }

  function changeHeightUnit(unit: HeightUnit) {
    if (unit === 'FtIn') showFeetInches(form.heightCm);
    setHeightUnit(unit);
  }

  /** Updates the stored height from the feet/inches boxes. Empty inches count as 0 so "6 ft" alone works. */
  function changeFeetInches(feet: string, inches: string) {
    setFeetText(feet);
    setInchesText(inches);
    const ft = Number(feet);
    const inch = inches.trim() === '' ? 0 : Number(inches);
    if (feet.trim() !== '' && Number.isFinite(ft) && Number.isFinite(inch)) set('heightCm', feetInchesToCm(ft, inch));
  }

  const toggleEquipment = (e: Equipment) =>
    set('availableEquipment', form.availableEquipment.includes(e) ? form.availableEquipment.filter((x) => x !== e) : [...form.availableEquipment, e]);

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    setError(null);
    setSaved(false);
    // Same range the API enforces (ProfileInput.HeightCm), checked here so feet/inches users get a message in their units.
    if (form.heightCm < 100 || form.heightCm > 250) {
      setError(new Error(heightUnit === 'FtIn'
        ? 'Height must be between 3 ft 3.5 in and 8 ft 2 in.'
        : 'Height must be between 100 and 250 cm.'));
      return;
    }
    try {
      const body = { ...form, bodyweightKg: toKg(Number(weightText), form.units) };
      const result = editing ? await api.profiles.update(editing.id, body) : await api.profiles.create(body);
      setProfile(result);
      setCreatingNew(false);
      setSaved(true);
      if (!editing) navigate('/plan');
    } catch (e) {
      setError(e);
    }
  }

  return (
    <section>
      <h1>{editing ? 'Your profile' : 'Create a profile'}</h1>

      {profiles.data && profiles.data.length > 0 && (
        <div className="card row">
          <label>
            Active profile{' '}
            <select value={creatingNew ? '' : profile?.id ?? ''} onChange={(e) => { setCreatingNew(false); select(e.target.value || null); }}>
              <option value="">(none)</option>
              {profiles.data.map((p) => <option key={p.id} value={p.id}>{p.displayName}</option>)}
            </select>
          </label>
          <button type="button" onClick={() => setCreatingNew(true)}>New profile</button>
        </div>
      )}

      <form className="card form-grid" onSubmit={submit}>
        <label>Name<input required value={form.displayName} onChange={(e) => set('displayName', e.target.value)} /></label>
        <label>Sex
          <select value={form.sex} onChange={(e) => set('sex', e.target.value as ProfileInput['sex'])}>
            <option value="Male">Male</option><option value="Female">Female</option>
          </select>
        </label>
        <label>Birth year<input type="number" min={1900} max={2015} value={form.birthYear} onChange={(e) => set('birthYear', Number(e.target.value))} /></label>
        <div className="height-field">
          <div className="row spread">
            <span className="field-label" id="height-label">Height</span>
            <select aria-label="Height units" value={heightUnit} onChange={(e) => changeHeightUnit(e.target.value as HeightUnit)}>
              <option value="Cm">cm</option><option value="FtIn">ft + in</option>
            </select>
          </div>
          {heightUnit === 'Cm' ? (
            <input aria-labelledby="height-label" type="number" step="0.1" min={100} max={250} required
              value={form.heightCm} onChange={(e) => set('heightCm', Number(e.target.value))} />
          ) : (
            <>
              <div className="row">
                <label className="inline">
                  <input aria-label="Height, feet" type="number" min={3} max={8} step={1} required
                    value={feetText} onChange={(e) => changeFeetInches(e.target.value, inchesText)} /> ft
                </label>
                <label className="inline">
                  <input aria-label="Height, inches" type="number" min={0} max={11.5} step={0.5}
                    value={inchesText} onChange={(e) => changeFeetInches(feetText, e.target.value)} /> in
                </label>
              </div>
              <small className="muted">Equals {form.heightCm} cm.</small>
            </>
          )}
        </div>
        <label>Units
          <select value={form.units} onChange={(e) => {
            const units = e.target.value as ProfileInput['units'];
            setWeightText(String(toDisplay(toKg(Number(weightText), form.units), units)));
            changeHeightUnit(defaultHeightUnit(units));
            set('units', units);
          }}>
            <option value="Kg">Kilograms</option><option value="Lb">Pounds</option>
          </select>
        </label>
        <label>Bodyweight ({unitLabel(form.units)})<input type="number" step="0.1" required value={weightText} onChange={(e) => setWeightText(e.target.value)} /></label>
        <label>Training experience
          <select value={form.experience} onChange={(e) => set('experience', e.target.value as ProfileInput['experience'])}>
            <option value="Novice">Novice (new, or not trained for years)</option>
            <option value="Intermediate">Intermediate (about 6+ months consistent)</option>
            <option value="Advanced">Advanced (years of consistent training)</option>
          </select>
        </label>
        <label>Goal
          <select value={form.goal} onChange={(e) => set('goal', e.target.value as ProfileInput['goal'])}>
            <option value="BuildMuscle">Build muscle (lean gain)</option>
            <option value="LoseFat">Lose fat while keeping muscle</option>
          </select>
        </label>
        <label>Training days per week
          <select value={form.daysPerWeek} onChange={(e) => set('daysPerWeek', Number(e.target.value))}>
            {[2, 3, 4, 5, 6].map((d) => <option key={d} value={d}>{d}</option>)}
          </select>
        </label>
        <label>Maintenance calories (optional)
          <input type="number" min={800} max={10000} placeholder="kcal/day at stable weight"
            value={form.maintenanceCaloriesKcal ?? ''}
            onChange={(e) => set('maintenanceCaloriesKcal', e.target.value === '' ? null : Number(e.target.value))} />
          <small className="muted">The intake at which your weight has stayed stable. Needed for calorie targets.</small>
        </label>
        <fieldset className="span-2">
          <legend>Equipment you can use</legend>
          {ALL_EQUIPMENT.filter((e) => e !== 'Bodyweight').map((e) => (
            <label key={e} className="check">
              <input type="checkbox" checked={form.availableEquipment.includes(e)} onChange={() => toggleEquipment(e)} /> {e === 'PullUpBar' ? 'Pull-up bar' : e}
            </label>
          ))}
        </fieldset>
        <div className="span-2 row">
          <button type="submit" className="primary">{editing ? 'Save profile' : 'Create profile'}</button>
          {creatingNew && <button type="button" onClick={() => setCreatingNew(false)}>Cancel</button>}
          {saved && <span className="ok">Saved. If you changed days or equipment, regenerate your plan on the Plan page.</span>}
        </div>
        <ErrorBox error={error} />
      </form>
    </section>
  );
}
