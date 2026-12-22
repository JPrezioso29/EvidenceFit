# Architecture decision records

Each record states the context, the decision, and its consequences, including the downsides we accepted.

## ADR-001: Evidence comes from PubMed plus human-reviewed claims, not general web scraping

**Context.** The brief asks for advice drawn from the most reputable sources on the internet, and also says it is better to give no answer than a wrong one. Nothing in the project may cost money, which rules out paid AI services that could read and summarize arbitrary pages.

**Decision.** The "scraper" is the NCBI E-utilities API (free, public, structured). It imports papers as **sources** with exact bibliographic data. Advice comes only from **claims**: short statements a developer writes after reading the source, with the exact parameters the engines need. A new source is verified (its data came from PubMed) but not whitelisted, so it can't affect users until a developer reviews it, writes or updates a claim, and whitelists it.

**Consequences.**
- The evidence base grows by deliberate review, not automatically. That's slower, but it's the only way to honor "no wrong answers" without paid AI.
- Scraping arbitrary sites (forums, blogs, supplement sellers) was rejected: page layouts change, extraction misreads pages, and the sources are of uneven quality.
- Non-PubMed sources (for example a government guideline page) can be added by hand; they are marked Verified only if the developer confirms they checked them.

## ADR-002: Recommendations are a type that can't exist without citations

**Decision.** Every advisory API value is `Recommendation<T>`. Its constructor is private; `Answer(...)` throws unless every evidence check it rests on is supported and there's at least one trusted citation. The alternative is `NoAnswer(reason)`.

**Consequences.** Forgetting a citation is a runtime error caught by tests, not a silent bug. In the UI, `RecommendationView` is the one way advice is displayed, so citations always render.

## ADR-003: Evidence is re-checked at read time

**Context.** A user may blacklist a source after their plan was generated.

**Decision.** Plans store the ids of the claims behind each prescription, not the citations. `PlanPresenter` re-checks those claims on every read. Unsupported prescriptions are hidden with a reason, and the user is asked to regenerate.

**Consequences.** Trust changes take effect immediately everywhere. The cost is loading the evidence base per request (small: hundreds of documents). If it grows, cache sources, claims and global rules in memory and invalidate the cache on developer writes.

## ADR-004: Local profiles plus a developer key, no user accounts in version 1

**Status.** Superseded by ADR-011 (real sign-in). Kept for history.

**Decision.** Profiles have no passwords; the active profile id is kept in the browser. Developer endpoints require `X-Admin-Key` (`AdminKeyAttribute`, constant-time comparison).

**Consequences.** Version 1 is meant for a trusted local machine; the dev server binds to localhost. **Before any shared or internet deployment**, add ASP.NET Core Identity (or an external identity provider) and check on every `/api/profiles/{userId}/...` route that the caller owns `userId`. Replace `[AdminKey]` with a role policy; controllers don't otherwise change.

## ADR-005: Pure Core, thin stores, services that orchestrate

**Decision.** All rules live in `EvidenceFit.Core` as static, deterministic functions. Stores are thin MongoDB wrappers without business logic. API services do load, run, persist, present.

**Consequences.** The important logic has fast tests and no mocks. There's no generic repository: each store has only the queries it needs, which keeps queries visible and indexable.

## ADR-006: Plans are a pure function of the profile; adjustments edit the profile

**Decision.** A user's change request (days per week, exclude an exercise, equipment, emphasize a muscle) is applied to a **copy** of the profile. The plan is regenerated from the copy, and the profile and new plan are saved **only if** generation succeeds. Every request is stored with its outcome. Free-text requests are recorded for the developer and never acted on automatically.

**Consequences.** Adjustments are deterministic and testable, and a request can never leave the user without a valid plan. The cost is that a request needing judgment ("my knee hurts on lunges") becomes a structured action (remove the exercise) plus a note.

## ADR-007: Progression from reps plus reps in reserve

**Decision.** Users rate each set's difficulty as reps in reserve (RIR), shown with the equivalent RPE. The engine treats reps + RIR as the reps the lifter "can perform" and applies ACSM's rule: a 2-10% load increase once that is at least one rep over the top of the range. It uses the smallest equipment step of at least 2%, and holds the load if that step is over 10%. A missing RIR counts as 0, the conservative reading. The full decision table is in `ProgressionEngine`'s doc comment.

**Consequences.** Progression works for lifters who stop short of failure. Increments are per equipment type and user-editable, because the "2-10%" rule interacts with real plate and dumbbell steps.

## ADR-008: No built-in numbers; operational choices are labeled

**Decision.** Engines contain no default numbers for advice. Where a number is the app's operational choice within a range the sources support (for example a target of 1-3 reps in reserve), the claim's `ParameterNotes` says so, and the UI shows that note next to the claim.

**Consequences.** Every number a user sees can be traced to a claim and a source, or to an explicit, reviewable statement of how the app applies the source. See the review list in EVIDENCE-POLICY.md.

## ADR-009: Weights stored in kilograms, converted only in the UI

