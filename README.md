# E4GO Toolkit

A native Windows maintenance and troubleshooting application, being rebuilt from the original E4GO batch toolkit.

## Confirmed project decisions

- Windows 10 and Windows 11
- C# / .NET 8 / WPF
- Administrator elevation only when a specific action requires it
- Single self-contained EXE for distribution
- Resizable standard Windows window with minimize, maximize, restore and close controls
- Theme:
  - Background: `#212121`
  - Panels: `#323232`
  - Accent: `#0D7377`
  - Highlight: `#14FFEC`
- No startup registration, background service, scheduled task or tray process

## Current status: Version 1.3.0

Implemented:
- WPF application and solution
- Dark theme and requested color palette
- Standard resizable Windows window and native window controls
- Sidebar navigation for all planned feature areas
- Dashboard summary for computer name, Windows edition/build, CPU, installed memory and architecture
- **Safety framework** (`E4GO.Core`): every action is declared with a risk level (read-only / changes / destructive) and runs through one gate: read-only mode, administrator check, confirmation, run, log
- **Confirmations that default to No**: actions that change the PC show a plain-language impact dialog (Cancel is the default button); destructive actions also require typing YES
- **Read-only mode** (Settings): blocks every action that changes the PC, enforced in the executor and not only in the UI. The setting is shared with the batch toolkit (`settings.ini`)
- **Live output with Cancel**: processes run without a console window, output streams into the page as it arrives, and Cancel (or an optional per-action time limit) stops the whole process tree. Standard tools are started from System32 so a look-alike file next to the app cannot run elevated
- **Restart as administrator** button: elevation happens only when you choose it; actions that need admin rights say so and offer the restart
- **Action log** (viewed in Settings): `%APPDATA%\E4GO\glowup.log` records which actions ran and how they ended (never their output); it can be turned off or cleared in Settings
- First action that changes the PC: **Network Tools > Flush DNS cache** (confirmation + administrator)
- **System Repair** actions: SFC scan and repair, DISM check / scan / restore image health, a **guided repair** (DISM restore, then SFC, stopping if the first step fails), a read-only-style **CHKDSK scan** and **Create a restore point** (confirmation + administrator, no time limit; use Cancel to stop)
- **Updates & Packages**: Windows Update services, pending restart check, available app updates (winget) and **Reset Windows Update components** (hard to undo: type YES; the old cache folders are renamed, never deleted)
- **Cleanup & Optimization**: preview old temp files, then delete old files from your temp folder or the Windows temp folder (only files untouched for 2 days; type YES)
- **Cache and Recycle Bin cleanup** (same page): delete the thumbnail cache; preview browser caches and clear Edge, Chrome, Firefox or Brave one at a time (cache only, so you stay signed in; the browser must be closed); preview and empty the Recycle Bin (type YES)
- **Restore-point offer** before the Winsock reset, SFC, DISM restore health, guided repair and Windows Update reset (you can create one, skip or cancel)
- **Settings backup and restore** (Settings): `settings.ini` as a .zip; a restore validates the file and keeps a copy of the current settings
- **Gaming & Crash Fix**: recent application crashes and hangs from the Windows event log; GPU detection and driver details; official NVIDIA / AMD / Intel driver links (shown as text); DirectX information (dxdiag); Visual C++ runtime detection; shader cache preview and cleanup (confirmation); overlay troubleshooting; DDU guidance. Nothing is downloaded or installed
- **Security & Defender** additions: Defender protection summary, a read-only Windows security audit with recommendations, Defender quick and full scans and stopping a running scan (confirmation + administrator). No security setting is ever changed
- **Hardware Monitor** page: one-off readings of CPU, memory, GPU, disk usage and temperatures, plus a combined snapshot. Unavailable readings are labelled; CPU temperature needs a third-party sensor driver, which the app does not install
- **Network Tools** repairs: **Release and renew IP address** (confirmation + administrator) and **Reset Winsock and TCP/IP** (cannot be undone: type YES; administrator; restart required afterwards)
- **Clean uninstall** (Settings): optional backup of the settings and action log as one .zip, then removal of the data folder, the program file and its temporary unpack folder (type YES; not available in read-only mode). The data folder is shared with the batch toolkit, so its `settings.ini` and log are removed too
- **Network management** (Network Tools): adapter details, DNS connectivity test, ping/latency test, and a DNS panel: Cloudflare, Google, Quad9, AdGuard or custom IPv4 DNS on one selected adapter, back to automatic (DHCP), with per-adapter DNS backup/restore. Virtual adapters are hidden until you ask for them
- **Windows management**: startup entries on/off (nothing is deleted) and service start/stop/restart/startup type, with core and security services protected (Processes & Services); update ticked apps and export/import the installed app list with winget (Updates & Packages)
- Operational read-only modules:
  - System information: OS/hardware, graphics adapters, Windows hotfixes, signed drivers and installed applications
  - Network: IP configuration, adapters, TCP connections, saved Wi-Fi profile names, DNS and connectivity check
  - Processes/services: highest-memory processes, running services and startup entries
  - Disk/storage: local drive space, volumes and supported physical-disk health information
  - Security: Defender status, Windows Firewall profiles and local administrator members
  - Intrusion check: listeners, startup entries, non-Microsoft scheduled tasks, user-writable-path processes and recent Defender detections
