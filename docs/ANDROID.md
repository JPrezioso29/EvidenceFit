# The Android app

The Android app (ADR-024, ADR-027) shows the same React screens as the desktop app and runs the same C# code on the
phone. It works offline, keeps all data on the phone, and has no account. Only the daily retraction check
(PubMed) and opening a cited paper use the internet.

## How it fits together

```mermaid
flowchart LR
    Screens["React screens<br/>(src/evidencefit.client)"] -->|"window.HybridWebView.InvokeDotNet('Request', ...)"| Bridge[JsBridge.cs]
    Bridge --> Router["AppRequestRouter<br/>(EvidenceFit.App/Bridge)"]
    Router --> Services["Shared services<br/>(EvidenceFit.App/Services)"]
    Services --> Data[("Data file in the app's<br/>private storage")]
    Services --> Evidence[("evidence.json<br/>packaged with the app")]
    Bridge -->|SaveBackup / RestoreBackup| Android[Share sheet / file picker]
```

| File | What it does |
|---|---|
| `src/EvidenceFit.Android/MauiProgram.cs` | Start-up: data folder, evidence bundle, the shared services, the daily PubMed check. |
| `src/EvidenceFit.Android/MainPage.cs` | The one page: a HybridWebView showing the screens. Android's back button goes back a screen. |
| `src/EvidenceFit.Android/Platforms/Android/PageDialogs.cs` | Shows the screens' confirm questions as Android dialogs. Without it Android answers "Cancel" and shows nothing. |
| `src/EvidenceFit.Android/JsBridge.cs` | The C# methods the screens can call: `Request`, `SaveBackup`, `RestoreBackup`. |
| `src/EvidenceFit.Android/MauiShell.cs` | Opens links in the phone's browser; reads files packaged with the app (licences). |
| `src/EvidenceFit.App/Bridge/AppRequestRouter.cs` | The phone's stand-in for the desktop API's controllers: same paths, same answers. |
| `src/evidencefit.client/src/api/client.ts` | `send()` uses fetch on the desktop and the bridge on the phone; nothing else differs. |

## Building

Needs, all free, from the Visual Studio Installer: the **.NET Multi-platform App UI** workload, which includes the
Android SDK and a Java (OpenJDK) build.

```powershell
cd src/evidencefit.client; npm run build; cd ../..
```

```powershell
dotnet build src/EvidenceFit.Android -c Release
```

The `.apk` is `io.github.jprezioso29.evidencefit-Signed.apk` in `src/EvidenceFit.Android/bin/Release/net11.0-android/`. If
the repository sits in a long folder path, it is in `%TEMP%\EvidenceFit-android\bin\Release\net11.0-android\`
instead (`src/EvidenceFit.Android/Directory.Build.props` explains why). If the build cannot find the Android SDK or
Java, add `-p:AndroidSdkDirectory="C:\Program Files (x86)\Android\android-sdk"` and set `JAVA_HOME` to the
`C:\Program Files\Android\openjdk\jdk-...` folder.

In Visual Studio, open `src/EvidenceFit.Android/EvidenceFit.Android.csproj` (it is not in `EvidenceFit.slnx`, so the
solution still builds on PCs without the Android tools), pick an emulator or a connected phone, and press F5.

## Installing on a phone (free)

1. Copy the `.apk` to the phone (USB, or a cloud drive).
2. Open it on the phone. Android asks to allow installing apps from that source (the Files app or the browser) once.
3. Open EvidenceFit.

Or, with the phone connected by USB and **USB debugging** on (Settings, About phone, tap "Build number" seven times,
then Settings, System, Developer options):

```powershell
& "C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe" install -r path\to\io.github.jprezioso29.evidencefit-Signed.apk
```

The Play Store is not used: it has a one-time fee (ADR-024).

## Your data on the phone

- The data file is in the app's private storage; no other app can read it.
- **Uninstalling the app deletes it.** "Save a backup" on the Your data page opens the share sheet, so the backup
  can go to Google Drive, email, or the Files app. "Restore" opens the file picker. Backups move between the
  phone and the desktop app in both directions: they are the same file.
- Android's own device backup is allowed (`AndroidManifest.xml`), so a new phone set up from a Google backup may
  bring the data along.

## Signing

Android installs an update only if it is signed with the same key as the installed app. Today each build is
signed with a debug key made on the machine that built it:

- Builds from the same PC update each other: fine for testing.
- Builds from GitHub Actions use a new key every run, so installing a newer one means uninstalling first, which
  deletes the data (save a backup first).

Before the `.apk` is added to GitHub Releases, it needs one key used for every release. Making one is free (`keytool`
comes with Java). It must stay secret and must never be lost: an app signed with a lost key can never be updated.
The usual way is to keep it as an encrypted GitHub Actions secret. This is the owner's decision (ADR-027).

## Testing

- `tests/EvidenceFit.Api.Tests/RequestRouterTests.cs` runs the phone's router against the desktop API, request by
  request, and checks that every path `client.ts` calls has a phone route. It needs no Android tools.
- `src/evidencefit.client/src/api/client.test.ts` covers the bridge side of `client.ts`.
- On a device or emulator: create a profile, generate a plan, log a workout, check that a cited paper opens in the
  browser, save a backup and restore it, open a licence text.
- Emulator without Android Studio: the free Android emulator and a system image install with `sdkmanager`
  (`emulator`, `platform-tools`, `system-images;android-36;google_apis;x86_64`), which asks to accept Google's
  Android SDK licence. It runs with Windows' own hardware acceleration (WHPX). The x64 build of the app is for
  this emulator.
- Last run (2026-12-22, Android 16 emulator): everything above, including restoring a backup after an
  uninstall, refusing a file that is not a backup, deleting a profile and clearing entered sets. Not tried: a real
  phone, and replacing a stalled exercise (it needs several logged workouts).