**Decision.** The API and database are kg-only. `units.ts` converts for display and input; the progression engine formats its instructions in the user's units.

## ADR-010: MongoDB conventions instead of attributes; insert-only seeding

**Decision.** BSON mapping is configured by a convention pack. The seeder inserts missing documents but never overwrites, and whitelists a seed source only when first inserting it.

**Consequences.** Developer edits (a revised claim, a blacklisted seed source) survive restarts. To ship a revised seed claim to an existing database, edit it on the developer page or delete it so it's re-seeded.

## ADR-011: Real sign-in with ASP.NET Core Identity, cookies, and one ownership check

**Status.** Supersedes ADR-004. **Superseded by ADR-022** (2026-12-17): there are no accounts any more. Kept for the history; the ownership filter it introduced remains.

**Context.** Anyone who knew or guessed a profile id could read and change that profile, and the developer pages were protected by one shared key. User security comes first, so this had to change before anything else.

**Decision.**
- **Accounts:** ASP.NET Core Identity (free, part of .NET) handles password hashing (PBKDF2), lockout and security stamps. Identity only ships an Entity Framework store, so `Api/Identity/MongoUserStore.cs` stores accounts in the MongoDB collection `users`. The store only reads and writes fields; all security logic stays in Identity. Unique indexes on the normalized email and user name stop duplicate accounts even under concurrent sign-ups.
- **Sessions:** an encrypted cookie (`EvidenceFit.Auth`), HttpOnly (scripts cannot read it), SameSite=Strict (browsers do not send it on requests started by other sites, which blocks cross-site request forgery without extra tokens), Secure outside development, 14 days sliding. Cookies instead of tokens in localStorage, because a stolen localStorage token is a full account takeover after any script injection.
- **Default deny:** the authorization fallback policy requires a signed-in account for every endpoint. Only the page files, OpenAPI (development), unknown /api routes (404) and `/api/account/{me,register,login,logout}` are anonymous.
- **Ownership in one place:** `ProfileOwnershipFilter` runs before every controller action. If the route has `{userId}` (a profile id), the profile must belong to the signed-in account, otherwise 404 (not 403, which would confirm the id exists). A new endpoint under `/api/profiles/{userId}/...` is protected automatically. One account may own several profiles.
- **Developers:** the Admin role replaces the shared key. Configuration (`Admin:Emails`) lists the admin emails; the role is synced at every sign-in, so removing an email removes the role at that account's next sign-in. There is no UI that grants admin. Approvals and imports now record the developer's email instead of "developer".
- **Brute force:** 5 wrong passwords lock an account for 15 minutes; each client IP gets at most 10 sign-in or registration attempts a minute (built-in ASP.NET Core rate limiter). Unknown emails get the same message and the same hashing time as wrong passwords, so the sign-in form cannot be used to find out who has an account.
- **Passwords:** at least 10 characters, no forced symbols (NIST SP 800-63B: length beats composition rules). Changing the password signs out other sessions within 5 minutes.

**Consequences.**
- Profiles created before this change have no owner and are unreachable (safe default). In development they stay in the database; delete them or set `ownerId` by hand if needed.
- No email is sent (that would need a paid or external mail service), so there is no email confirmation and no "forgot password". Adding them later means an `IEmailSender` plus the matching Identity token providers.
- Data protection keys (which encrypt the cookie) are kept in the default per-user location. That is fine for one machine. A multi-server or container deployment must persist them in a shared place, or every restart signs everyone out.
- The client never decides security. `auth.tsx` only mirrors `/api/account/me` to choose which screen to show; any 401 from the server sends the user back to the sign-in page.

## ADR-012: Retracted and flagged papers are detected automatically and withhold whole claims

**Context.** Papers are sometimes retracted, or get an "expression of concern", years after publication. Advice built on them is misinformation, and the app should not depend on a developer noticing.

**Decision.** Verification reads PubMed's own retraction and concern markers (`PubMedClient.ClassifyIntegrity`) and runs at startup and daily (`SourceVerificationWorker`). A flagged source gets the status `Retracted` or `ExpressionOfConcern`, which `TrustEvaluator` never trusts, and `EvidenceContext.Check` withholds any claim citing it, not just that citation. Claims are not edited automatically: the check happens at read time like every other trust decision (ADR-003), so the developer's re-review is a deliberate edit.

**Consequences.** One flagged paper can switch off several prescriptions until a developer acts. That is intended ("better no answer than a wrong one"). An expression of concern is treated like a retraction even though some are later resolved; a developer can re-add the claim with other sources. Only PubMed sources are covered. The check costs one free E-utilities request per 100 sources per day.

## ADR-013: Progress charts show data only; stall advice is a cited suggestion, never an automatic change

