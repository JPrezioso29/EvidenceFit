import type { AccountView, AdjustmentInput, ProgressView, AdjustmentOutcome, AdjustmentRequest, ClaimWithStatus, Exercise, GuidanceView, ImportResult, LoggedWorkoutView, NextWorkoutView, PlanView, ProfileInput, RuleInput, Source, SourceRule, SourceWithTrust, UserProfile, VerificationReport, WorkoutInput, WorkoutLog, Claim, ClaimInput, ClaimRevision, EvidenceType, LocalDataInfo, LicenseIndex } from './types';

/** Error with the API's problem details already turned into one readable message. */
export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

/**
 * Fired when the server answers 401 to a data request: the session expired, or the password was changed in
 * another browser. auth.tsx listens and shows the sign-in page.
 */
export const SIGNED_OUT_EVENT = 'evidencefit:signed-out';

/**
 * The only function that talks to the server. 204 becomes null; any non-2xx becomes an ApiError whose message
 * combines the problem title, detail and validation errors, so pages can just show `error.message`.
 * The sign-in cookie is HttpOnly: this code never sees it, the browser sends it automatically (same origin).
 */
async function request<T>(method: string, path: string, body?: unknown): Promise<T | null> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (body !== undefined) headers['Content-Type'] = 'application/json';

  const res = await fetch(`/api${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  if (res.status === 204) return null;
  if (res.status === 401 && !path.startsWith('/account/')) window.dispatchEvent(new Event(SIGNED_OUT_EVENT));
  if (!res.ok) {
    let message = `${res.status} ${res.statusText}`;
    try {
      const p = await res.json();
      const errors = p.errors ? Object.values(p.errors as Record<string, string[]>).flat().join(' ') : '';
      message = [p.title, p.detail, errors].filter(Boolean).join(': ');
    } catch {
      /* body was not JSON; keep the status text */
    }
    throw new ApiError(res.status, message);
  }
  return (await res.json()) as T;
}

const get = <T>(p: string) => request<T>('GET', p);
const post = <T>(p: string, b?: unknown) => request<T>('POST', p, b ?? {});
const put = <T>(p: string, b: unknown) => request<T>('PUT', p, b);
const del = (p: string) => request<void>('DELETE', p);
const must = <T>(v: T | null): T => {
  if (v === null) throw new ApiError(500, 'The server returned no data.');
  return v;
};

export const api = {
  account: {
    /** The signed-in account, or null when nobody is signed in. */
    me: () => get<AccountView>('/account/me'),
    register: async (email: string, password: string, rememberMe: boolean) =>
      must(await post<AccountView>('/account/register', { email, password, rememberMe })),
    login: async (email: string, password: string, rememberMe: boolean) =>
      must(await post<AccountView>('/account/login', { email, password, rememberMe })),
    logout: () => post<void>('/account/logout'),
    changePassword: (currentPassword: string, newPassword: string) =>
      post<void>('/account/change-password', { currentPassword, newPassword }),
    /** Same-origin link: the browser sends the sign-in cookie and saves the file. */
    exportUrl: '/api/account/export',
    deleteAccount: (password: string) => post<void>('/account/delete', { password }),
    // ----- Installed app only (Local/LocalAccountController.cs) -----
    dataInfo: async () => must(await get<LocalDataInfo>('/account/data')),
    /** Same-origin link to a complete backup file. */
    backupUrl: '/api/account/backup',
    /** Replaces all data on this device with a backup or a website export. Not JSON, so it skips request(). */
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
    /** Installed app only: opens a web address in the person's own browser (Local/LocalAccountController.cs). */
    open: (url: string) => post<void>('/shell/open', { url }),
  },
  licenses: {
    index: async () => must(await get<LicenseIndex>('/licenses')),
    /** Same-origin link to one licence text. */
    textUrl: (file: string) => `/api/licenses/${encodeURIComponent(file)}`,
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
