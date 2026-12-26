# Updates and crash reports

## Updates

- Velopack checks 20 s after start, then every 4 hours, downloads in the background, and installs when Lucent closes.
- A download that gets no further for a while is dropped and started again (`AppUpdater.DownloadAsync`): up to three attempts, allowed 2 min, 5 min, then 15 min without progress (Velopack reports about every 5 MB, so the windows are long enough for a slow connection). A connection to GitHub can go quiet without closing, and Velopack would wait on it without limit, with "Downloading…" left showing. A check asked for in Options > Updates shows the percentage of a download it started, and says so if the build still didn't arrive ("didn't finish downloading"); the background check tries again four hours later. Velopack deletes every other downloaded build when a download fails, so a build that was already "ready" stops being offered (`UpdateLost`) until a later check brings the newest one.
- **Install updates automatically** (Options > Updates, default on). On: no title-bar UPDATE button, the update just installs when Lucent closes (a busy day of merges used to bring the button back after every build); Options > Updates still shows "ready", what's new and "Restart and install". Off: it downloads, shows the UPDATE button and "ready", and installs only on "Restart and install".
- Windows: before handing over an install, Lucent closes File Explorer windows showing a folder inside its program folder (`ExplorerWindows.CloseInside`). One open there (Show shader on a built-in visual opens one in `current\Presets`) made every install fail with Access denied and reopen the old build. Mac doesn't need it: Finder doesn't stop the app bundle being replaced.
- **Channels:** stable (default) or every build. Until the first stable release exists, everyone follows the "latest" build.
- What's new lists every change to that platform between the installed build and the ready one, so it repeats older items only while an update waits uninstalled.
- Each line is the change's pull request title, so titles are written to be read there (see Pull request titles in `CONTRIBUTING.md`). Any built-in visual a change took out is named with what replaced it: "The Plumage visual is replaced by Tiddlywinks". A change that swaps several gets a line under its title for each one the title doesn't name (`UpdateNotes` in Lucent.Core). The names come from `replaced-visuals.txt` on the release, which `tools/ci/replaced-visuals.sh` makes from the deleted files in `content/Presets` and `AppSettings.ReplacedVisuals`.
- After an update to a new stable release (1.3, say), Lucent asks once "Would you like to see what's new and what's fixed?" (Yes / No). Yes opens that release's entry on lucentaudio.net/updates/ (`#v1-3`). It doesn't ask on a first start, on every-build testers, or in CI's launch check (`ReleaseNotes.Due`, setting `ReleaseNotesAsked`). Write the release's entry on the updates page before promoting it.
- Settings persist between updates (`FreshStart.Generation` is 0). Raise it only if Joshua asks for a fresh start.

## Crash reports

- Sent in the background, no pop-up. Switch: Options > Updates "Send crash reports" (default on).
- Saved at crash time, sent 2 s after the next start, to Sentry over plain HTTP (no SDK). No DSN in the build means nothing is sent.
- Everything personal is scrubbed (`CrashReportScrubber`): paths, URLs, emails, user and machine names. No IP or location.
- Reports carry the GPU, release, uptime, and the tail of `errors.log`.
- An error thrown once the process is already ending (`ClosingDown`) isn't a crash: every window has closed and everything is saved, and what's left is the frameworks tidying up, which can fail when Windows is shutting down or signing out (WPF's text code throws `DllNotFoundException`). It's noted in `errors.log` as "Closing", no report is kept, and the process ends quietly so Windows records no crash either.

## Report a bug

The Options button opens a pre-filled GitHub issue (`bug_report.yml`) in the browser.

## Data folder

`%AppData%\Lucent` on Windows, `~/Library/Application Support/Lucent` on Mac. Holds settings, `errors.log`, skins, chains, stems, and recordings in progress.

## Windows

Crash reports read the Application event log (1000/1026). A crash in native code (a graphics driver, libVLC) is in there twice, .NET's 1026 and then Windows's 1000; they go out as one report, led by 1000, the only one that names the module. Installs per user with no admin rights; not yet code-signed (SmartScreen warns).

## Mac

Crash reports read `~/Library/Logs/DiagnosticReports/Lucent*.ips`. Signed and notarized (Developer ID). Keychain items are re-saved once per signing change.

Started on a Mac with no screen on (lid shut and no monitor, or no monitor plugged in), Lucent waits for a screen and then opens as usual (`Interop/Screens.cs`). Avalonia can't start without one: its frame timer fails with error -6661, which used to close Lucent before a window opened. The wait is noted in `errors.log` as "Screen". If a screen is on and the timer still can't be made after 10 s, Lucent starts anyway so the fault is reported. Windows needs nothing here: WPF starts without a screen.

## Parity gaps

Windows code signing waits on Azure identity validation.

## Code

- `Lucent.Core/Diagnostics/`, `Lucent.Core/Settings/AppDataFolder.cs`, `FreshStart.cs`
- `Updates/AppUpdater.cs`, `CrashReports.cs`, `BugReport.cs`, `ErrorLog.cs` in each app
- Settings: `EveryBuild`, `InstallUpdatesAutomatically`, crash-report switch in `AppSettings`
