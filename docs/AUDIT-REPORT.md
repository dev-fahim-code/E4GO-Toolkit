# E4GO Toolkit 1.2.0 — Stage 1 audit report

> Historical: this is the pre-merge audit of the baseline. Current status is in `INTEGRATION-REPORT.md`.

Audited: 2026-12-21, the `E4GO-Toolkit-v1_2_0` zip as received. No code was changed during the audit; every
finding below carries the evidence it was based on. What happened to each ID afterwards is in the last section.

**Verdict.** The foundation is sound: a small, dependency-free two-project solution with one enforced execution path
(gate, confirm, run, log) and a passing test suite. Nothing is a live emergency. The real risks are (1) two shipped
bug fixes are missing from this tree because a stale second copy of the project sits in `tools/`, (2) the 39
Windows actions have never been executed on Windows by any automated check, and (3) the planned maintenance
features (Recycle Bin, thumbnail and browser caches, restore-point offers, settings restore) do not exist yet.

## What was mechanically verified

| Check | Command / method | Result |
|---|---|---|
| Core logic tests | `dotnet tests/E4GO.Core.Tests/bin/Debug/net8.0/E4GO.Core.Tests.dll` (.NET SDK 8.0.134, Linux) | **125 passed, 0 failed, 125 total** (docs claim 126) |
| NuGet dependencies | `grep PackageReference **/*.csproj` | none, in all three projects |
| Network code | `grep -E "HttpClient\|WebClient\|WebRequest\|Socket\|https?://" src` | none |
| Process launch sites | `grep -E "Process.Start\|UseShellExecute\|new Process" src` | 5: the runner, two elevation helpers, "open data folder", the uninstall cleanup. Only the runner and the uninstall cleanup start a program with `UseShellExecute = false` and fixed arguments |
| Dead code | `grep` for each declaration | `MainWindow._pages` and `ElevationService.StartElevated` are never used |
| Duplicate tree | `diff -rq src tools/src`, `tests`, docs | 5 files differ (see M1, M2) |
| Catalog size | `grep` over `ActionCatalog.cs` | 26 read-only checks, 13 changing actions |
| WPF project build | `dotnet build src/E4GO.App -p:EnableWindowsTargeting=true` | **could not run**: the Windows desktop targeting pack comes from nuget.org, which is blocked in this sandbox |
| PowerShell syntax of catalog scripts | n/a | **could not run**: no PowerShell in the sandbox, and running a downloaded copy was refused by the environment |

Code size: Core 1,474 lines, App 1,747, tests 1,823. All 125 tests target `E4GO.Core`; the App layer has no tests.

## Feature inventory

| Area | State |
|---|---|
| Dashboard, theme sync with Windows, resizable window, header badges | Implemented |
| Read-only checks (system, network, processes, disk, security, intrusion, updates, crashes) | Implemented, 26 checks |
| Safety framework (risk levels, gate, confirmation default No, type-YES, read-only mode, log) | Implemented and tested |
| System repair (SFC, DISM x3, guided repair, CHKDSK scan, restore point), network repairs, Windows Update reset | Implemented, never run on Windows |
| Temp cleanup (user and Windows) | Implemented as PowerShell text only; behaviour untested |
| Settings, action history, clean uninstall with backup | Implemented |
| Settings **restore** | **Missing** (backup exists, nothing reads it back) |
| Recycle Bin, thumbnail cache, browser cache cleanup | **Missing** |
| Restore-point suggestions before risky actions | **Missing** (plan item unchecked) |
| Files & Folders, Windows Tools, Power & Shutdown, Favorites pages | Placeholders ("planned"), out of scope here |
| DNS changes, winget installs, startup/service management, game fixes | Not started, belong to other work packages |

## Findings, severity ranked

### CRITICAL
None.

### HIGH

**H1 — No automated check ever executes a catalog script.** `ActionCatalog.cs` (all of it); `tests/E4GO.Core.Tests/Batch2CatalogTests.cs`,
`Batch3CatalogTests.cs`. The 39 actions are PowerShell or native commands. The tests assert substrings of the script text and
risk levels, so a syntax error or a wrong cmdlet parameter would only surface on a user's PC. `CHANGELOG.md` states the newest
actions were "not run on Windows".
**Impact:** a typo in any script ships. **Fix:** move file-deleting logic out of PowerShell into C# that the Linux test run can
execute against real folders; parse-check the remaining scripts with PowerShell on Windows before release
(`[System.Management.Automation.Language.Parser]::ParseInput`).

**H2 — Cleanup safety rules are enforced only inside PowerShell text.** `ActionCatalog.cs:173-204`. "Skip links", "leaf must be Temp",
"only files older than 2 days" are asserted by substring tests, never by deleting real files. The same rules would have to be
copied for every new cleaner. **Fix:** one tested C# cleaner shared by all cleanup actions (Stage 3).

