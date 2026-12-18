# Releasing EvidenceFit

A release is published by pushing a version tag. GitHub then checks everything and publishes the downloads
(`.github/workflows/release.yml`, ADR-026). Nothing is built or uploaded from the developer's PC.

## Steps

1. **Evidence (optional but usual).** To ship the evidence from your workbench (sources and claims added since
   the last release), run `.\scripts\export-evidence.ps1`. It writes `src/EvidenceFit.Desktop/evidence.json`;
   commit it. Without that file, the release ships the seed evidence compiled into the app.
   Check it first with `dotnet run scripts/check-evidence.cs -- src/EvidenceFit.Desktop/evidence.json`.
2. **Version.** Set `<Version>` in `src/EvidenceFit.Desktop/EvidenceFit.Desktop.csproj` (for example `0.2.0`,
   or `0.2.0-beta.1` for a pre-release).
3. **Notes.** In `CHANGELOG.md`, add a `## 0.2.0` section at the top: what changed, for the people who use the
   app. Mention any change to the data file and anything users must do.
4. **Data format.** If this release changes the data file's format, raise `PersonalData.CurrentFormat`, add the
   upgrade, and add a data file written by the previous release to `tests/EvidenceFit.Api.Tests/DataFiles/`
   (and to `DataFileUpgradeTests.Releases`).
5. **Commit, push and wait for CI to pass** on `main`.
6. **Tag and push the tag:**

   ```powershell
   git tag v0.2.0
   git push origin v0.2.0
   ```

7. **Watch the "Release" run** on GitHub's Actions tab. When it finishes, the release is on the Releases page
   with the four packages, `SHA256SUMS.txt` and your notes. A tag with a `-` (such as `v0.2.0-beta.1`) is
   published as a pre-release.

## What the release run checks, in order

| Step | Fails when |
|---|---|
| Tag and version | the tag is not `v1.2.3` or `v1.2.3-label`, or differs from `<Version>` |
| Notes | `CHANGELOG.md` has no section for the version, or it is empty |
| Evidence gate (`scripts/check-evidence.cs`) | a claim the app uses would be withheld (no trusted citation, a retracted or flagged paper) or cites a source that is not in the bundle |
| All tests (ci.yml) | any client, unit, API or data-file upgrade test fails, or a package has a known vulnerability |
| Desktop builds (ci.yml) | any of Windows, Linux, Apple Silicon Mac or Intel Mac fails to build or to start |
| Publish | only runs when all of the above passed |

## If something goes wrong

- **A check failed:** nothing was published. Fix it, then move the tag to the fixed commit:
  `git tag -d v0.2.0`, `git push origin :refs/tags/v0.2.0`, then tag and push again.
- **A published release is bad:** publish a fixed version with a new number. Mark the bad one as a
  pre-release or delete it on the Releases page; earlier releases stay available for anyone who needs to go back.

## Notes

- **Who can download:** the repository is public (since 2026-12-18, as a portfolio piece), so anyone can see
  the code and download every release from the Releases page. Treat each release, its notes and the changelog
  as public writing.
- **Cost:** none. GitHub Actions is free for public repositories, the macOS builds included.
- **Signing:** the packages are not code-signed; the notes for 0.1.0 tell people how to open them.
- **Android:** not part of this workflow yet (ADR-024).
