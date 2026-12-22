# Architecture

## The one idea to understand first

Advice never comes from code. It comes from **claims**: reviewed statements in the database, each citing one or more **sources**. The engines (plan generator, progression, nutrition) ask the **evidence gate** "is claim X usable for this user right now?" and read their numbers from the claim. If the answer is no, the engine returns a **no answer** with the reason.

```mermaid
flowchart LR
    PubMed[(PubMed E-utilities)] -->|import, verify| Sources
    Dev[Developer] -->|writes, approves| Claims
    Sources --- Claims
    Rules[Whitelist / blacklist<br/>global + per user] --> Gate
    Sources --> Gate{Evidence gate<br/>EvidenceContext.Check}
    Claims --> Gate
    Gate -->|supported: params + trusted citations| Engines[Plan / Progression / Nutrition engines]
    Gate -->|unsupported: reason| NoAnswer[No answer + reason]
    Engines --> Rec[Recommendation&lt;T&gt;<br/>value + summary + citations]
```

## Projects and layers

| Project | Responsibility | Depends on |
|---|---|---|
| `EvidenceFit.Core` | Domain model and **pure** logic: no database, no HTTP, no clock except where passed in. Everything here is unit-testable. | nothing |
| `EvidenceFit.Infrastructure` | Store interfaces. Evidence: MongoDB in the developer's workbench, a bundled file in the installed app. Personal data: always a file on the device (`Stores/Local`). PubMed client and ingestion, seed data. | Core, MongoDB.Driver |
| `EvidenceFit.App` | The app's logic with no web server: the services behind every screen (profiles, your data, evidence, plan, workout, guidance), the request types, the daily PubMed checks, and `Bridge/AppRequestRouter`, which answers the Android app's requests the way the API's controllers do (ADR-027). | Core, Infrastructure |
| `EvidenceFit.Api` | HTTP: controllers, request contracts, startup tasks, access rules (`Access/`); the services it calls live in `EvidenceFit.App`. Run on its own it is the developer's workbench (ADR-022). | Core, Infrastructure, App |
| `EvidenceFit.Desktop` | The installed desktop app (Windows, macOS, Linux): starts the API in local mode on 127.0.0.1 and opens a Photino window on it (ADR-020, ADR-021). | Api, Photino.NET |
| `EvidenceFit.Android` | The Android app: a MAUI HybridWebView showing the same screens, which call `AppRequestRouter` through the bridge instead of HTTP (ADR-024, ADR-027, docs/ANDROID.md). Not in `EvidenceFit.slnx`. | App, .NET MAUI |
| `evidencefit.client` | React + TypeScript UI. Talks to the app's logic only through `src/api/client.ts`: fetch on the desktop, the HybridWebView bridge on Android. | the API's JSON |
| `EvidenceFit.Core.Tests` | xUnit tests of Core, using the real seed data from Infrastructure. | Core, Infrastructure |

The rule is that dependencies point inward: Core knows nothing about MongoDB or ASP.NET. That is why the most important code (trust, plans, progression) can be tested in milliseconds without a database.

## Request flow (example: "what's my next workout?")

```mermaid
sequenceDiagram
    participant UI as WorkoutPage.tsx
    participant C as WorkoutsController
    participant S as WorkoutService
    participant DB as Stores (MongoDB)
    participant E as EvidenceContext
    participant P as ProgressionEngine
    UI->>C: GET /api/profiles/{userId}/workouts/next
    C->>S: NextAsync(userId)
    S->>DB: profile, active plan, last workout
    S->>DB: LoadContextAsync(userId): sources, claims, rules
    DB-->>S: EvidenceContext (in memory)
    loop each planned exercise
        S->>E: Check(prescription claims)
        S->>DB: last logged sets for exercise
        S->>P: Next(planned, lastSets, increment, evidence)
        P->>E: Check(progression.load-increase)
        P-->>S: Recommendation<LoadDecision>
    end
    S-->>UI: NextWorkoutView (each item: value + citations, or no answer)
```

Every feature follows the same four steps in its service: **load** (profile + evidence context), **run** a pure engine, **persist**, **present**.

## Data model

