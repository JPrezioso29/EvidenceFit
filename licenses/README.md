# Open-source licences

EvidenceFit ships with other people's open-source software. This folder is how the app keeps their licence
terms (docs/DECISIONS.md, ADR-020). It is copied next to the program in every build of the desktop app and the
website, and the app's "Open-source licences" screen (`/licenses`) shows it to users.

| File | What it is |
|---|---|
| `Apache-2.0.txt` | The full Apache License 2.0 text (from apache.org). Several components below use it. |
| `texts/` | Each component's own licence file, copied unchanged from its source repository or package. |
| `index.json` | The list the desktop app's licences screen reads: component, version, licence, copyright line, where it came from, which files. |
| `android/index.json` | The same for the Android app, which bundles .NET MAUI and AndroidX instead of Photino (ADR-027). |

## The four Apache 2.0 duties, and how each is met

1. **Include the licence.** `Apache-2.0.txt` and each Apache project's own `LICENSE` are in this folder, which
   ships with every build.
2. **Preserve notices.** The licence files are copied byte for byte (never retyped), and `index.json` repeats each
   project's copyright line so the screen shows it.
3. **State changes.** EvidenceFit does not modify any of these projects: it uses their published packages as
   they are. If that ever changes, the changed files must carry a notice saying so, and `index.json`'s entry must
   say what was changed.
4. **Include the NOTICE file.** Checked 2026-12-17: none of the Apache 2.0 projects used (Photino.NET,
   Photino.Native, MongoDB C# Driver, DnsClient.NET) publishes a NOTICE file. The third-party notice files that
   MongoDB and DnsClient do publish are included anyway, as are Microsoft's WebView2 and .NET notices.
   **Android app (2026-12-22):** none of its packages contains a NOTICE file. Whether the source repositories of
   its Apache 2.0 projects (AndroidX, Material Components, Kotlin, kotlinx, Gson, Tink, Error Prone, JSpecify,
   JetBrains annotations) publish one is **not yet checked**; do that before the first Android release.

## When a dependency is added or updated

The test `LicenseInventoryTests` fails when `index.json` and `texts/` disagree, but it cannot know about a new
package. So, whenever a NuGet or npm package that ends up in the app is added or upgraded:

1. List what the desktop app bundles: `dotnet list src/EvidenceFit.Desktop package --include-transitive`, and the
   non-dev packages in `src/evidencefit.client/package-lock.json`. For the Android app:
   `dotnet list src/EvidenceFit.Android package --include-transitive` (its Android libraries come as Microsoft
   binding packages; each package's `THIRD-PARTY-NOTICES.txt` holds the bundled library's own licence).
2. For each new one, copy its licence file (and NOTICE file, if its repository has one) into `texts/` unchanged.
3. Add or update its entry in `index.json` (desktop) or `android/index.json` (Android), including the version.

## EvidenceFit's own licence

EvidenceFit is licensed under the Apache License 2.0, copyright 2026 JPrezioso29 (owner's decision, ADR-023):
`LICENSE` and `NOTICE` at the repository root. `NOTICE.txt` here is a copy that ships with the app, and the
`app` entry in `index.json` puts it at the top of the licences screen. A test checks the copies match.
