# Code walkthrough

A reading order for onboarding a developer. Each stop says what to look at and the question it answers. Plan on about 90 minutes.

## 1. The evidence model (20 min): "where does advice come from?"

| File | Look for |
|---|---|
| `src/EvidenceFit.Core/Evidence/Source.cs` | `VerificationStatus`: only `Verified` sources can ever be trusted. |
| `src/EvidenceFit.Core/Evidence/Claim.cs` | `Parameters` (numbers engines use) and `ParameterNotes` (honesty about operational choices). |
| `src/EvidenceFit.Core/Evidence/SourceRule.cs` | The four ways a rule matches (`Matches`). |
| `src/EvidenceFit.Core/Evidence/TrustEvaluator.cs` | The five-step precedence. Blacklists always win. |
| `src/EvidenceFit.Core/Evidence/EvidenceContext.cs` | `Check(claimId)`, **the evidence gate.** Everything else calls this. |
| `src/EvidenceFit.Core/Evidence/Recommendation.cs` | Why an answer without citations can't be constructed (`Answer` throws; `FromChecks` is the usual entry point). |
| `src/EvidenceFit.Core/Evidence/ClaimKeys.cs` | Every claim the engines depend on, with its parameters. |

Exercise: in `tests/EvidenceFit.Core.Tests/EvidenceTests.cs`, read `Blacklisting_one_of_two_sources_keeps_the_claim_but_drops_that_citation`.

## 2. The engines (30 min): "how are plans and adjustments computed?"

| File | Look for |
|---|---|
| `Core/Training/Model.cs` | `UserProfile` (everything a plan depends on), `TrainingPlan` (versioned), `SetLog` (RIR = difficulty). |
| `Core/Training/PlanGenerator.cs` | The six steps in the class comment. Required claims mean no plan; optional claims leave a field empty. |
| `Core/Training/PlanPresenter.cs` | Read-time re-checking (ADR-003). |
| `Core/Training/ProgressionEngine.cs` | The decision table: FirstSession, IncreaseLoad, HoldLoad, DecreaseLoad, AddReps. |
| `Core/Training/Adjustments.cs` | Change requests are applied to a copy of the profile. |
| `Core/Nutrition/NutritionAdvisor.cs` | The deliberate "no answer" for calories without a maintenance intake. |

Exercise: run `dotnet test` and read `ProgressionEngineTests`. Each test name is one rule.

## 3. Persistence and ingestion (15 min): "how does data get in and out?"

