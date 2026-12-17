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

3. Create an account on the sign-in page, then create a profile, generate a plan, and log a workout.

On first start the API creates indexes and seeds 44 exercises, 24 PubMed-verified sources and 28 reviewed claims. It then re-checks every source against PubMed in the background, and again every day (this is how retracted papers are caught), and looks for newer reviews of each claim's topic. No human reviews the research: claims citing retracted papers are withheld automatically, and advice lists newer reviews on its topic for users to read. Every page says the evidence summaries were written by an AI. See docs/EVIDENCE-POLICY.md. Seeding only inserts what is missing, so new seed evidence also reaches an existing database.

## Desktop app (Windows, macOS, Linux)

The installed app keeps everything on the computer: no account, no server. It runs the same screens and advice
logic as the website, with the evidence built in (docs/DECISIONS.md, ADR-020).

- **Run it from Visual Studio:** build the React app once (`npm run build` in `src/evidencefit.client`), then set
  `EvidenceFit.Desktop` as the startup project and press F5.
- **Make copies to share:** `.\scripts\publish-desktop.ps1` exports the evidence from MongoDB and builds every
  platform on this PC into `artifacts\desktop`: a zip for Windows and tar.gz files for Linux and for Apple Silicon
  and Intel Macs, each with .NET included. Add `-SkipExport` to use the evidence compiled into the app, or
  `-Runtime win-x64` for one platform. The Mac and Linux packages carry a README with first-run steps.
- **Testing on Mac and Linux:** the CI job `desktop` runs each package on GitHub's machines
  (`scripts/smoke-test-desktop.ps1`, ADR-021). The same script checks a package here:
  `.\scripts\smoke-test-desktop.ps1 -Package <file>`.
- **Where the data is:** `Documents\EvidenceFit\evidencefit-data.json`, with daily copies in `backups\`. The
  "Your data" page shows the location and offers backup and restore. For testing, pass
  `--Local:DataDirectory=<folder>` to keep test data elsewhere.
- **Debugging the screens:** set the environment variable `EVIDENCEFIT_DEVTOOLS=1` to get right-click "Inspect".

## Developer page

`/admin` in the app (the "Developer" link) manages the evidence base: import papers from PubMed, verify sources, whitelist or blacklist globally, write and approve claims, and read user notes. Only accounts with the Admin role see it. The role goes to the emails listed in `Admin:Emails`. In development that is `admin@evidencefit.test` (from `appsettings.Development.json`): create an account with that email on the sign-in page and it becomes a developer. For anything else, list real emails outside source control, for example:

```powershell
dotnet user-secrets set "Admin:Emails:0" "you@example.com" --project src/EvidenceFit.Api
```

## Accounts

Everyone signs in with an email and a password (at least 10 characters). Each account sees only its own profiles. There is no password reset by email yet (the app sends no email). Click your email in the top bar to change your password, download all your data as JSON, delete a profile, or delete your account. See `docs/DECISIONS.md`, ADR-011, for how sign-in works and why.

## Tests

```powershell
dotnet test
```

```powershell
cd src/evidencefit.client; npm test
```

There are two C# test projects:

- `tests/EvidenceFit.Core.Tests`: the trust rules, the evidence gate, retraction handling, plan generation, progression, stall detection, chart data, nutrition and the seed data's integrity. No database needed.
- `tests/EvidenceFit.Api.Tests`: the whole API in memory against a real MongoDB: sign-in, one account never reaching another's data, admin access, lockout, export, deletion leaving nothing behind, retractions and seeding. Each run uses its own throwaway database (`evidencefit_test_<random>`) and drops it afterwards, so your data is never touched. It uses MongoDB on `localhost:27017`, or the address in the `EVIDENCEFIT_TEST_MONGO` environment variable. Without MongoDB, skip these tests:

```powershell
dotnet test --filter "Category!=Database"
```

## Automated builds

`.github/workflows/ci.yml` builds and tests everything (client type check and tests, the .NET build with warnings as errors, both test projects against a MongoDB container, and a check for known-vulnerable packages) on every push and pull request. It runs once the project is in a GitHub repository. It is free for public repositories; for private ones, a free plan includes a monthly allowance and GitHub's default $0 spending limit stops runs instead of charging.

## Documentation

| Document | What it covers |
|---|---|
| [docs/WALKTHROUGH.md](docs/WALKTHROUGH.md) | Guided code tour in reading order. Start here when onboarding someone. |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Projects, layers, request flow, data model, API endpoints. |
| [docs/DECISIONS.md](docs/DECISIONS.md) | Architecture decision records: why each major choice was made. |
| [docs/EVIDENCE-POLICY.md](docs/EVIDENCE-POLICY.md) | Trust rules, how to add evidence, and claims whose numbers need review. |

## Repository layout

```
EvidenceFit.slnx                 Visual Studio solution
docker-compose.yml               Local MongoDB
src/EvidenceFit.Core/            Domain model and pure logic (no I/O): evidence gate, plan, progression, nutrition
src/EvidenceFit.Infrastructure/  MongoDB, PubMed client, seed data
src/EvidenceFit.Api/             ASP.NET Core Web API: controllers, services, EvidenceFitApp.cs (shared startup)
src/EvidenceFit.Desktop/         Windows desktop app: Photino window around the API in local mode
src/evidencefit.client/          React + TypeScript UI (Visual Studio .esproj)
tests/EvidenceFit.Core.Tests/    xUnit tests (including on-device storage and the licence inventory)
tests/EvidenceFit.Api.Tests/     API tests against MongoDB, and local-mode tests (no database)
licenses/                        Open-source licence texts shipped with every build (see its README)
scripts/                         export-evidence.ps1, publish-desktop.ps1, package-desktop.cs, smoke-test-desktop.ps1
docs/                            Developer documentation
```
