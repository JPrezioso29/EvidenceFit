# EvidenceFit

A workout planning and tracking app for building muscle. It generates a training plan, adjusts each workout from what you log (weight, reps and difficulty of every set), gives nutrition and recovery targets, and lets you request changes to your plan.

Its defining rule: **every recommendation cites the trusted, peer-reviewed sources behind it, and where no trusted source supports a recommendation, the app says "no answer" instead of guessing.** Users and the developer can whitelist or blacklist sources, journals, web domains or whole study types, and advice changes immediately.

Stack: C# / ASP.NET Core (.NET 10), MongoDB, React + TypeScript (Vite), in a Visual Studio solution. Everything used is free; no paid APIs or services.

## Quick start

Prerequisites (all free): Visual Studio 2026 (or the .NET 10 SDK), and MongoDB, either via Docker Desktop or MongoDB Community Server. Node.js 20.19+ is optional on Windows: Visual Studio ships a copy, and `src/evidencefit.client/dev.cmd` uses it when Node.js is not on PATH. On macOS or Linux, or to run `npm` commands yourself, install Node.js LTS.

1. Start MongoDB:

   ```powershell
   docker compose up -d
   ```

   Or install MongoDB Community Server and run it on `localhost:27017`. The connection string is `Mongo:ConnectionString` in `src/EvidenceFit.Api/appsettings.json`.

2. Open `EvidenceFit.slnx` in Visual Studio, set **EvidenceFit.Api** as the startup project, and press **F5**. The API starts on http://localhost:5080, the SPA proxy starts Vite on http://localhost:5173 (through `dev.cmd` on Windows), and the browser opens the app. Building the solution in Visual Studio installs the client's npm packages.

   From a terminal instead (needs Node.js on PATH):

   ```powershell
   cd src/evidencefit.client; npm install; cd ../..
   dotnet run --project src/EvidenceFit.Api --launch-profile http
   ```

3. The app opens straight away: there is no sign-in (ADR-022). Create a profile, generate a plan, and log a workout. This run is the developer's workbench: test profiles are saved to `Documents\EvidenceFit-Developer`, the evidence to MongoDB.

On first start the API creates indexes and seeds 44 exercises, 29 PubMed-verified sources and 31 claims, written and checked against PubMed abstracts by an AI (ADR-019). It then re-checks every source against PubMed in the background, and again every day (this is how retracted papers are caught), and looks for newer reviews of each claim's topic. No human reviews the research: claims citing retracted papers are withheld automatically, and advice lists newer reviews on its topic for users to read. Every page says the evidence summaries were written by an AI. See docs/EVIDENCE-POLICY.md. Seeding only inserts what is missing, so new seed evidence also reaches an existing database.

## Desktop app (Windows, macOS, Linux)

The installed app keeps everything on the computer: no account, no server. It runs the same screens and advice
logic as the developer's workbench, with the evidence built in (docs/DECISIONS.md, ADR-020).

- **Run it from Visual Studio:** build the React app once (`npm run build` in `src/evidencefit.client`), then set
  `EvidenceFit.Desktop` as the startup project and press F5.
- **Make copies to share:** `.\scripts\publish-desktop.ps1` exports the evidence from MongoDB and builds every
  platform on this PC into `artifacts\desktop`: a zip for Windows and tar.gz files for Linux and for Apple Silicon
  and Intel Macs, each with .NET included. Add `-SkipExport` to use the evidence compiled into the app, or
  `-Runtime win-x64` for one platform. The Mac and Linux packages carry a README with first-run steps.
- **Publish a release:** push a version tag (`v0.2.0`). GitHub checks the version, the changelog, the evidence
  and every test, builds all four packages and publishes them with checksums. Steps: docs/RELEASING.md.
- **Testing on Mac and Linux:** the CI job `desktop` runs each package on GitHub's machines
  (`scripts/smoke-test-desktop.ps1`, ADR-021). The same script checks a package here:
  `.\scripts\smoke-test-desktop.ps1 -Package <file>`.
