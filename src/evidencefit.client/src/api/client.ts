import type { AccountView, AdjustmentInput, ProgressView, AdjustmentOutcome, AdjustmentRequest, ClaimWithStatus, Exercise, GuidanceView, ImportResult, LoggedWorkoutView, NextWorkoutView, PlanView, ProfileInput, RuleInput, Source, SourceRule, SourceWithTrust, UserProfile, VerificationReport, WorkoutInput, WorkoutLog, Claim, ClaimInput, ClaimRevision, EvidenceType, LocalDataInfo, LicenseIndex, AppSettings, SettingsPatch, WorkoutDraft } from './types';

/** Error with the API's problem details already turned into one readable message. */
export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

/**
 * Fired when the server answers 401: this page may not use the data. In the installed app that means the window
 * lost its launch secret; auth.tsx listens and asks the person to reopen the app.
 */
export const NO_ACCESS_EVENT = 'evidencefit:no-access';

/** What one call to the app's logic returns, whichever way it travelled. */
interface RawResponse {
  status: number;
  statusText: string;
  /** The response body as text; empty for 204. */
  body: string;
}

/** The Android app's bridge (MAUI HybridWebView), present only inside that app. */
interface HybridBridge {
  InvokeDotNet(method: string, args: unknown[]): Promise<unknown>;
}
const bridge = (): HybridBridge | undefined => (window as unknown as { HybridWebView?: HybridBridge }).HybridWebView;

/** True inside the Android app, where there are no downloads, file inputs or new tabs (JsBridge.cs offers others). */
export const isPhoneApp = (): boolean => bridge() !== undefined;

/** Calls one of JsBridge.cs's public C# methods; each answers with a RawResponse. */
async function invokeNative(method: string, args: unknown[]): Promise<RawResponse> {
  const reply = await bridge()!.InvokeDotNet(method, args);
  return (typeof reply === 'string' ? JSON.parse(reply) : reply) as RawResponse;
}

/**
 * Sends one request. In a browser, the workbench and the desktop app it is an ordinary same-origin fetch (the
 * installed app's launch cookie is HttpOnly: this code never sees it). On Android there is no web server, so it
 * goes to C# through the HybridWebView bridge instead: the C# method "Request" takes the same method, path and
 * JSON body and answers with the same status and body (docs/ROADMAP.md, Android plan).
 */
async function send(method: string, path: string, body: string | undefined): Promise<RawResponse> {
  if (bridge()) return invokeNative('Request', [method, path, body ?? null]);
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  const res = await fetch(`/api${path}`, { method, headers, body });
  return { status: res.status, statusText: res.statusText, body: res.status === 204 ? '' : await res.text() };
}

/**
 * The only function that talks to the app's logic. 204 becomes null; any non-2xx becomes an ApiError whose message
 * combines the problem title, detail and validation errors, so pages can just show `error.message`.
 */
export async function request<T>(method: string, path: string, body?: unknown): Promise<T | null> {
  return parse<T>(await send(method, path, body === undefined ? undefined : JSON.stringify(body)));
}

/** A response's JSON, null for 204, or an ApiError. */
function parse<T>(res: RawResponse): T | null {
  const text = checked(res);
  return text === null ? null : (JSON.parse(text) as T);
}

/** A response's body as text (null for 204), or an ApiError with a readable message. */
function checked(res: RawResponse): string | null {
  if (res.status === 204) return null;
  if (res.status === 401) window.dispatchEvent(new Event(NO_ACCESS_EVENT));
  if (res.status < 200 || res.status > 299) {
    let message = `${res.status} ${res.statusText}`.trim();
    try {
      const p = JSON.parse(res.body);
      const errors = p.errors ? Object.values(p.errors as Record<string, string[]>).flat().join(' ') : '';
      message = [p.title, p.detail, errors].filter(Boolean).join(': ');
    } catch {
      /* body was not JSON; keep the status text */
    }
    throw new ApiError(res.status, message);
  }
  return res.body;
}

const get = <T>(p: string) => request<T>('GET', p);
const post = <T>(p: string, b?: unknown) => request<T>('POST', p, b ?? {});
const put = <T>(p: string, b: unknown) => request<T>('PUT', p, b);
const patch = <T>(p: string, b: unknown) => request<T>('PATCH', p, b);
const del = (p: string) => request<void>('DELETE', p);
const must = <T>(v: T | null): T => {
  if (v === null) throw new ApiError(500, 'The server returned no data.');
  return v;
};