- Module output shown inside the app; results are not written to disk automatically
- Optional **Save result** button to export the currently displayed diagnostic result to a text file; saving only occurs when the user chooses a location

Not implemented:
- File utilities (**Files & Folders**) and **Windows Tools** (their pages are placeholders)
- Search in the action log, desktop notifications, custom-folder Defender scans
- Backup of anything other than the app's settings and per-adapter DNS settings
- Live (continuous) hardware monitoring; AMD/Intel GPU temperature and CPU temperature
- Validation on real Windows 10/11 PCs (see `docs/INTEGRATION-REPORT.md` for what was and was not run)

Checks are read-only. Everything that changes the PC is marked, asks first with a default of No, and is blocked in read-only mode: network repairs and DNS changes, System Repair, Windows Update reset, temp / thumbnail / browser / shader cache cleanup, Empty Recycle Bin, startup entries, services, winget update and import, and Defender scans. Clean uninstall and settings restore (Settings) touch only the app's own files and confirm in the window. The WPF intrusion overview is a quick indicator review, not the full event-log report in the batch toolkit. Security audit items are indicators, not proof of compromise. Some Windows details may be unavailable without elevation or where drivers do not expose them.

## Requirements

- Windows 10 or Windows 11
- To run the published app: the .NET 8 Desktop Runtime (not needed for a self-contained publish)
- To build: the .NET 8 SDK. The first restore downloads [WPF UI](https://github.com/lepoco/wpfui) 4.3.0 from nuget.org, the app's only NuGet dependency (MIT licence, © Leszek Pomianowski and WPF UI Contributors)
- Visual Studio 2022 with the .NET desktop development workload, or the .NET 8 SDK CLI

## Solution layout

- `src/E4GO.Core` — platform-neutral logic: action model, gate, confirmation rules, process runner, settings, log, catalog
- `src/E4GO.App` — the WPF shell (windows, pages, dialogs)
- `tests/E4GO.Core.Tests` — dependency-free test runner for `E4GO.Core` (no NuGet packages needed)

## Run the tests

```powershell
dotnet run --project .\tests\E4GO.Core.Tests
```

Pass part of a test name to run a subset, for example `dotnet run --project .\tests\E4GO.Core.Tests -- Gate`. The exit code is non-zero if any test fails. Tests that need PowerShell or a real Windows PC are reported as SKIP, not as passed, when that is missing. The process-runner tests start real programs (`cmd.exe` on Windows).

## Run from source

```powershell
dotnet restore .\E4GO.sln
dotnet run --project .\src\E4GO.App\E4GO.App.csproj
```

## Publish a single self-contained EXE

Run on Windows:

```powershell
dotnet publish .\src\E4GO.App\E4GO.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Output:
`src\E4GO.App\bin\Release\net8.0-windows\win-x64\publish\E4GO.exe`

For Windows ARM64, publish with `-r win-arm64`. For broad x64 Windows 10/11 PCs, use `win-x64`.

## Safety principles

1. Read-only checks must not change system configuration.
2. Explain every system-changing action before running it.
3. Ask for confirmation before destructive operations.
4. Request UAC only for the selected action that needs elevation.
5. Back up configuration before risky repairs or resets.
6. Preserve the user's current power plan and other settings unless explicitly changed.
7. Security audit findings are indicators, not proof of compromise.
8. Never recommend disabling antivirus as a generic game-crash fix.
9. Do not add startup persistence, background services or hidden scheduled tasks.
10. Every change goes through `ActionExecutor`: read-only mode and administrator checks first, then a confirmation whose default is No (destructive actions need the word YES), then the run, then the log. The two Settings operations on the app's own files (clean uninstall, settings restore) confirm in the window instead.

## Feature preservation

Remaining stages will map the original batch toolkit features into dedicated modules: guided repair, cleanup, package updates, process/service controls, file tools, Windows shortcuts, game crash troubleshooting and settings. System-changing actions will be implemented separately from the read-only checks and will require clear previews/confirmations.