- **Where the data is:** `Documents\EvidenceFit\evidencefit-data.json`, with daily copies in `backups\`. The
  "Your data" page shows the location and offers backup and restore. For testing, pass
  `--Local:DataDirectory=<folder>` to keep test data elsewhere.
- **Debugging the screens:** set the environment variable `EVIDENCEFIT_DEVTOOLS=1` to get right-click "Inspect".

## Developer page

`/admin` in the workbench (the "Developer" link) manages the evidence base: import papers from PubMed, verify sources, whitelist or blacklist globally, write and approve claims, and read the notes from your test profiles. It exists only in the workbench, never in the installed app.

## No accounts

There is no sign-in anywhere (ADR-022). The workbench answers only this computer and only its own browser pages: requests from other web sites are refused using the browser's `Sec-Fetch-Site` header. The installed app answers only its own window (a secret per launch). "Your data" in the top bar shows where the data file is, saves a backup, restores one, and deletes a profile.

## Tests

```powershell
dotnet test
```

```powershell
cd src/evidencefit.client; npm test
```

There are two C# test projects:

- `tests/EvidenceFit.Core.Tests`: the trust rules, the evidence gate, retraction handling, plan generation, progression, stall detection, chart data, nutrition and the seed data's integrity. No database needed.
- `tests/EvidenceFit.Api.Tests`: the whole API in memory. The workbench against a real MongoDB: other web sites refused, no sign-in endpoints, personal data kept out of MongoDB, deletion leaving nothing behind, retractions, seeding and the approval record. The installed app's host (no database): the launch secret, backup and restore. Each run uses its own throwaway database (`evidencefit_test_<random>`) and drops it afterwards, so your data is never touched. It uses MongoDB on `localhost:27017`, or the address in the `EVIDENCEFIT_TEST_MONGO` environment variable. Without MongoDB, skip these tests:

```powershell
dotnet test --filter "Category!=Database"
```

## Automated builds

`.github/workflows/ci.yml` builds and tests everything (client type check and tests, the .NET build with warnings as errors, both test projects against a MongoDB container, and a check for known-vulnerable packages) on every push and pull request, then builds the desktop app on Windows, macOS and Linux and the Android app. It runs once the project is in a GitHub repository. It is free for public repositories; for private ones, a free plan includes a monthly allowance and GitHub's default $0 spending limit stops runs instead of charging.

## Documentation

| Document | What it covers |
|---|---|
| [docs/WALKTHROUGH.md](docs/WALKTHROUGH.md) | Guided code tour in reading order. Start here when onboarding someone. |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Projects, layers, request flow, data model, API endpoints. |
| [docs/DECISIONS.md](docs/DECISIONS.md) | Architecture decision records: why each major choice was made. |
| [docs/EVIDENCE-POLICY.md](docs/EVIDENCE-POLICY.md) | Trust rules, how to add evidence, and claims whose numbers need review. |
| [docs/ANDROID.md](docs/ANDROID.md) | The Android app: how it works, building, installing, signing. |

## Repository layout

```
EvidenceFit.slnx                 Visual Studio solution
docker-compose.yml               Local MongoDB
src/EvidenceFit.Core/            Domain model and pure logic (no I/O): evidence gate, plan, progression, nutrition
src/EvidenceFit.Infrastructure/  MongoDB, PubMed client, seed data
src/EvidenceFit.App/             The app's logic without a web server (services, PubMed checks, the phone's router)
src/EvidenceFit.Api/             ASP.NET Core Web API: controllers, startup tasks, EvidenceFitApp.cs (shared startup)
src/EvidenceFit.Desktop/         Desktop app (Windows, macOS, Linux): Photino window around the API in local mode
src/EvidenceFit.Android/         Android app: MAUI HybridWebView showing the same screens (docs/ANDROID.md)
src/evidencefit.client/          React + TypeScript UI (Visual Studio .esproj)
tests/EvidenceFit.Core.Tests/    xUnit tests (including on-device storage and the licence inventory)
tests/EvidenceFit.Api.Tests/     API tests against MongoDB, and local-mode tests (no database)
licenses/                        Open-source licence texts shipped with every build (see its README)
scripts/                         export-evidence.ps1, publish-desktop.ps1, package-desktop.cs, smoke-test-desktop.ps1,
                                 check-evidence.cs, release-version.sh, release-notes.sh (release checks)
docs/                            Developer documentation
```

## Licence

EvidenceFit is licensed under the [Apache License 2.0](LICENSE), copyright 2026 JPrezioso29. See [NOTICE](NOTICE),
and `licenses/` for the open-source software it includes (ADR-023).