**Decision.**
- **Charts** (`ProgressSummary`, Progress page) show the user's own logs: the heaviest set per session for one exercise (reps for body-weight exercises) and sets per muscle per week next to what the plan prescribes. They are arithmetic on the user's data, not advice, so they carry no citations. No estimated one-rep max is shown: that formula would be a claim needing its own reviewed evidence. Charts are plain SVG (two simple charts do not justify a library), each with a table view and hover details.
- **Stalls** (`StallDetector`): an exercise is stalled when each of its last N sessions failed to beat the best top set logged before them. N comes from the `progression.stall-variation` claim (3, labeled as an operational choice); without that claim, nothing is called a stall.
- **Advice** for a stall lists only options whose claims are supported: swapping to a different exercise for the same muscle (systematic review of exercise variation, which also warns against changing too often) and, more weakly, a lighter week (coach consensus plus one trial; the text says the evidence is limited). Swapping is one click, but it is the ordinary "remove an exercise" plan adjustment, confirmed by the user and recorded in the adjustment history. The app never changes a plan by itself.

**Consequences.** A planned lighter session counts as "no progress"; that is acceptable because the result is only a suggestion. The evidence for plateau handling is thin, and the claims say so rather than overstating it.

## ADR-014: Data export and permanent deletion, through one list of personal data

**Decision.** `PersonalDataStore` is the single place that knows which collections hold a profile's data (profiles, plans, workouts, bodyweight, adjustments including free-text notes, and the profile's own source rules). Export and deletion both use it. Users can download everything as one JSON file (no password hash or security fields), delete one profile, or delete the whole account (password required again, so an unattended signed-in browser cannot do it).

**Details.**
- Deletion is permanent (hard delete), because the point is that the data is gone. There is no recycle bin.
- Without a MongoDB replica set there are no multi-collection transactions, so deletion is ordered instead: child data first, the profile next, the account last. If a step fails, the parent still exists and the user can retry; every step is safe to repeat.
- After account deletion, other signed-in browsers lose access within 5 minutes (the security-stamp check finds no account).
- Logs record only the account id of a deletion, never the email.
- Not covered: database backups, which are outside the app. Whoever runs the app must expire backups on a schedule if deletion needs to reach them.

**Consequences.** Adding a collection with per-profile data means adding it to `PersonalDataStore` (export and delete). The database tests (ADR-015) check that deleting a profile leaves nothing behind in any collection.

## ADR-015: Database tests against real MongoDB, and a free automated build

**Decision.** `tests/EvidenceFit.Api.Tests` runs the real application in memory (`WebApplicationFactory`) against a real MongoDB server, in a throwaway database per run that is dropped afterwards. No fake database: the queries, indexes, unique constraints and serialization conventions are exactly what production uses. PubMed is switched off in tests, so they need no network. Tests are tagged `Category=Database` so a machine without MongoDB can skip them. `Auth:AttemptsPerMinute` lets the tests create many accounts quickly; it is read per request, because settings added by the test host are applied after Program.cs registers services.

A GitHub Actions workflow builds and tests everything with MongoDB as a free service container, and fails on known-vulnerable packages.

**Alternatives.** An in-process MongoDB (for example EphemeralMongo) downloads a MongoDB binary per run; Testcontainers needs Docker on every developer machine. A local MongoDB is already required to run the app, and CI gets one for free, so neither was needed.

**Consequences.** `dotnet test` needs MongoDB unless filtered. The workflow does nothing until the code is pushed to GitHub; no repository or account was created for it.

## ADR-016: Approval record, scheduled re-review, and newer-evidence alerts

*The 12-month calendar described here is off by default since ADR-018; the approval record and newer-evidence search are unchanged.*

**Decision.** Claims carry a version number, and every save appends an immutable `ClaimRevision` (snapshot, who, when, change kind, note). `EvidenceStore.SaveClaimAsync` is the only write path, so no change escapes the record. Approved claims become Due after 12 months and Overdue (withheld from users by `EvidenceContext.Check`) 6 months later; both numbers are configuration. The daily background job searches PubMed for reviews and guidelines added since each claim's last review and lists them on the claim for a developer to read.

**Details.**
- Snapshots instead of diffs: a reviewer can read exactly what users were told on any date without replaying history.
- The search uses `[edat]` (date added to PubMed) rather than `[dp]` (publication date), because publication dates are often month- or year-only and would list papers the reviewer could already have seen. Seed search terms are exact title/abstract phrases (`[tiab]`): plain words are matched loosely by PubMed and pulled in unrelated papers in testing.
- Newer papers are a prompt for a human, never an automatic change: a newer review can agree with, refine or contradict a claim.
- Claims saved before this feature are recorded as version 1 at startup (change "Recorded"), and seed claims get their search terms if none is set.
- Overdue withholding is deliberately strict, in line with "better no answer than a wrong one". The grace period and the Developer page's "due" list give plenty of warning.

**Consequences.** If nobody reviews claims, the app slowly stops giving advice. That is intended. Deployers who cannot staff reviews should lengthen `ReviewEveryMonths` consciously rather than remove the check.

## ADR-017: Warm-ups, cardio alongside lifting, and lifters aged 65+; no further supplements