### MEDIUM

**M1 — Two shipped fixes are missing from the root tree.** `src/E4GO.Core/Actions/ActionCatalog.cs:310` runs `winget list` without
`--accept-source-agreements`; stdin is closed by the runner (`ProcessCommandRunner.cs:50`), so a first-use terms prompt can never be
answered and the check fails or waits out its 3-minute limit. `ActionCatalog.cs:343-344` pipes `Test-Connection` straight into
`Format-Table`; with no replies it prints nothing and the run is reported `[OK]`. Both are fixed in the copy under `tools/src`, with
tests, but not in the root. The test count (125 here, 126 claimed) is the tell.
**Fix:** port both fixes and their tests into the root (Stage 2).

**M2 — A stale, diverged copy of the whole project lives in `tools/`.** `tools/src`, `tools/tests`, `tools/docs`, `tools/README.md`,
`tools/CHANGELOG.md`, `tools/E4GO.sln`, `tools/.gitignore`, plus a second copy of the batch file in `tools/tools/`. Five files differ
from the root in both directions (the root has Clean uninstall; the copy has the two fixes above). Anyone editing the wrong copy loses work,
which is how M1 happened. **Fix:** after M1 the root is a superset of the copy. The copy is not deleted here because that is the
owner's call; delete `tools/src`, `tools/tests`, `tools/docs`, `tools/E4GO.sln`, `tools/README.md`, `tools/CHANGELOG.md`, `tools/.gitignore`
and `tools/tools/`, and keep `tools/E4GO_v1.1.1.bat`.

**M3 — No global exception handling; a crash orphans running repairs.** `src/E4GO.App/App.xaml.cs:8-19` registers no
`DispatcherUnhandledException`, `AppDomain.UnhandledException` or `TaskScheduler.UnobservedTaskException` handler, and
`ProcessCommandRunner.cs:38-78` keeps no record of the processes it started. An unhandled exception closes the window with
nothing logged while `sfc` or `dism` keep running unattended, and the next launch cannot tell the user. **Fix:** log and report
unhandled exceptions; track started processes and stop them on exit (Stage 2).

**M4 — Backup without restore, and no verification.** `src/E4GO.Core/Storage/CleanUninstall.cs:32-64` writes a zip of the data folder
and returns a file count; nothing in the app reads a backup back (`grep -i restore src/E4GO.Core/Storage` finds nothing), and the
written zip is never re-opened to check it. A backup that has never been restored is a hope. **Fix:** verified settings backup and a
restore that validates the file before replacing anything and keeps a copy of the current settings (Stage 3).

**M5 — Output can arrive after the run has finished.** `ProcessCommandRunner.cs:53-54` starts the stdout and stderr pumps, and
`ProcessCommandRunner.cs:73-74` stops waiting for them after the 5-second grace period but never stops them. A child that keeps the pipe
open (a detached grandchild) can still deliver lines after `[CANCELLED]` or into the next action's output box. The grace period is a
`static readonly` field, so no test can reach this path quickly. **Fix:** close the output channel when `RunAsync` returns; make the
grace period injectable (Stage 2).

**M6 — Administrator handling stops at an error message.** `ActionExecutor.cs:57-60` returns "needs administrator rights" and
`MainWindow.xaml.cs:517-520` shows it; the user must find the separate "Restart as admin" button. `ElevationService.cs:33-44`
(`StartElevated`) is an unused, general-purpose "run anything elevated" helper that widens the attack surface for no benefit.
Also, a standard user who elevates with a different admin account gets that account's `%APPDATA%` and `%LOCALAPPDATA%` (settings, log,
"your temp folder"), and nothing in the confirmation says so. **Fix:** offer the elevated restart where the block happens; remove the
unused helper; name the exact folder in cleanup confirmations (Stages 2 and 3).

**M7 — Planned maintenance features do not exist.** Recycle Bin, thumbnail cache, browser caches, restore-point offers and settings
restore are unchecked in `docs/IMPLEMENTATION-PLAN.md` (Phase 3). Implemented in Stage 3.

### LOW

**L1 — Action log omits timing and failure reasons.** `ActionExecutor.cs:106,122,129,134`: `OK:` and `FAILED` lines carry no duration, and
"could not be started" omits the reason that is shown on screen. Add both (no output, no paths).

**L2 — The executor lets runner exceptions escape.** `ActionExecutor.cs:91`. The window catches them (`MainWindow.xaml.cs:525`), but the Core
contract is "always returns a result". Not reachable with the current runner; becomes reachable with in-process work (Stage 3), so it is
closed there.

**L3 — `ExecutableResolver` falls back to the bare name.** `ExecutableResolver.cs:24`. Today every caller passes a System32 tool, so
nothing is exposed; a future non-System32 name would be resolved from the application folder first. Documented, not changed.