MongoDB (the developer's workbench) holds only the evidence. Personal data is one JSON file on the device (`Stores/Local/LocalDataFile.cs`, `PersonalData`), with the same document shapes as the rows marked *data file* below (ADR-022).


| Collection | Document | Key points |
|---|---|---|
| `sources` | `Source` | Paper or web page. `verification` must be `Verified` to be trusted. Unique partial index on `pmid`. |
| `claims` | `Claim` | `_id` is a readable key (`nutrition.protein.build`). `parameters` feed the engines. `status` must be `Approved`. |
| `sourceRules` | `SourceRule` | Whitelist/blacklist. `scope` Global or User. Matches a source, journal, domain or study type. |
| `exercises` | `Exercise` | Catalog. Descriptive data, not advice. |
| `profiles` (data file) | `UserProfile` | Everything the plan depends on. Weights in kg. |
| `plans` (data file) | `TrainingPlan` | Versioned: a change creates a new version; one is active. Unique index (userId, version). |
| `workouts` (data file) | `WorkoutLog` | Each set's weight, reps, reps in reserve. Indexed for "last time I did exercise X". |
| `bodyweight` (data file) | `BodyweightEntry` | One per user per day (unique index). |
| `adjustments` (data file) | `AdjustmentRequest` | Every change request and its outcome (Applied, Rejected, Recorded). |

Serialization is configured once, by convention, in `MongoContext.RegisterConventions`: camelCase field names, enums as strings, unknown fields ignored. Domain classes have no MongoDB attributes. Ids are GUID strings generated by the app (`Ids.New()`), except claims and exercises, which use readable keys, and seed sources (`pmid-{PMID}`).

## API endpoints

No accounts (ADR-022). Every endpoint requires a caller that got in (`Access/AccessSetup.cs`): in the installed app the window with this launch's secret, in the workbench its own browser pages and local programs, never another web site.

Both hosts, "Your data" (`Controllers/AccountController.cs`):

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/account/me` | The caller (`isAdmin` in the workbench, `isDesktopApp` in the installed app), or 204 when refused (public) |
| GET | `/api/account/data` | Where the data file and backups are, and when data was last saved |
| GET | `/api/account/backup` | Download a complete backup |
| POST | `/api/account/restore` | Replace all data with a backup or a former website export (multipart file; the current data is copied to `backups\` first) |

Installed app only: `POST /api/shell/open` opens an http(s) address in the person's browser.

Both hosts: `GET /api/licenses` and `GET /api/licenses/{file}` serve the open-source licences (public).

User endpoints. Every `{userId}` (a profile id) must exist on this device (`ProfileOwnershipFilter`, otherwise 404):

| Method | Path | Purpose |
|---|---|---|
| GET/POST | `/api/profiles` | List / create profiles |
| GET/PUT/DELETE | `/api/profiles/{userId}` | Read / update / permanently delete a profile and all its data |
| GET | `/api/exercises` | Exercise catalog |
| GET | `/api/profiles/{userId}/plan` | Active plan, re-checked against current evidence (204 if none) |
| POST | `/api/profiles/{userId}/plan/generate` | New plan version from profile (422 + reason if impossible) |
| GET | `/api/profiles/{userId}/plan/history` | All plan versions |
| GET/POST | `/api/profiles/{userId}/plan/adjustments` | List / submit change requests |
| GET | `/api/profiles/{userId}/workouts/next?day=N` | Next session with adjusted loads |
| POST | `/api/profiles/{userId}/workouts` | Log a session; returns next-time changes |
| GET | `/api/profiles/{userId}/workouts` | History |
| GET | `/api/profiles/{userId}/workouts/progress?weeks=12` | Chart data: best set per session per exercise, weekly sets per muscle, plan targets |
| GET | `/api/profiles/{userId}/guidance` | Nutrition, recovery, supplements, weight trend |
| POST | `/api/profiles/{userId}/guidance/bodyweight` | Log bodyweight |
| GET | `/api/profiles/{userId}/evidence/sources` | Every source with trust status for this user and the reason |
| GET | `/api/profiles/{userId}/evidence/claims` | Every claim with whether it is usable |
| GET/POST/DELETE | `/api/profiles/{userId}/evidence/rules[/{ruleId}]` | The user's whitelist/blacklist |

Developer endpoints, workbench only (the Admin role, which only the workbench grants):

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/admin/sources` | Sources with global trust |
| POST | `/api/admin/sources/pubmed` | Import by PMID |
| POST | `/api/admin/sources/pubmed-search` | Search PubMed and import results |
| POST | `/api/admin/sources/web` | Add a non-PubMed source |
| POST | `/api/admin/sources/verify` | Re-verify all PubMed sources |
| GET/POST/DELETE | `/api/admin/rules[/{ruleId}]` | Global whitelist/blacklist |
| GET | `/api/admin/claims` | Claims with usability |
| PUT | `/api/admin/claims/{id}` | Create or replace a claim (kept as a new revision) |
| POST | `/api/admin/claims/{id}/re-review` | Record that an approved claim still stands, with a note |
| GET | `/api/admin/claims/{id}/revisions` | The claim's approval record: every version, newest first |
| GET | `/api/admin/notes` | Free-text user notes to review |

In Development, the OpenAPI document is at `/openapi/v1.json`. Errors use RFC 7807 problem details (`ApiExceptionHandler`).

## Front end

`src/evidencefit.client` is a Vite + React + TypeScript app.

- `src/api/types.ts` mirrors the C# types; `src/api/client.ts` is the only code that calls `fetch`.
- `src/components/Evidence.tsx` holds `RecommendationView`, the one component every page uses to show advice. It shows the value, summary, caveats and citations, or a "No answer" box. Because every page goes through it, a citation can't be forgotten.
- `src/units.ts` is the only place unit conversion happens: kg/lb for weights, and cm to feet and inches for height. The API stores only kg and cm. On the profile form, height can be typed in cm or in feet and inches (it defaults to feet and inches when the weight unit is pounds); the choice isn't stored, and the API always receives centimeters.
- `src/profile.tsx` holds the active-profile context and the `useLoad` data hook used by every page.
- Pages: Workout (log sets, see adjustments), Plan (plan, rationale, change requests), Nutrition & recovery, History, Sources (user trust controls), Profile, Developer.

In development, pressing F5 on the API makes ASP.NET Core's SPA proxy start Vite (`SpaProxyLaunchCommand` in `EvidenceFit.Api.csproj`). On Windows the command is `dev --strictPort`, which runs `src/evidencefit.client/dev.cmd`. That script uses Node.js from PATH, or Visual Studio's bundled Node.js when none is installed, so a fresh Windows machine needs no separate Node.js install. The proxy adds `.cmd` to the command name itself and needs at least one argument, which is why the command is `dev --strictPort` and not `dev.cmd`. Other platforms use `npm run dev`. Vite proxies `/api` to the API, so there's no CORS. In production `dotnet publish` builds the client into the API's `wwwroot` (Visual Studio's React + ASP.NET Core pattern), and the API serves it.