**Decision.** Three claims, six new PubMed-verified sources (all checked against PubMed's records and abstracts on 2026-12-16), shown in a "Training habits" section of the Nutrition & recovery page: warm-up (Fradkin 2010, Behm 2016), concurrent aerobic and strength training (Schumann 2022, Wilson 2012), and resistance training at 65 and over (Borde 2015, NSCA 2019). These are advice without numbers to compute, so their `Target` has no min or max and the page shows the label and the cited summary.

**Details.**
- The older-lifter note appears only from age 65 (the meta-analysis's inclusion criterion). Below that age it is not shown, because the claim says nothing about younger lifters.
- No program numbers change for older lifters: Borde reports low study quality, so its dose-response figures are not used as prescriptions.
- Supplements beyond creatine are out of scope by the project owner's decision (liability, and the poor evidence and safety record of many products).
- One remembered PMID for the warm-up meta-analysis pointed to an unrelated paper; the correct record was found by searching PubMed. Every new source is checked this way before it is cited.

## ADR-018: Review work sized for one person

*Superseded in part by ADR-019: no human review happens at all.*

**Context.** The project has one developer, without time to whitelist papers one by one or re-review every claim yearly. Under ADR-016's calendar, the app would have slowly stopped giving advice.

**Decisions.**
1. **Event-based re-review.** The calendar (`Evidence:Review:ReviewEveryMonths`) is 0 (off) by default. Reviews are prompted by events: a retraction (automatic withholding, unchanged) or newer research found by the daily PubMed search. A date alone does not make a claim wrong; a retraction or a contradicting review might.
2. **Newer research does not withhold advice, but users are told.** `Recommendation.Answer` adds a note to every recommendation whose claim has unread newer research, so the rule applies everywhere without each engine remembering it. Withholding on every new paper would silence the app often, for papers that mostly agree with existing claims.
3. **Trust by study type.** Global whitelist rules trust PubMed-verified meta-analyses, systematic reviews and position stands. Added once per database (marker in `seedMarkers`), so removing one is permanent. Verification, retraction checks and blacklists still apply, and papers matter only through reviewed claims.
4. **Skip verifying what can never be trusted.** `SourceIngestionService.SourcesToVerify` leaves out developer-blacklisted sources that no live claim cites. Cited ones are still checked, because their retraction must withhold the claim. User blacklists skip nothing (other users rely on the source). Removing a developer blacklist re-checks its sources immediately.
5. **Who reviews.** Claims are drafted and checked against PubMed abstracts by Claude in development sessions, with the developer approving. The app itself does not call a paid AI service to review claims: that would incur cost, which the project rules forbid.

**Consequences.** Review work is a short queue driven by real events. The trade-off is that a claim can be in use while newer research waits; users see that stated on the advice itself.

## ADR-019: No human review of research, stated openly

**Context.** The project owner has decided research will never be reviewed by a human developer.

**Decisions.**
1. **Keep advice when newer research appears, and show the papers.** `Recommendation.NewerResearch` lists the reviews found by the daily search (PubMed links), with a note that they "have not been compared with this advice". Wording never promises a review. Withholding advice instead was rejected by the owner: most topics get new reviews every year or two, so the app would gradually go silent, and most new reviews refine rather than contradict.
2. **Disclose AI authorship to users** in the footer of every page and on the sign-in page: the evidence summaries were written by an AI (Claude) from PubMed abstracts and are not reviewed by a human expert.
3. **Remove promises of human attention** from user-facing text: the retraction message, the free-text note confirmation (which now also points users with pain or injury to a health professional) and the note option's label. New seed claims record "written by Claude, an AI" as their reviewer; existing databases keep their recorded history unchanged.
4. **Automatic safeguards stay the backbone:** daily PubMed verification, automatic withholding on retraction or expression of concern, study-type trust rules with blacklists, and "no answer" whenever a claim lacks a trusted citation.

**Consequences.** The app keeps advising on its existing topics indefinitely, with honest labels. Its coverage only grows when someone runs a development session. The remaining risk is a claim contradicted by newer research that no one reads; users are shown that research exists and can read it.

## ADR-020: The Windows desktop app (Photino), with on-device data and evidence built into each release

**Context.** The owner wants an installed app with personal data on the device and no user accounts (docs/ROADMAP.md). Photino.NET hosts every desktop; Windows comes first because it can be built and tested on the development machine. The owner asked that evidence come built into each release.

**Decisions.**
1. **One API, two hosts.** `Api/EvidenceFitApp.cs` builds the app for both. The website (`Program.cs`, `AppMode.Server`) keeps MongoDB, accounts and the developer page. The desktop app (`src/EvidenceFit.Desktop`, `AppMode.Local`) runs the same controllers, services and Core engines in its own process, on `127.0.0.1` at a port the system picks, and shows the same React screens in a Photino window (WebView2 on Windows). Rejected: rewriting the screens against a message bridge (two code paths for every feature) and running a separate local server process (more to install and to stop).
2. **Stores behind interfaces.** `Stores/StoreInterfaces.cs` defines one interface per store. `Mongo*Store` serves the website; `Stores/Local/Local*Store` serves the app. Nothing else changed: services and controllers ask for interfaces.
3. **Personal data is one JSON file** (`Documents\EvidenceFit\evidencefit-data.json` by default), not a database. One person's data is small, a file is readable and is its own backup format, and there is no database engine to ship or upgrade. Safety: every change is written at once to a temporary file that then replaces the real one (never half a file); a copy is kept in `backups\` once a day for 14 days; a file that cannot be read is set aside, never overwritten, and the newest readable backup is loaded. SQLite was the alternative; it is worth revisiting only if data grows past what loads in memory comfortably.
4. **No accounts; a per-launch secret instead.** The window gets a random secret once, in its first address, and keeps it in an HttpOnly, SameSite=Strict cookie. Every `/api` call without it gets 401, so other programs on the computer and web pages that try `127.0.0.1` get nothing. Requests whose Host is not `127.0.0.1`/`localhost` are refused (DNS rebinding). Account, sign-in and developer endpoints do not exist in local mode (`[ServerOnly]`); `LocalAccountController` takes `api/account` with "who am I", backup, restore and data location.
5. **Evidence ships with each release.** `scripts/export-evidence.ps1` writes `evidence.json` (sources, non-retired claims, developer rules, exercises; never personal data) from MongoDB, and the app reads it read-only. Without the file the app uses the seed evidence compiled into it. New topics reach users with app updates; no server is needed by users.
6. **Retraction checks still run on the device.** The same `SourceVerificationWorker` calls PubMed (free) when the last check is more than a day old, so restarting the app does not repeat it. Results go to `evidence-state.json`, separate from the shipped evidence, so a new release can correct a source without losing the device's latest checks. Without internet, the last known status is kept (as on the server).
7. **Links open in the person's browser.** The window is not a browser (no address bar or back button), so links meant for a new tab go to `POST /api/shell/open`, which accepts only http and https addresses.
8. **Restore accepts website exports**, so people can move from the website to the app (this is also the route for the "Valerie" profile, if the owner wants it).
9. **Open-source licences ship in every build** (`licenses/`, `licenses/README.md`), shown on the "Open-source licences" screen, kept in step by `LicenseInventoryTests`. This meets the four Apache 2.0 duties the owner listed; none of the Apache projects used has a NOTICE file (checked 2026-12-17).

**Consequences.** `scripts/publish-desktop.ps1` makes a self-contained folder (about 114 MB; includes .NET, so users install nothing; Windows 10 and 11 already have WebView2). It is not signed, so Windows SmartScreen will warn on first run; code signing costs money and is the owner's decision. The app still carries the MongoDB driver (shared code with the website), unused for storage; splitting it out would shrink the app and its licence list. macOS and Linux need the same project built on those systems and are not yet tested.

## ADR-021: macOS and Linux builds, made on Windows and run on GitHub's machines

**Context.** Photino hosts every desktop (ADR-020). The owner has a Windows PC only: no Mac, no Linux PC, and WSL (which Docker needs for Linux containers) is not installed.

**Decisions.**
1. **Build everything on Windows.** `dotnet publish -r linux-x64 | osx-arm64 | osx-x64 --self-contained` works from Windows, and the .NET tools give the Mac programs the free ad-hoc signature Apple Silicon requires (checked: the app, the .NET runtime and Photino's arm64 library are signed). `scripts/publish-desktop.ps1` builds and packs all four platforms in one run.
2. **Pack with a C# script that keeps permissions.** macOS and Linux only start files marked executable, a mark Windows does not have. `scripts/package-desktop.cs` (a .NET 10 file-based program, run with `dotnet run`) writes tar.gz archives with mode 0755 on the native programs, and builds the macOS bundle (`EvidenceFit.app`: `Info.plist`, the program in `Contents/MacOS`, the icon in `Contents/Resources`). The plist allows plain http only to local addresses (`NSAllowsLocalNetworking`), which the window needs for `http://127.0.0.1`.
3. **Run them on GitHub's machines.** The CI job `desktop` builds each platform on its own system (Windows, Ubuntu 24.04, macOS 15 on Apple Silicon and on Intel), then `scripts/smoke-test-desktop.ps1` unpacks the package as a user would, starts the real app (under a virtual screen on Linux), and checks that it stays running, serves the screens and licences, and refuses data without the launch secret. The repository is private (owner's decision, 2026-12-17). Public repositories run free; on private ones macOS minutes use the free allowance ten times faster, and the default $0 limit stops runs instead of charging.
4. **Minimum systems follow .NET 10's support list** (checked 2026-12-17): macOS 15 or newer; Ubuntu 22.04+, Debian 13, Fedora 43+. Linux also needs WebKitGTK 4.1, GTK 3 and libnotify (read from Photino's library); `README-LINUX.txt` in the package gives the install command.
5. **Data lives in Documents/EvidenceFit everywhere.** On Linux, .NET reports the home folder as "Documents", so the app uses `~/Documents` when it exists.

**Not done, and why.**
- **First real run, 2026-12-17:** the smoke test passed on all four (Windows, Ubuntu 24.04, macOS 15 Intel, macOS 15 Apple Silicon). Apple Silicon machines are sometimes unavailable on GitHub; such a job fails with "not acquired" and only needs re-running. Nobody has yet clicked through the app on a Mac or Linux screen; the smoke test checks start-up, the window staying open, and the server.
- **No notarization.** Without it, macOS 15 blocks the first launch until the user clicks "Open Anyway" in System Settings > Privacy & Security (`README-MAC.txt` explains). Notarization needs the paid Apple Developer Program: the owner's decision and purchase.
- **No Linux installer formats** (AppImage, .deb, Flatpak). The tar.gz plus `add-to-menu.sh` works on any distribution; a format can be added if users ask.

## ADR-022: No sign-in anywhere; the server becomes the developer's workbench

**Status.** Supersedes ADR-011. Owner's decision, 2026-12-17: remove website sign-in now that personal data lives on the device (ADR-020).

**Context.** The website had accounts (email and password) for two reasons: to keep each person's data apart on a shared server, and to decide who may edit the evidence. With the installed app, people's data is on their own device, so the first reason is gone. The website was never published; its only user is the developer.

**Decisions.**
1. **The API project (EvidenceFit.Api) is now the developer's evidence workbench**, run from Visual Studio on the developer's PC. It has the Developer page plus the full app for trying changes. There is no public website: people use the installed app.
2. **No accounts, passwords or sign-in.** ASP.NET Core Identity, the `users` collection, the account endpoints (register, login, logout, change password, export, delete account), lockout and the sign-in rate limits are removed. Both hosts act as the device's owner (`LocalOwner.Id`).
3. **Who may call the API** (`Api/Access/AccessSetup.cs`), with default deny kept:
   - Both hosts: connections from this computer only, addressed to `localhost` or `127.0.0.1` (blocks other computers and DNS rebinding).
   - Installed app: unchanged per-launch secret (ADR-020).
   - Workbench: the browser's own report of where a request comes from (the `Sec-Fetch-Site` header, supported by all current browsers). Its own pages (`same-origin`) and typed addresses (`none`) get in; any other web site (`cross-site`) and other web apps on localhost (`same-site`) get 401, so a page on the internet cannot read or change anything. Programs that are not browsers send no such header and get in: they could open MongoDB and the data folder directly anyway. This replaces a sign-in the developer would otherwise type on every run.
4. **Personal data never goes into MongoDB.** The developer's own test profiles go to a data file, exactly like the installed app's, in `Documents/EvidenceFit-Developer` (setting `Local:FolderName`), apart from the developer's real installed-app data in `Documents/EvidenceFit`. A person's own whitelist and blacklist live in that file too (`DeveloperEvidenceStore`). MongoDB keeps only the evidence: sources, claims, revisions, developer rules, exercises. So backup, restore and deleting a profile work the same everywhere, and one storage path is tested instead of two.
5. **"Your data" is the only data page** in both hosts: where the data is, save a backup, restore, delete a profile. Restore still accepts a "Download my data" file from the former website accounts.

**Consequences.**
- About 600 lines removed (Identity, account controller, MongoDB personal-data stores and their indexes). ADR-014's export and account deletion are replaced by backup and profile deletion.
- **Old data in MongoDB is left untouched**: the `users`, `profiles`, `plans`, `workouts`, `bodyweight` and `adjustments` collections of an existing database are no longer read or written. They hold test data and the ownerless "Valerie" profile; moving or deleting them is the owner's decision.
- The Developer page records `developer` as who changed a claim, instead of an email.
- A future public website, or syncing between devices, would need accounts again: this ADR and ADR-011 together give the history.

## ADR-023: EvidenceFit is licensed under the Apache License 2.0

**Status.** Owner's decision, 2026-12-17.

**Context.** The code had no licence, which by default means all rights reserved. Every third-party part the app ships (Photino, the MongoDB driver, .NET, React and the rest; `licenses/index.json`) permits any licence for EvidenceFit. The options weighed were Apache 2.0, MIT, all rights reserved and GPL 3.0 (which conflicts with Apple's App Store terms, a problem for the later iPhone app).

**Decision.** Apache License 2.0, copyright holder **JPrezioso29**.
- `LICENSE` (the unchanged licence text) and `NOTICE` (name, copyright, where the third-party notices are) at the repository root.
- The app ships both: `licenses/Apache-2.0.txt` and `licenses/NOTICE.txt`, shown at the top of the licences screen (`app` in `licenses/index.json`). A test keeps the copies identical to the root files.
- The copyright is also in the Windows program's file details (`Copyright` in EvidenceFit.Desktop.csproj), the macOS app's Info.plist and the client's package.json.
- No per-file licence headers: Apache 2.0 does not require them, and the root files cover the whole repository.

**Consequences.** Anyone the code is shared with may use, change and sell it, provided they keep the notices, state their changes and include the NOTICE file; they also receive a patent licence from contributors. The repository stays private; this applies once the code or the app is shared. The evidence summaries are written by an AI from PubMed abstracts (ADR-019) and are covered by the same licence; the papers themselves are only cited, never copied.

## ADR-024: The Android app: MAUI HybridWebView calling the shared logic directly

**Status.** Accepted 2026-12-18; groundwork done then. The app was built on 2026-12-22 (ADR-027).

**Context.** The Windows, macOS and Linux apps run the ASP.NET Core API inside the app and show the React screens in a Photino window (ADR-020). ASP.NET Core does not run on Android, so the phone app cannot host the API the same way.

**Decisions.**
1. **Shared library.** The plan, workout and guidance services and the PubMed checks moved from the API project into `src/EvidenceFit.App`, which has no web-server dependency. The API's controllers call it as before; the Android app will call it directly.
2. **One request function, two routes.** `client/src/api/client.ts` `send()` uses fetch in a browser and in the desktop app, and `window.HybridWebView.InvokeDotNet('Request', [method, path, body])` inside the Android app. Every screen stays the same; the C# side answers with the same status codes and JSON (`client.test.ts` covers both routes).
3. **Next steps** (with the tools installed): a MAUI Android project (`src/EvidenceFit.Android`) with a HybridWebView showing the built React screens; a C# `Request` router that maps the same paths to the shared services and the local data file (in the app's private storage); a test that every path the client uses has a route; backup and restore through Android's share sheet and file picker; the licences screen extended with the MAUI and AndroidX components; an Android build in CI.
4. **Distribution.** An APK installed directly (sideloading): free. The Play Store has a one-time fee and is not used.
5. **Tools.** The owner installs the free MAUI workload, Android SDK and Java through Visual Studio Installer and accepts the Android SDK licence there. Testing is on an emulator on the development PC and on the owner's phone.

**Consequences.** The MongoDB driver still comes along with the Infrastructure library; it is unused on the phone. Splitting it out is possible later if the app's size matters.

## ADR-025: Everything the person changes is saved to the data file as they change it

**Status.** Accepted, 2026-12-18 (owner's request: data should stay from one session to the next without a manual backup).

**Context.** Profiles, plans, workouts, bodyweight, plan changes and source rules were already written to the data file on every change (ADR-020). Three things were not: the active profile, the theme and the plate calculator's bar weight lived in the window's localStorage, and the sets typed on the workout screen lived only in the page until Save. The installed app's window gets a new address (a new port) at every start, and localStorage belongs to an address, so the first three were forgotten each time; closing the app mid-workout lost the typed sets.

**Decision.**
- The data file gains `settings` (active profile, theme, bar weight per unit system) and `workoutDrafts` (at most one per profile). Both are in every backup and come back with a restore. Older files without them load with the defaults.
- `GET`/`PATCH /api/account/settings`: a change sends only the fields that change; the server checks them (theme name, bar 1-100 kg or 1-225 lb, an unknown profile id is not kept) and saves at once.
- `GET`/`PUT`/`DELETE /api/profiles/{id}/workouts/draft`: the workout screen sends its rows 0.4 s after the last change and when the page is left. Opening the screen for the same day puts them back with a note and a "Clear them" button. Saving the workout removes the draft in the same request, so it cannot come back; the screen first waits for any draft still on its way.
- A draft is not history. Values are stored as typed (text, display units) and never used for load progression until Save turns them into a workout.
- localStorage keeps only a copy of the theme, to paint the first frame in the right colours before the settings arrive.

**Consequences.** Nothing a person enters needs a manual backup to survive a restart; the daily automatic copies (ADR-020) still protect against a damaged file, and the manual backup remains for moving to another computer. Deleting a profile also removes its draft and, if it was the active profile, forgets it.

## ADR-026: Releases are published by GitHub from a version tag, after an evidence gate and an upgrade test

**Status.** Accepted, 2026-12-18 (owner's request: add a release workflow).

**Context.** CI already built and started all four desktop packages on every push, but kept them for 14 days
only, with "ci" in their names. Nothing turned a version into permanent downloads, nothing checked the evidence a
release ships, and nothing proved that a new release opens the data file an old one wrote. With no human review
of the research (ADR-019), the checks are the only thing between the evidence and a release.

**Decision.**
- `release.yml` runs on a tag `v1.2.3` (or `v1.2.3-label`, published as a pre-release). In order: the tag must equal
  `<Version>` in EvidenceFit.Desktop.csproj (`scripts/release-version.sh`); CHANGELOG.md must have notes for it
  (`scripts/release-notes.sh`), which become the release notes; the evidence gate (`scripts/check-evidence.cs`)
  must pass; then ci.yml runs in full as a called workflow, with the version in the package names. Only then
  does a separate job, the only one allowed to write, publish a GitHub Release with the packages and
  `SHA256SUMS.txt`.
- The evidence gate fails when any claim the app uses would be withheld at run time (no trusted citation, a
  retracted or flagged paper) or cites a source missing from the bundle. Withholding is safe for users (no answer
  rather than a wrong one), but a release should not ship that way unnoticed.
- `tests/EvidenceFit.Api.Tests/DataFiles/` keeps a data file as each release wrote it; the app is started on
  each and must show everything in it and save changes in the current format.
- The data file refuses to open a file with a newer format (a newer app's file), leaves it unchanged, and every
  screen says to install the newer version (HTTP 409). An older file is copied to `backups/` before it is
  upgraded. Saving always writes the current format number.
- Downloads stay on GitHub Releases (free). Code signing stays out of scope (owner's decision); the notes explain
  the first-run warning.

**Consequences.** A release is one tag away and cannot skip a check. The repository was made public on 2026-12-18
(owner's decision, as a portfolio piece), so every release is downloadable by anyone and the Actions minutes for
CI and releases are free. Android is not covered yet (ADR-024).

## ADR-027: The Android app is built: one router answers like the API, and tests prove it

**Status.** Accepted, 2026-12-22 (owner's go-ahead after installing the MAUI workload, Android SDK and Java).

**Context.** ADR-024 planned the Android app: the same React screens in a MAUI HybridWebView, calling C# through the
bridge instead of an HTTP API. Building it raised five questions: where the routing lives and how to keep it in
step with the desktop API; how backup and restore work without downloads or file inputs; which open-source
licences the phone app must show; how to sign the .apk; and how much of .NET to ship.

**Decision.**
- **The controllers' logic moved into shared services** (`EvidenceFit.App/Services`: `ProfileService`,
  `DataService`, `EvidenceService`, next to the plan, workout and guidance services). The desktop controllers are
  now one-line calls. The request types moved too (`EvidenceFit.App/Contracts/Inputs.cs`).
- **`AppRequestRouter` (`EvidenceFit.App/Bridge`) is the phone's API.** It lists each route next to the service
  call the matching controller makes, and copies the controllers' behaviour around it: attribute validation first
  (400), then the profile check (404), and the same mapping of errors to problem responses. It lives in the
  shared library, not the Android project, so the ordinary test suite runs it.
- **Tests compare the two apps.** `RequestRouterTests` sends every request of a training week (profile, plan,
  workouts, guidance, evidence, settings) to the desktop API and to the router, and requires the same status
  codes and the same JSON fields; refusals are compared the same way. Another test reads `client.ts` and fails if
  any path the screens call has no route on the phone.
- **Backup and restore use Android's own screens.** A web view cannot download or upload files, so on the phone
  "Save a backup" opens the share sheet (Files, Drive, email...) and "Restore" opens the file picker
  (`JsBridge.cs`). The "Your data" page says that uninstalling the app deletes its data. Android's own device backup
  is left on, so the data file can also follow the person to a new phone at no cost.
- **Licences: the phone has its own list** (`licenses/android/index.json`): .NET for Android, .NET MAUI, the
  AndroidX, Material, Kotlin, Gson, Glide and Tink libraries and their annotations, as bundled by MAUI 11. The
  texts are copied unchanged from the packages into the shared `licenses/texts/`. The licence screen shows a
  text inside the page on the phone, since there are no tabs. `LicenseInventoryTests` checks both lists.
- **Build settings.** .NET 11 for the Android project (the installed Android workload), while the shared code
  stays on .NET 10. 64-bit only (arm64 for phones, x64 for the PC emulator), since the 32-bit types are only on old
  phones. The release .apk is about 100 MB, most of it the app's .NET code compiled once for each of the two
  types. No trimming, because the bridge and the shared code use reflection-based JSON; a trimmed (smaller)
  build is a possible later improvement once tested. When the checkout's folder
  path is long, build output goes to `%TEMP%\EvidenceFit-android` (Android's resource tool fails on long paths).
- **The Android project is not in `EvidenceFit.slnx`.** The solution, and the main CI job, keep building on any
  PC without the Android tools. A separate CI job builds the .apk and keeps it for 14 days.
- **Signing: not yet decided.** Without a key of our own, each build is signed with a debug key made on the
  machine that built it. That installs fine, but Android only accepts an update signed with the same key as the
  installed app. So the .apk is not added to GitHub Releases yet (docs/ANDROID.md, "Signing").
- **Safe area.** Since .NET 10 a MAUI page on Android is drawn under the status bar. The page keeps the screens
  clear of the system bars and the keyboard (`SafeAreaEdges.All` in `MainPage.cs`); without it the clock sat on
  top of the header on the Android 16 emulator.
- **Confirm questions.** The screens ask with `window.confirm`. An Android web view without a dialog handler shows
  nothing and answers "Cancel", so `PageDialogs.cs` shows them as Android dialogs, for every screen at once.

**Consequences.** The Android app runs every screen the desktop app has, except the developer page, offline,
with the same evidence guarantees, because it runs the same code. A change to what an endpoint does goes in its
service, which both apps call; a new endpoint needs a line in the router too, and a test fails until it has one.
Releasing the .apk waits on the signing decision.