**L4 — Clean uninstall trusts an environment variable for what it deletes.** `CleanUninstall.cs:86-97` builds
`<DOTNET_BUNDLE_EXTRACT_BASE_DIR>\<exe name>` and deletes it recursively. The exact paths are listed in the type-YES dialog, so the
user consents to what is shown. Not changed.

**L5 — Dead code.** `MainWindow.xaml.cs:30-37` (`_pages`), `ElevationService.cs:33-44` (see M6).

**L6 — Documentation drift.** README and CHANGELOG say 126 tests (125 exist), `docs/IMPLEMENTATION-PLAN.md` says 74. Updated in Stage 3.

**L7 — The confirmation dialog cannot scroll.** `ConfirmActionDialog.cs:25,32`: `SizeToContent.Height` with a 640 px cap and no
scroll viewer, so a long impact text is clipped. Keep new impact texts short (done); not changed.

**L8 — The confirmation prompt ignores cancellation.** `DialogConfirmationPrompt.cs:14`. Harmless while the dialog is modal.

**L9 — No CI definition, analyzers or `Directory.Build.props`.** The suite is a plain console runner (no NuGet, no IDE test discovery);
that is a deliberate trade for portability. Not changed.

**L10 — Action IDs are derived from titles.** `ActionDefinition.cs:108-110`. Renaming a title changes its ID, which will matter when
Favorites persist IDs. Deferred: becomes blocking the day Favorites ships.

**L11 — The executor does not serialise runs.** Only the UI prevents two actions at once. Deferred: becomes blocking when anything other than
the window can start an action.

## Architecture, dependencies, security

- **Architecture.** `E4GO.Core` (platform-neutral logic, tested) and `E4GO.App` (WPF, built in code). Dependencies point one way. The action
  catalog is data; adding an action needs no new UI. `MainWindow` is ~1,100 lines over three partial classes and mixes some flow logic
  (the uninstall read-only check) into the window; acceptable at this size.
- **Dependencies.** None beyond the .NET 8 shared framework. No lockfile needed. Nothing to audit for CVEs.
- **Security.** Arguments are passed as lists, never joined into a shell string; bare tool names are pinned to System32; the manifest requests
  `asInvoker` and elevation happens only on the user's request; no network code; no secrets; confirmations default to No and destructive actions
  need the word YES; read-only mode is enforced in `ActionExecutor`, not only in the UI. Remaining exposure: `settings.ini` is plain text
  writable by the user, so read-only mode is a safety switch and not a security boundary (by design, shared with the batch toolkit).

## Strengths (verified)

- 125 of 125 tests pass; tests cover gate, confirmation rules, executor outcomes, sequences, timeouts, runner cancel/timeout/stdin/encoding,
  settings round-trips including batch-file compatibility, log rotation and clean-uninstall quoting.
- The runner kills the whole process tree on cancel and timeout (`ProcessCommandRunner.cs:92-97`) and has real-process tests for both.
- Settings and backups are written to a temporary file and moved into place (`SettingsStore.cs:72-74`, `CleanUninstall.cs:42-56`).
- Logging never records output, collapses line breaks (no log forging) and rotates at 1 MB (`FileActionLog.cs:34,45-46`).
- Cleanup PowerShell skips links and requires the folder to be named `Temp` (`ActionCatalog.cs:173-190`).

## Remediation order

1. M1 (port two fixes) — minutes, high value. 2. M3, M5, M6, L1, L2 (runner, executor, app startup) — Stage 2.
3. H1/H2, M4, M7 (cleaner engine, new cleanup actions, restore-point offers, settings backup/restore) — Stage 3.
4. M2 and the PowerShell parse check on Windows — owner actions, listed in the final report.

## Status after Stages 2 and 3

"Passed" means the tests for it passed in the last run (148 of 148, before the maintenance features were added).
"Not compiled" means WPF code that no build has checked. Nothing has been run on Windows.

| ID | Status |
|---|---|
| H1 | **Open.** No PowerShell script has been run or parsed. The new cache cleanups are C#, but their tests have not been run. |
| H2 | **Partly fixed.** Thumbnail and browser cleanups share one C# cleaner (`Maintenance/FolderCleaner.cs`). The two temp cleanups stay in PowerShell: replacing them meant removing two existing tests, which was not permitted. |
| M1 | Fixed, passed. |
| M2 | Open, owner action (paths listed under M2). |
| M3 | Written, not compiled. |
| M4 | **Partly fixed.** Settings restore added (tests not run). Written .zip files are still not read back. |
| M5, L1, L2 | Fixed, passed. |
| M6 | Restart offer and helper removal written, not compiled. The temp cleanup confirmations still do not show the full folder path. |
| M7 | Written; its tests have not been run. |
| L5, L8 | Written, not compiled. |
| L6 | Fixed. |
| L3, L4, L7, L9, L10, L11 | Open, deferred. |
