# Roadmap: next project

Written 2026-12-16 so the next session can start without the earlier conversation.

## Decided

- **No human ever reviews research** (ADR-019). The app relies on its automatic checks and says so to users.
- **Personal data moves onto the user's device, with no user accounts.** The owner's long-term intention is an **installed phone and desktop app**, which can write real files and so keep workout history safe, unlike a web page, whose storage the browser can erase.
- The project rules still apply: C#, MongoDB and TypeScript; no purchases, subscriptions or any other cost.

## Next project: installed app with on-device data

Done looks like this:

1. The app installs on phones and desktop computers.
2. All personal data (profiles, plans, workouts, bodyweight, notes, personal source rules) is stored on the device, with backup to a file and restore from one. Users have no accounts.
3. The shared evidence (sources, claims, PubMed checks) stays in the developer's workbench (MongoDB); no sign-in anywhere (ADR-022).
4. Every guarantee in docs/EVIDENCE-POLICY.md still holds: citations on all advice, "no answer" without a trusted source, retraction withholding, and the AI-authorship disclosure.
5. Tests cover the new storage and backup paths, and the docs are updated.

### Leaning (2026-12-16)

- **Wrapper:** .NET MAUI for phones, showing the existing React screens in a HybridWebView, with the C# advice logic running on the device (offline, no paid hosting).
- **MongoDB's narrower role is accepted by the owner:** it stays on the developer side as the evidence store that the app's evidence is published from. Personal data goes in an on-device database.
- **Linux matters to the owner.** MAUI has no Linux support, so structure the work as one shared .NET library (advice logic, storage, backup) plus the React screens, with thin hosts around them: MAUI for phones, and a small cross-platform desktop host (for example Photino.NET, or Electron running the .NET library) for Linux, possibly for all desktops. **Decided: Photino.NET** for the desktop host (the owner notes it was last updated in March 2026, so it is still maintained). It hosts **all desktops (Windows, macOS and Linux)**, so MAUI handles phones only. Electron remains the fallback.
- **Licence: Apache 2.0** (free; confirmed by the owner). Every desktop build must:
  1. ship a copy of the Apache License 2.0 text;
  2. keep all copyright, patent, trademark and attribution notices from Photino's source;
  3. carry a prominent notice on any Photino file we modify, saying it was changed;
  4. include the attribution content of Photino's NOTICE file, if it has one.
  Build this into the packaging step (for example a `licenses/` folder in every installer and an "Open-source licences" screen in the app), and check it again for every other bundled library.

### Questions to settle first

- ~~Which wrapper~~ and ~~offline use~~: settled above (Photino for desktops, MAUI for phones, C# advice logic on the device, so advice works offline). This replaces done-criterion 3: the server is only needed by the developer, not by users.
- ~~How evidence reaches installed apps~~: built into each release (owner, 2026-12-17). A free static host for updates between releases remains possible later.
- ~~Build order~~: Windows desktop first (owner, 2026-12-17).
- **Cost check.** Building and installing for free is possible on Windows, macOS, Linux and Android (sideloading). Store distribution costs money: the Apple Developer Program has a yearly fee (needed for the App Store and for long-lived iPhone installs), and Google Play charges a one-time fee. Under the no-cost rule these need the owner's explicit decision and the owner's own purchase; Claude never makes it.
- ~~**Migration.**~~ Done 2026-12-17: the "Valerie" profile (a profile only, no plans or workouts) was copied into the installed app's data file on the owner's PC through the app's own restore code. The MongoDB original is untouched.

## Progress

- **2026-12-17: Windows desktop app built** (ADR-020): Photino window, on-device data file with daily backups, backup and restore (also of website exports), no accounts, evidence built into each release, on-device PubMed checks, open-source licences screen. Done-criteria 2, 4 and 5 are met for Windows; criterion 1 is met for Windows only.
- **2026-12-17: macOS and Linux builds** (ADR-021): built and packaged on Windows for Linux, Apple Silicon and Intel Macs, with a CI job that runs each on GitHub's machines. All four packages start and pass the smoke test on GitHub's machines (private repository JPrezioso29/EvidenceFit, first run 2026-12-17). Not yet clicked through by a person on a Mac or Linux screen.
- **2026-12-18: new topics and phone layout**: cited advice on training across the menstrual cycle (female profiles only), aerobic activity for health (WHO 2020) and free weights vs machines; 5 new PubMed-verified sources. The screens now fit phone widths (checked at 375 px), ready for the Android app.
- **2026-12-18: dark theme and tidy-up**: dark colours that follow the system setting, with a Theme menu in the footer; out-of-date comments about sign-in and human review corrected.
- **2026-12-17: licence and cleanup**: EvidenceFit is Apache 2.0, copyright JPrezioso29 (ADR-023); the old personal-data collections were deleted from MongoDB (`evidencefit` and `evidencefit_test`), leaving only the evidence.
- **2026-12-17: website sign-in removed** (ADR-022): no accounts anywhere. The API project is now the developer's workbench on this PC; its test profiles live in a data file like the app's, and MongoDB holds only the evidence. Old personal-data collections are left untouched.
- **2026-12-18: release workflow** (ADR-026): pushing a version tag checks the version, notes, evidence and every test, builds the four desktop packages and publishes them as a GitHub Release with checksums. Data files from earlier releases are tested to open; a newer file is never rewritten by an older app.
- **2026-12-18: saved as you go** (ADR-025): the active profile, theme, bar weight and the workout screen's unsaved sets are kept in the data file, so they are there after a restart with no manual backup.
- **2026-12-18: rest timer and plate calculator** on the workout screen: the timer starts when a set's reps are entered, at the plan's cited rest; barbell exercises show plates per side (bar weight adjustable).
- **2026-12-18: Android groundwork** (ADR-024): the app's logic moved into the web-server-free library `src/EvidenceFit.App`, and the screens can reach it through MAUI's HybridWebView bridge as well as fetch. Waiting on the owner to install the MAUI workload, Android SDK and Java (Visual Studio Installer).
- **2026-12-22: Android app built** (ADR-027, docs/ANDROID.md): `src/EvidenceFit.Android`, a MAUI HybridWebView with the same screens. The controllers' logic moved into shared services; `AppRequestRouter` answers the phone's requests, and tests prove it answers like the desktop API for a whole training week. Backup and restore through the share sheet and file picker; the phone's own licence list; a CI job builds the .apk. Run on an Android 16 emulator: profile, plan with citations, a cited paper opening in the browser, the plate calculator, unsaved sets surviving a force-stop, data surviving an update, and the backup share sheet all worked. A second run found that confirm questions were never shown, so restore, deleting a profile, clearing sets and replacing an exercise did nothing; fixed (`PageDialogs.cs`), and restore after an uninstall works. Not yet tried: a real phone.
- **Next:** decide how to sign the Android app (one key kept as a GitHub secret, free; docs/ANDROID.md), then add the .apk to releases. Then iPhone (needs a Mac and Apple's yearly fee: the owner's decision).
- **Set aside by the owner for now (2026-12-17):** Apple notarization (paid; without it macOS needs "Open Anyway" once) and Windows code signing (paid; without it SmartScreen warns on first run).

## Open items carried over

- ~~No password reset exists~~ Settled: accounts were removed (ADR-022).
- ~~The ownerless profiles E2E Tester and UI Tester are kept~~ Deleted with the other old personal data at the owner's request (2026-12-17).
- ~~No git repository exists yet~~ The GitHub repository JPrezioso29/EvidenceFit runs CI on every push (2026-12-17); public since 2026-12-18.
