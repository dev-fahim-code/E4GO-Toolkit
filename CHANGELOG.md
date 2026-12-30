# Changelog

## 1.3.1 — not yet released

### Security and safety
- winget is started by its full path, taken from Microsoft's registered App Installer package. PATH is no longer searched. An elevated run uses only the copy under `Program Files\WindowsApps`.
- When E4GO runs under a different account than the signed-in user (UAC answered with another administrator's password), per-user changes are blocked: temp, thumbnail, browser, shader cache and Recycle Bin cleanup, current-user startup entries and clean uninstall.
- Thumbnail and browser cache cleanup refuses a folder that really leads (links included) to a drive root, the whole profile, Windows, Program Files, ProgramData or another user's profile. Shader cache cleanup checks every folder level for links. Elevated temp cleanup refuses a linked Temp folder.
- Windows Update, key networking, Store, installer, licensing, Credential Manager and shadow copy services can no longer be set to Disabled. They can still be started, stopped and set to Manual. Software Protection and System Guard are now fully protected.
- Windows PowerShell loads modules only from Windows' own folder.
- The saved Wi-Fi profile list starts `netsh.exe` by its System32 path.
- Temp cleanup checks for links again right before each delete, so a folder swapped for a link after the files were listed is skipped.
- The Clean uninstall script loads PowerShell modules only from Windows' own folder, like the other scripts.
- The app's `dwmapi.dll` and `kernel32.dll` calls load those libraries from System32 only.

### Fixed
- Temp cleanup could delete the libraries that running single-file apps, E4GO included, unpack into `%TEMP%\.net`.
- The Windows Update reset did not restart services that depended on the ones it stopped.
- A `null` entry in `dns-backups.json` crashed the app.
- Clean uninstall refuses a relative data folder path.
- `dotnet test` reported success without running any test. It now builds and runs them.

### Platform
- Moved from .NET 8, which stopped receiving security fixes on November 10, 2026, to .NET 10.

### Repository
- Added the MIT license, third-party notices, security policy, contributing guide, issue and pull request templates and a release checklist. Updated the README and `.gitignore`.
- CI checks a release tag against the app version, also audits indirect packages, and attaches a SHA-256 checksum and the license files to releases.

### Verification
- Linux, .NET 10, PowerShell 7.4.6: 323 tests, 320 pass, 3 skipped (need a real Windows PC).
- Windows CI (Windows Server 2025, Windows PowerShell 5.1): the solution, WPF app included, builds with 0 warnings and 0 errors; 317 tests pass, 6 skipped (5 stand in for Windows programs, 1 needs a run without administrator rights).
- **Not done:** the app has not been run or tried out on Windows 10 or 11.

### Interface

- **UI redesign with WPF UI 4.3.0** (app project only; `E4GO.Core` is unchanged). Fluent controls in the E4GO colours, sidebar icons with Settings pinned at the bottom, a reorganised dashboard, grouped action rows and themed message boxes.
- Fixed: the two status-bar texts ran together; a page opened scrolled to the previous page's position; page titles showed twice; answering "stop and close" just after the action had finished could close the window after a later action.
- **Not yet run on real Windows.**
- Removed the **Power & Shutdown** page (power plans, shut down, restart, sleep) and the empty **Favorites** page.
- **Action History** is no longer a separate page: the log and **Clear log** are under **Settings > Log actions**.

## 1.3.0 — 2026-12-24

### Integration of the three work packages
- Merged maintenance/reliability, network/Windows management and gaming/security/hardware into one tree; one registration loop in `ActionCatalog.Create()`.
- Kept the winget and connectivity fixes (they were only in a stale copy of the project under `tools/`); removed that copy, keeping `tools/E4GO_v1.1.1.bat`.
- Services: Defender Core (`MDCoreSvc`) and Web Threat Defense services are now protected.
- Defender scan: exit code 2 now says it can mean a threat was not removed.
- Dashboard links to the new areas; a progress bar shows while an action runs.
- **Verification:** 300 tests on Linux (.NET 8, PowerShell 7.4.6): 297 pass, 3 Windows-only skipped. The WPF app compiles. **Nothing has been run on real Windows.** The notes below record what each work package checked on its own, before the merge.

### Maintenance features, bug fixes and reliability
Added
- **Delete thumbnail cache.**
- **Preview browser caches** and **Clear Edge / Chrome / Firefox / Brave cache**: cache folders only, never cookies, history, saved passwords or site storage. Nothing is deleted while that browser is running.
- **Preview Recycle Bin** and **Empty the Recycle Bin** (type YES).
- **Restore-point offer** before the Winsock reset, SFC, DISM restore health, guided repair and Windows Update reset: Create it / Skip / Cancel. Closing the question runs nothing; if creating it fails, a second question defaults to stopping.
- **Settings > Settings backup**: back up and restore `settings.ini` as a .zip (clean-uninstall backups work too). A restore validates every line, keeps `settings.ini.before-restore` and writes atomically. The allowed characters are strict because the batch toolkit puts these values on a command line.

Fixed
- "Installed applications" passes `--accept-source-agreements`, and "Connectivity check" reports when no ping gets a reply (both fixes existed only in the copy under `tools/`).
- Late output from a finished run could appear in the next action's output box.
- An exception while running an action ends it as FAILED instead of escaping the executor.
- Unhandled exceptions are logged and reported, and running programs are stopped (also on exit).

Changed
- Action log lines end with the duration; "FAILED to start" includes the reason.
- An action blocked for lack of administrator rights offers to restart as administrator.
- Removed the unused `ElevationService.StartElevated` and `MainWindow._pages`.
- Tests: 125 to 175. Log assertions in `ActionExecutorTests` and `SequenceTests` were updated for the new log format.
### Desktop application: network and Windows management (Stages 4 and 5)
- **Network Tools:** new read-only checks (adapter details, DNS connectivity test, ping/latency test) and a DNS panel: Cloudflare, Google, Quad9, AdGuard or custom IPv4 DNS, automatic (DHCP), test-before-apply, and backup/restore (`%APPDATA%\E4GO\dns-backups.json`, newest 10 per adapter, saved automatically before each change). Only the selected adapter is changed; virtual adapters are hidden until ticked and refused otherwise; automatic DNS is refused on a fixed-IP adapter.
- **Processes & Services:** startup entries on/off through Windows' own `StartupApproved` flag (the Run value or shortcut is never deleted); start/stop/restart/startup type for services. Core and security services can only be started. Stopping never uses `-Force`.
- **Power & Shutdown:** switch power plan, shut down, restart (`/t 0` without `/f`, so apps are asked to close) and sleep.
- **Updates & Packages:** update only the ticked apps; export and import the installed app list with winget.
- Every change goes through `ActionExecutor` (read-only mode, administrator check, confirmation, log). Addresses, GUIDs and package IDs are validated; names are only ever quoted literals.
- Code: `E4GO.Core/Network`, `E4GO.Core/WindowsManagement`, `Actions/{ActionRequest,ManagementCatalog,PowerShellLiteral,ScriptJson}.cs`, `MainWindow.{Panels,Network,WindowsManagement}.cs`; small edits to `ActionCatalog.Create()`, `RunActionAsync` and `BuildModulePage`.
- Restored the two winget/connectivity fixes described below: they were only present in the nested `tools/` copy, not in `src/`.
- Verified on Linux with .NET 8: 195 of 195 pass. Generated scripts parse in PowerShell 7.4.6, and the DNS, service, winget-update and startup-flag scripts ran against stubbed cmdlets. The WPF files were type-checked against hand-written WPF stubs only. **Not run on Windows:** none of the new features has touched a real adapter, registry, service, power plan or winget.
### Desktop application: gaming tools, security and hardware monitoring (stages 6 and 7)
- **Gaming & Crash Fix**: GPU detection, GPU driver information, official driver download links, DirectX information, Visual C++ runtime detection, shader cache preview, **Clear shader caches** (Yes/No confirmation; per-user cache folders only; files in use and links are skipped), overlay troubleshooting and DDU guidance.
- **Security & Defender**: Defender protection summary, Windows security audit with recommendations, **Defender quick scan**, **Defender full scan** and **Stop a running Defender scan** (confirmation + administrator). Scans use `MpCmdRun.exe`; Defender may quarantine or remove what it detects, and the confirmation says so. Nothing changes a security setting.
- **Hardware Monitor** (new page): CPU, memory, GPU, disk and temperature readings and a combined snapshot. Single readings only, nothing runs in the background. NVIDIA usage and temperature come from `nvidia-smi` when the driver provides it.
- Code: `GamingActions.cs`, `SecurityActions.cs`, `HardwareActions.cs`, `ScriptSnippets.cs`, `OfficialLinks.cs`; a merge loop in `ActionCatalog.cs`; one navigation entry in `MainWindow.xaml.cs`. No new dependencies.
- Tests: 56 new (181 total). The runner now reports SKIP for tests that cannot run on the machine.
- Verified on Linux with .NET 8 and PowerShell 7.4.6: 178 pass, 3 Windows-only tests skipped. Data-handling paths were run against stand-in cmdlets. **Not run on Windows or Windows PowerShell 5.1, and the WPF project was not compiled.** Run `dotnet run --project .\tests\E4GO.Core.Tests` on Windows: the 3 real-data cross-checks run there.

### Desktop application: clean uninstall (Settings)
- **Settings > Clean uninstall** removes everything the app keeps on the PC. The app uses no registry keys, startup entries or scheduled tasks, so there is nothing else to remove. Two buttons: **Save backup…** (settings and action log as one .zip wherever you choose; written to a temporary file first and moved into place, and refused inside the data folder because that folder is deleted) and **Uninstall and remove all data…**.
- Uninstall flow: blocked in read-only mode (checked in the window, not by `ActionExecutor`, because it deletes the app's own files and runs no command); offers the backup first, and cancelling the save dialog stops the uninstall; then a type-YES confirmation that lists the data folder, the program file and the temporary unpack folder (`%TEMP%\.net\<exe name>`, or `DOTNET_BUNDLE_EXTRACT_BASE_DIR` when set); then logging is switched off, the data folder is deleted and the app closes. A hidden PowerShell waits for the app to exit (up to 30 s) and deletes the data folder again if anything was locked, the .exe and the unpack folder, retrying for about 10 s per path. Files you saved yourself (reports, backups) are never touched.
- The data folder is shared with the batch toolkit, so its `settings.ini` and log are removed too; the confirmation says so. Started through `dotnet run`, program files are left alone. If the app is a published folder instead of a single file, only the .exe is removed.
- Code: `E4GO.Core.Storage.CleanUninstall` (logic, tested), `MainWindow.Uninstall.cs` (card and dialogs; reuses the existing confirmation dialog with a presentation-only `ActionDefinition`), one line in `MainWindow.Settings.cs`.
- Tests: 14 of the 126 tests cover it (backup content, refused inside the data folder, no temporary file left, a log another program holds open, which program files are listed, script quoting with straight and curly apostrophes).
- Verified on Linux with .NET 8: 126 of 126 pass. The generated cleanup script was also run in PowerShell 7.4.6 against fixture folders (Linux paths): folders whose names contain a straight or a curly apostrophe and a file were deleted, a path that did not exist was ignored, an unrelated file was untouched, exit code 0. **Not run on Windows:** the Settings card, the save and confirmation dialogs, and the real deletion of the running .exe and its `%TEMP%\.net` folder after exit in Windows PowerShell 5.1. Try it on a copy of the app first.

### Bug fixes (winget and connectivity audit)
- **"Installed applications" could stall on a PC that never accepted winget's source terms.** It ran `winget list` without `--accept-source-agreements`, the one winget call that lacked it (the update check already had it). The app closes the program's input, so winget's first-use terms prompt can never be answered. Both winget checks now pass the flag.
- **"Connectivity check" showed an empty result marked [OK] when no ping got a reply.** Windows PowerShell 5.1 turns a failed ping into a hidden error and returns nothing, so a VPN, firewall or router that blocks ping, or no internet at all, looked like success. It now says "No replies from 1.1.1.1", notes that blocked ping does not mean blocked websites, and finishes as a warning.
- Tests: 126 automated tests (125 before). The winget check now also asserts the flag on both commands, and one new test covers the no-reply message. Both were checked by removing the fix: the tests fail without it.
- Verified on Linux with .NET 8: clean Core and test build, 126 of 126 pass. All 31 catalog scripts parse in PowerShell 7.4.6; the no-reply branch ran (message and exit code 1) and both winget scripts were run against a stub `winget` that echoed its arguments. **Not run on Windows:** the real `winget list` first-use prompt and `Test-Connection` in Windows PowerShell 5.1 (the app uses powershell.exe); run both checks once.
- Reported after the entry below: winget only worked on the author's PC once a VPN was connected, which points to that PC's network path to winget's servers. The app cannot fix that; the 3-minute limit stays.

### Bug fix: winget checks timing out
- **"Available app updates (winget)" and "Installed applications" sometimes ended with "[TIMED OUT] ... stopped after 60 seconds".** `winget upgrade` and `winget list` refresh winget's package sources before they print anything, which can take more than a minute on a slow connection or after the PC has been idle, and every read-only check had the same fixed 60-second limit. Both checks now have a 3-minute limit (`ActionCatalog`); all other checks keep 60 seconds. `ActionDefinition.ReadOnlyCheck` takes an optional timeout for this.
- Tests: the existing `Batch2CatalogTests` check now also asserts the 3-minute limit on both, so the count stays at 125. Verified on Linux with .NET 8: 125 of 125 pass. Not run on Windows: confirm by running both checks once.

### Desktop application: network repairs (Network Tools page)
- **Release and renew IP address** (confirmation, administrator). Drops the connection for a few seconds, then asks the router for a new address. It is one script, not two steps: `ipconfig /release` can exit non-zero after it already dropped one adapter's address, and a two-step sequence would stop there and leave the PC offline. Renew always runs; a failed renew is reported as FAILED with what to do next. Adapters with a fixed IP are not changed.
- **Reset Winsock and TCP/IP (restart required)** (destructive: type YES, administrator). Two steps after one confirmation: `netsh winsock reset`, then `netsh int ip reset`; step 2 is not run if step 1 fails. The confirmation says it cannot be undone, that VPN/security software that added a network layer may need repair, and that a fixed IP or custom DNS may be removed. The batch toolkit's third command (`ipconfig /flushdns`) is not repeated: the restart empties the DNS cache anyway.
- Both are catalog entries only; the page, confirmation dialog, read-only mode and log pick them up without UI changes.
- 125 automated tests (118 before). New in `Batch3CatalogTests`: risk level and confirmation mode, step order, the renew script cannot exit between release and renew (checked by breaking it: the test fails), System32 path instead of a bare tool name, YES required (a bare "y" runs nothing), stop after a failed Winsock reset, blocked in read-only mode.
- Verified on Linux with .NET 8: clean build, 125 of 125 pass. The renew script parses in PowerShell 7.4.6 and was run against a stub `ipconfig` for all four release/renew exit-code combinations (exit codes and which commands ran were as designed). **Not run on Windows:** both actions against real adapters, and how `netsh int ip reset` reports its exit code (some Windows 10 builds print "Access is denied" for one registry key; if that turns the result into FAILED, the reset still needs the restart).

### Bug fixes (code audit)
- **Wrong run time on confirmed actions.** "Completed in N s" included the seconds the user spent reading the confirmation dialog, so a one-second DNS flush could show 40 s. `ActionExecutor` now restarts its clock after the user confirms and the page shows `ExecutionResult.Duration` (previously the page used its own stopwatch, started before the dialog).
- **Windows 11 shown as "Windows 10".** Windows 11 still writes "Windows 10 ..." into the registry's `ProductName`. New `E4GO.Core.WindowsEdition.CorrectProductName` uses the build number (22000 and up is Windows 11); the Dashboard uses it.
- **Unreadable Settings labels in the dark theme.** `CheckBox` keeps WPF's black system text colour (a window's `Foreground` is not inherited by controls), so "Read-only mode" and "Log actions" were black on the dark panels. `App.xaml` now has a `CheckBox` style that uses `TextBrush`.
- **Light/dark switch while the app is open left the page half-recoloured.** Most pages are built in code with `FindResource`, which holds the old brush instance, and `ThemeManager` replaced the brushes in the resources, so only XAML `DynamicResource` users updated (dark cards under dark text). `ThemeManager` now changes the existing brushes in place, so everything follows.
- **Enter in the "Type YES" box cancelled the dialog.** Enter pressed the default button, which is Cancel. Enter is now ignored in that box; the user clicks Run.
- **Batch toolkit erased the app's read-only setting.** `:SAVECFG` in `tools/E4GO_v1.1.1.bat` rewrote `settings.ini` with only THEME and LOGGING, so changing a theme there turned the desktop app's read-only mode off. It now writes `READONLY` back. (The batch toolkit still does not *enforce* read-only mode; only the desktop app does.)

### Tests (audit)
- 118 automated tests (111 before): run time excludes the confirmation wait (this test failed before the fix), and Windows 10/11 naming.
- Build note: the zip contained `bin` and `obj` folders from a Windows build. Delete them (or build with `--no-incremental`) before testing elsewhere, because their file times can make an incremental build reuse stale DLLs. They are in `.gitignore` and are left out of the audited zip.
- Verified on Linux with .NET 8: clean Core and test build, 118 of 118 pass. All 30 catalog PowerShell scripts parse in PowerShell 7.4.6. The WPF layer's C# was compiled against the real WPF assemblies (XAML replaced by stubs) with no errors. **Not run on Windows:** the XAML change, the CheckBox colour, live theme switching, the Enter-key behaviour and the batch change. Check each once.

### Desktop application: logo and light/dark theme
- E4GO logo in the sidebar, in a dark-mode and a light-mode version (`src/E4GO.App/Assets`). The app follows the Windows "default app mode" (Settings > Personalization > Colors) at start-up and while it is open, including the title bar of every open window. If the setting cannot be read, the app keeps its dark look. New: `Views/ThemeManager.cs`. Changed: `App.xaml`, `MainWindow.xaml`, `Views/WindowStyling.cs` (`UseDarkTitleBar` is now `ApplyTitleBarTheme`).

### Desktop application: repair, updates, cleanup and crash viewer
- **Guided repair: DISM restore, then SFC** (System Repair). One confirmation, two steps in the recommended order. It stops at the first step that does not succeed, so SFC never runs on top of a failed DISM repair. Output shows `=== Step n of N: ... ===` headers and the log records each step's exit code.
- **Multi-step actions** in `E4GO.Core`: `ActionDefinition.Sequence` / `ActionStep`. Everything still goes through `ActionExecutor` (read-only mode, administrator check, confirmation, run, log). The confirmation text must name every step, and a test enforces that.
- **CHKDSK: scan the system drive (no repairs)** runs `chkdsk <drive> /scan`. It reports problems and never repairs or schedules a repair.
- **Create a restore point** (System Repair). It does not turn System Protection on; if it is off, or Windows already made a restore point in the last 24 hours, it says why and creates nothing.
- **Updates & Packages** page is live: Windows Update services, pending restart check, available app updates (winget, read-only) and **Reset Windows Update components** (hard to undo: type YES; administrator). The reset only stops services that are running, renames `SoftwareDistribution` and `catroot2` to `.bak-<date>` instead of deleting them, and always starts the services again, even when a step fails.
- **Cleanup & Optimization** page is live: **Preview old temp files** (read-only) and two deletes, one for your own temp folder and one for the Windows temp folder (administrator). Only files not modified for 2 days are touched. The folder is a fixed path that must be called `Temp`; links and junctions are never entered; deleted files skip the Recycle Bin, which the confirmation says. The preview and the deletes share one helper, so the preview counts exactly what the delete removes.
- **Gaming & Crash Fix** page now has **Recent application crashes** (read-only): application errors and hangs from the last 14 days.

### Tests
- 111 automated tests for `E4GO.Core` (90 before this change). New: multi-step execution (order, stop on failure, cancel, timeout per step, one confirmation, destructive sequences still need YES, read-only and administrator blocks) and catalog rules for every new action (no repair switches on CHKDSK, no `Remove-Item` in the Windows Update reset, links skipped and a fixed `Temp` folder in the cleanups, no download or encoded-command patterns anywhere in the catalog). The stop-on-failure and skip-links tests were checked by breaking the code and confirming they fail.
- The existing System Repair test now looks only at the single-command DISM and SFC actions, because the page has more actions.

### Verification limits
- `E4GO.Core` and its tests were built and run on Linux with .NET 8: 111 of 111 pass.
- All 30 PowerShell scripts in the catalog were parsed with PowerShell 7.4.6 (no syntax errors). The temp cleanup scripts were run against fixture folders on Linux, including old and new files, nested folders, hidden files and symbolic links pointing outside the folder: only old files inside the folder were deleted, links and the files behind them were untouched, and the delete refused to run when the folder could not be found. The Windows Update reset's control flow was run with stubbed service commands: success, a failed rename (services still restarted, exit code 1), a service that would not restart, and missing folders.
- **Not verified on Windows or in Windows PowerShell 5.1** (the app runs 5.1): `Checkpoint-Computer` and its 24-hour message, `chkdsk /scan` output and exit codes, the event property positions used by the crash viewer, `winget upgrade` output, and the Windows Update reset against real services. Run each once before relying on it.
- The author reported the WPF app building and running on Windows, including the System Repair page (SFC and the DISM check and scan ran and were logged as OK). The logo and light/dark switching (ThemeManager) were added after that report and have not been run on Windows yet.

### System Repair page (earlier in this unreleased period)
- **System Repair** page went live (it was a placeholder). Four actions, each confirmed, administrator-only and without a time limit: SFC scan and repair, DISM check image health, DISM scan image health, DISM restore image health. Titles match the batch toolkit's log wording.
- `CommandSpec` has an optional `OutputEncoding` (default UTF-8) and the process runner honours it. SFC uses UTF-16, which it is known to write even when redirected; decoded as UTF-8, every character would be followed by a NUL.
- DISM check and scan only inspect the component store, but they are classified as "changes" (confirmation, blocked in read-only mode) because the catalog test treats sfc and dism as never read-only.
- History of the tests: 90 at that point (the runner test for the UTF-16 fix was confirmed to fail when the fix is removed). On a first Windows run 89 of 90 passed because of `cmd.exe` quoting in the test itself; that was fixed and the later Windows run was reported working, but the full suite has not been re-run on Windows since this update.
- Known, unchanged: SFC and DISM redraw their progress with carriage returns and the runner splits lines on them, so expect many "Verification N% complete." style lines.

## 1.2.0 — 2026-12-16

### Desktop application: safety framework
- New `E4GO.Core` library holds the logic, so it can be tested without Windows or WPF.
- Every action is an `ActionDefinition` with a risk level (read-only, changes, destructive), an administrator flag, a plain-language impact statement and an optional time limit.
- `ActionExecutor` is the single path for running anything: read-only mode check, administrator check, confirmation, run, log. Blocked and declined actions never reach the process runner.
- Confirmation dialog for actions that change the PC. Cancel is the default button. Destructive actions require typing YES; a bare "y" is rejected.
- **Read-only mode** is real now: toggle in Settings, header badge, enforced in the executor. It uses the same `settings.ini` (`READONLY=on|off`) as the batch toolkit, and other keys in that file are preserved.
- New streaming process runner replaces the buffering PowerShell runner: output appears live, Cancel stops the whole process tree, exit codes are reported, and programs waiting for input cannot hang (stdin is closed). Fixes a limitation that would have killed SFC/DISM after 60 seconds.
- Standard Windows tools are started from System32 rather than by bare name, so a look-alike file in the app folder cannot run with administrator rights.
- **Restart as administrator** button in the header (UAC only when clicked; declining UAC is handled).
- Action log (`%APPDATA%\E4GO\glowup.log`, same `[timestamp] message` format as the batch toolkit, rotated at 1 MB) and a working **Action History** page. Output is never logged. Can be turned off in Settings.
- Working **Settings** page.
- First action that changes the PC: **Network Tools > Flush DNS cache** (confirmation, needs administrator).
- While an action runs, navigation is disabled and closing the window asks whether to stop it first.
- Read-only checks that exit non-zero are shown as a warning instead of a failure, and Save result is only enabled for a real result.
- PowerShell checks now also set `$ProgressPreference = 'SilentlyContinue'`.

### Tests
- 74 automated tests for `E4GO.Core` (confirmation rules, gate, executor flows, process runner with real processes including timeout and cancel, settings and log files, catalog safety checks such as "no read-only check contains a state-changing cmdlet").
- Run with `dotnet run --project tests/E4GO.Core.Tests`. The runner is a small dependency-free console app, so it needs no NuGet packages.

### Verification limits
- `E4GO.Core` and its tests were built and run on Linux with .NET 8: 74 of 74 pass. The process-runner tests used `/bin/sh`; they contain `cmd.exe` equivalents for Windows that have not been run.
- The WPF layer (XAML, dialog, pages) could not be built in that environment. Its C# was compiled against the Core library with the WPF types absent (no syntax errors and no misuse of Core types), and the XAML was checked for well-formedness and for matching names, handlers and resources. A Windows `dotnet build` and a click-through are still required.

## 1.1.2 — 2026-12-12

### Desktop application
- Added a manual **Save result** button to read-only diagnostic module pages.
- Saves the currently displayed check output as a UTF-8 text report with section, check, computer name and creation time.
- Saving is user-initiated only; results are not automatically written to disk.
- Added a privacy reminder that reports can contain computer, network or process details.
- Preserved the existing color palette and no-startup/no-background behavior.

### Verification limits
- Project/XAML structure checks are included with this package.
- A Windows .NET 8 build and runtime test must still be run on the user's PC.


## 1.1.1.1 — 2026-12-12 (build correction)

- Fixed missing `System.IO` import in `PowerShellRunner`, resolving `Path` and `File` compile errors.
- Made the dictionary lookup explicitly handle a possible null value, resolving the nullable warning in `MainWindow`.
- Aligned desktop assembly and displayed application versions with the 1.1.1 toolkit release.

## 1.1.1 — 2026-12-12

### Desktop application
- Added a hidden-console PowerShell runner with redirected output/error streams and a 60-second timeout.
- Added working read-only checks for system information, graphics adapters, Windows updates, signed drivers and installed applications.
- Added network adapter, IP/DNS, established TCP connection, saved Wi-Fi profile-name and ICMP connectivity checks.
- Added process memory, running service and startup-entry inventory.
- Added local drive, volume and supported physical disk health checks.
- Added Defender, firewall and local Administrators group status checks.
- Added a read-only security overview covering TCP listeners, startup entries, non-Microsoft scheduled tasks, processes running from AppData/Temp and recent Defender detections.
- Kept the app asInvoker; no startup persistence, background service, tray process or automatic task was introduced.

### Batch toolkit
- Bumped the batch toolkit to v1.1.1.
- Added confirmation before the all-in-one update sequence.
- Added confirmation before resetting Windows Update caches and clearing shader caches.
- Added explicit confirmation for immediate shutdown, restart and Advanced Startup.
- Added confirmation before installing/reparing the Visual C++ and DirectX packages.
- Added an administrator gate to the System Repair menu.
- Added a warning before showing a saved Wi-Fi password.
- Added PID input validation before task termination.
- Changed battery, game-fix and intrusion reports to timestamped files so prior reports are retained.
- Clarified that DISM component cleanup removes superseded Windows components rather than describing it as clearing Windows Update downloads.
- Added a warning that custom favorites execute as the current user, including elevated rights when the toolkit is elevated.

### Verification limits
- XML/XAML/manifest/project files parsed successfully.
- Batch labels and local call/goto targets passed static consistency checks; no duplicate labels were found.
- The source environment did not include the .NET SDK, Windows PowerShell or Windows, so a WPF compile and Windows runtime test were not possible here. Build and runtime verification remain required on Windows 10/11.