export const api = {
  account: {
    /** The caller, or null when the request did not get in (the installed app opened without its launch secret). */
    me: () => get<AccountView>('/account/me'),
    // ----- Your data (Controllers/AccountController.cs) -----
    dataInfo: async () => must(await get<LocalDataInfo>('/account/data')),
    /** Settings kept in the data file (settings.ts). */
    settings: async () => must(await get<AppSettings>('/account/settings')),
    updateSettings: async (s: SettingsPatch) => must(await patch<AppSettings>('/account/settings', s)),
    /** Same-origin link to a complete backup file (browser and desktop app). */
    backupUrl: '/api/account/backup',
    /** Android app: writes a backup and opens the share sheet, so the person chooses where it goes. */
    shareBackup: async () => {
      await parse<void>(await invokeNative('SaveBackup', []));
    },
    /** Android app: lets the person pick a backup file and restores it. Null when they cancel the picker. */
    pickAndRestore: async () => parse<{ profiles: number; workouts: number }>(await invokeNative('RestoreBackup', [])),
    /** Replaces all data on this device with a backup or a former website export. Not JSON, so it skips request(). */
    restore: async (file: File) => {
      const form = new FormData();
      form.append('file', file);
      const res = await fetch('/api/account/restore', { method: 'POST', body: form });
      if (!res.ok) {
        let message = `${res.status} ${res.statusText}`;
        try {
          const p = await res.json();
          message = [p.title, p.detail].filter(Boolean).join(': ');
        } catch {
          /* keep the status text */
        }
        throw new ApiError(res.status, message);
      }
      return (await res.json()) as { profiles: number; workouts: number };
    },
  },
  shell: {
    /** Installed app only: opens a web address in the person's own browser (Controllers/ShellController.cs). */
    open: (url: string) => post<void>('/shell/open', { url }),
  },
  licenses: {
    index: async () => must(await get<LicenseIndex>('/licenses')),
    /** Same-origin link to one licence text. */
    textUrl: (file: string) => `/api/licenses/${encodeURIComponent(file)}`,
    /** One licence text, for showing inside the page (the Android app has no tabs to open it in). */
    text: async (file: string) =>
      checked(await send('GET', `/licenses/${encodeURIComponent(file)}`, undefined)) ?? '',
  },
  profiles: {
    list: async () => must(await get<{ id: string; displayName: string }[]>('/profiles')),
    get: async (id: string) => must(await get<UserProfile>(`/profiles/${id}`)),
    create: async (p: ProfileInput) => must(await post<UserProfile>('/profiles', p)),
    update: async (id: string, p: ProfileInput) => must(await put<UserProfile>(`/profiles/${id}`, p)),
    remove: (id: string) => del(`/profiles/${id}`),
  },
  exercises: async () => must(await get<Exercise[]>('/exercises')),
  plan: {
    active: (u: string) => get<PlanView>(`/profiles/${u}/plan`),
    generate: async (u: string) => must(await post<PlanView>(`/profiles/${u}/plan/generate`)),
    adjustments: async (u: string) => must(await get<AdjustmentRequest[]>(`/profiles/${u}/plan/adjustments`)),
    adjust: async (u: string, a: AdjustmentInput) => must(await post<AdjustmentOutcome>(`/profiles/${u}/plan/adjustments`, a)),
  },
  workouts: {
    next: (u: string, day?: number) => get<NextWorkoutView>(`/profiles/${u}/workouts/next${day === undefined ? '' : `?day=${day}`}`),
    log: async (u: string, w: WorkoutInput) => must(await post<LoggedWorkoutView>(`/profiles/${u}/workouts`, w)),
    history: async (u: string) => must(await get<WorkoutLog[]>(`/profiles/${u}/workouts?limit=50`)),
    /** Sets entered but not saved yet, or null. */
    draft: (u: string) => get<WorkoutDraft>(`/profiles/${u}/workouts/draft`),
    saveDraft: (u: string, d: WorkoutDraft) => put<void>(`/profiles/${u}/workouts/draft`, d),
    discardDraft: (u: string) => del(`/profiles/${u}/workouts/draft`),
    progress: async (u: string, weeks = 12) => must(await get<ProgressView>(`/profiles/${u}/workouts/progress?weeks=${weeks}`)),
  },
  guidance: {
    get: async (u: string) => must(await get<GuidanceView>(`/profiles/${u}/guidance`)),
    logWeight: async (u: string, dateUtc: string, weightKg: number) =>
      must(await post<GuidanceView>(`/profiles/${u}/guidance/bodyweight`, { dateUtc, weightKg })),
  },
  evidence: {
    sources: async (u: string) => must(await get<SourceWithTrust[]>(`/profiles/${u}/evidence/sources`)),
    claims: async (u: string) => must(await get<ClaimWithStatus[]>(`/profiles/${u}/evidence/claims`)),
    rules: async (u: string) => must(await get<SourceRule[]>(`/profiles/${u}/evidence/rules`)),
    addRule: async (u: string, r: RuleInput) => must(await post<SourceRule>(`/profiles/${u}/evidence/rules`, r)),
    deleteRule: (u: string, id: string) => del(`/profiles/${u}/evidence/rules/${id}`),
  },
  admin: {
    sources: async () => must(await get<SourceWithTrust[]>('/admin/sources')),
    importPmids: async (pmids: string[]) => must(await post<ImportResult>('/admin/sources/pubmed', { pmids })),
    search: async (term: string, maxResults: number, reviewsOnly: boolean) =>
      must(await post<ImportResult>('/admin/sources/pubmed-search', { term, maxResults, reviewsOnly })),
    verify: async () => must(await post<VerificationReport>('/admin/sources/verify', {})),
    addWebSource: async (s: { url: string; title: string; authors: string; publisher: string; year: number | null; evidenceType: EvidenceType; developerVerified: boolean }) =>
      must(await post<Source>('/admin/sources/web', s)),
    rules: async () => must(await get<SourceRule[]>('/admin/rules')),
    addRule: async (r: RuleInput) => must(await post<SourceRule>('/admin/rules', r)),
    deleteRule: (id: string) => del(`/admin/rules/${id}`),
    claims: async () => must(await get<ClaimWithStatus[]>('/admin/claims')),
    saveClaim: async (id: string, c: ClaimInput) => must(await put<Claim>(`/admin/claims/${id}`, c)),
    reReview: async (id: string, note: string) => must(await post<Claim>(`/admin/claims/${id}/re-review`, { note })),
    revisions: async (id: string) => must(await get<ClaimRevision[]>(`/admin/claims/${id}/revisions`)),
    notes: async () => must(await get<AdjustmentRequest[]>('/admin/notes')),
  },
};