| File | Look for |
|---|---|
| `Infrastructure/Mongo/MongoContext.cs` | Conventions instead of attributes; collections; indexes and why each exists. |
| `Infrastructure/Stores/EvidenceStore.cs` | `LoadContextAsync`: the per-request snapshot. |
| `Infrastructure/Stores/UserDataStores.cs` | `PlanStore.SaveNewVersionAsync`: the insert-then-deactivate order and why it's safe. |
| `Infrastructure/PubMed/PubMedClient.cs` | Rate limiting (NCBI's 3 requests/second), publication-type mapping. |
| `Infrastructure/PubMed/PubMedClient.cs` | `ClassifyIntegrity`: how PubMed's retraction and concern markers are read. |
| `App/Services/SourceVerificationWorker.cs` | The daily re-check that catches new retractions. |
| `Infrastructure/PubMed/SourceIngestionService.cs` | Import leaves sources untrusted; verification keeps statuses on network errors. |
| `Infrastructure/Seed/*.cs` | The verified starting evidence. `SeedClaims` shows how to write a claim. |

### Storage and the three hosts (15 min)

| File | Look for |
|---|---|
| `Infrastructure/Stores/StoreInterfaces.cs` | The contracts, and why evidence and personal data are stored apart. |
| `Infrastructure/Stores/DeveloperEvidenceStore.cs` | The workbench: evidence in MongoDB, a person's own rules in the data file. |
| `Infrastructure/Stores/Local/LocalDataFile.cs` | Safe writes (temporary file, then replace), daily backups, never overwriting an unreadable file. |
| `Infrastructure/Stores/Local/LocalStores.cs` | Each store as a few lines over one in-memory document; evidence read-only, check results kept apart. |
| `Infrastructure/Stores/Local/EvidenceBundle.cs` | What ships with each release, and the export the developer runs. |
| `Api/EvidenceFitApp.cs` | Every difference between the developer's workbench and the installed app, in one file. |
| `Api/Access/AccessSetup.cs` | Who may call the API with no accounts: this computer only, plus the launch secret (app) or the browser's `Sec-Fetch-Site` report (workbench). |
| `Desktop/Program.cs` | The whole desktop host: start the API, open the window, stop on close. |
| `App/AppServices.cs` | `AddEvidenceFitWithoutWebServer`: everything the Android app runs, also built by the router tests. |
| `App/Bridge/AppRequestRouter.cs` | The Android app's API: each route next to the service call its controller makes. |
| `Android/MauiProgram.cs`, `Android/JsBridge.cs` | The phone host: data folder, evidence bundle, and the three methods the screens call (docs/ANDROID.md). |
| `tests/EvidenceFit.Api.Tests/RequestRouterTests.cs` | The proof that the phone answers like the desktop app, request by request. |

## 4. The API (10 min): "how does a request flow?"

| File | Look for |
|---|---|
| `Api/Program.cs` | The composition root: every moving part in one screen. |
| `Api/Services/StartupTasks.cs` | Index creation and seeding (awaited), then verification (in the background). |
| `Core/Training/StallDetector.cs` | What counts as a stall, and why the threshold comes from a claim. |
| `Core/Training/ProgressSummary.cs` | Chart data from logs: arithmetic only, so no citations. |
| `App/Services/WorkoutService.cs` | The feedback loop: next workout, log, "what changes next time". |
| `App/Services/PlanService.cs` | `AdjustAsync`: apply, regenerate, save only on success, record the outcome. |
| `App/Contracts/Inputs.cs` | Request DTOs, separate from domain types (prevents mass assignment). |
| `Api/Access/ProfileOwnershipFilter.cs` | The single check that a profile in the route exists and belongs to the owner. |
| `tests/EvidenceFit.Api.Tests/ApiTests.cs` | The access and deletion guarantees, proven through real HTTP and MongoDB. |
| `Core/Evidence/ClaimReview.cs` | Review schedule (Current, Due, Overdue), `ClaimRevision` (the approval record) and `NewerEvidence`. |
| `App/Services/DataService.cs` | "Your data": where it is, settings, backup, restore (called by `AccountController` and the phone). |

## 5. The UI (15 min): "how is advice shown?"

| File | Look for |
|---|---|
| `client/src/api/client.ts` | One `request` function; problem details become readable errors; a 401 shows the "cannot open your data" page. |
| `client/src/settings.ts` | The person's settings (active profile, theme, bar weight) from `/api/account/settings`, read once per page load and saved on every change. Kept in the data file, not localStorage, because the installed app's address changes every start (ADR-025). |
| `client/src/workout/` | The workout screen's helpers. `restTimer.ts`: entering a set's reps (in a set that was empty) starts a timer at the exercise's prescribed, cited rest; it counts to an end time so a phone pausing the page cannot make it drift; at the end it vibrates and beeps. `plates.ts`: plates per side for each weight on barbell exercises (arithmetic, so no citation), with the bar weight saved in the data file's settings. `draft.ts`: the sets typed are saved as a draft as they are typed and put back when the screen opens again (ADR-025). |
| `client/src/theme.tsx`, `styles.css` | Light and dark colours: one set of CSS variables each. "Match system" (the default) follows the operating system; the footer's Theme menu can fix Light or Dark, saved in the data file's settings (ADR-025). Dark text is at least 7:1 against its background. Below 700px wide (phones) the layout goes to one column, the page links scroll sideways in one row, wide tables scroll inside their card, fields use 16px text, and on touch screens controls are at least 44px tall. |
| `client/src/auth.tsx`, `main.tsx` | Which links to show (Developer, desktop link handling), mirrored from the server; no sign-in. |
| `client/src/components/Evidence.tsx` | `RecommendationView`, the single path for showing advice. |
| `client/src/pages/WorkoutPage.tsx` | Logging weight, reps and RIR; the "what changes next time" screen. |
| `client/src/pages/ProgressPage.tsx` | Two SVG charts with hover details and table views; no charting library. |
| `client/src/pages/SourcesPage.tsx` | User whitelist/blacklist and the live effect on claims. |
| `client/src/pages/AdminPage.tsx` | The developer evidence workflow, top to bottom. |

## Common tasks

- **Publish a release:** follow docs/RELEASING.md (set the version, add CHANGELOG.md notes, push a `v` tag).
- **Change a number the app uses:** edit the claim on the Developer page (not the code). Explain any non-source number in Parameter notes.
- **Add a new kind of advice:** see "Adding evidence" in EVIDENCE-POLICY.md.
- **Add an exercise:** add it to `SeedExercises` (inserted on next start), or insert it into the `exercises` collection.
- **Add a change-request type:** add an `AdjustmentType`, handle it in `AdjustmentEngine.Apply` with a test, and add its label in `PlanPage.tsx`.
