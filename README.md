<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="src/E4GO.App/Assets/e4go-logo-dark-mode.png">
    <img src="src/E4GO.App/Assets/e4go-logo-light-mode.png" alt="E4GO" width="300">
  </picture>
</p>

<h1 align="center">E4GO Toolkit</h1>

<p align="center">
  <b>Windows maintenance and troubleshooting in one native app that asks before it changes your PC.</b>
</p>

<p align="center">
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0D7377">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8.0-512BD4">
  <img alt="WPF" src="https://img.shields.io/badge/UI-WPF%20%2B%20WPF%20UI-323232">
  <img alt="Version 1.3.1" src="https://img.shields.io/badge/version-1.3.1-0D7377">
  <img alt="Pre-release" src="https://img.shields.io/badge/status-pre--release-orange">
</p>

<p align="center">
  <a href="#features">Features</a> ·
  <a href="#safety-model">Safety model</a> ·
  <a href="#build-and-run">Build and run</a> ·
  <a href="#architecture">Architecture</a> ·
  <a href="#known-limitations">Known limitations</a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/01-dashboard.png">
    <img src="docs/screenshots/08-dashboard-light.png" alt="E4GO Toolkit dashboard" width="900">
  </picture>
</p>

> [!WARNING]
> **Pre-release software.** Version 1.3.1 has not been validated on real Windows 10 or 11 PCs. Try it on a test machine or virtual machine first.

## Why E4GO

Windows repair, cleanup and diagnostic tools are spread across terminals, control panels and settings pages. E4GO brings them into one window, shows their output live and labels every action that changes your system.

- **You stay in control.** Changes need confirmation, and read-only mode blocks them entirely.
- **Admin only when needed.** The app starts as a standard user; you choose when to restart it as administrator.
- **Nothing lingers.** No startup entry, background service, scheduled task or tray process.
- **No telemetry.** The network is used only by the tools you run, such as winget, ping and DISM.
- **Live output with Cancel**, plus optional export of results to a text file.
- **Dark and light themes** that follow your Windows setting.

## Features

| Area | What you can do |
|---|---|
| **System Information** | View Windows and hardware details, graphics adapters, recent updates, drivers and installed apps |
| **Network Tools** | Inspect adapters and connections, test DNS and latency, flush DNS, renew IP, reset Winsock and TCP/IP, switch DNS provider (Cloudflare, Google, Quad9, AdGuard, custom or automatic) |
| **System Repair** | Run SFC, DISM, a guided DISM + SFC repair and a CHKDSK scan; create a restore point |
| **Updates & Packages** | Check pending restarts, update selected apps with winget, export and import your app list, reset Windows Update components |
| **Cleanup & Optimization** | Clear old temp files, thumbnail cache, Edge / Chrome / Firefox / Brave caches and the Recycle Bin |
| **Processes & Services** | See top processes, switch startup entries on or off, manage services (core and security services are protected; Windows Update and other key services cannot be disabled) |
| **Disk & Storage** | Check drive space, volumes and physical disk health |
| **Security & Defender** | Review Defender, firewall and administrator accounts, run a security audit, start or stop Defender scans |
| **Intrusion Check** | Review listeners, startup entries, scheduled tasks and suspicious process locations (read-only) |
| **Gaming & Crash Fix** | Read recent crash events, check GPU drivers, DirectX and Visual C++ runtimes, clear shader caches |
| **Hardware Monitor** | Take one-off CPU, memory, GPU, disk and temperature readings |
| **Settings** | Read-only mode, action log, settings backup and restore, clean uninstall |

**Planned:** *Files & Folders* and *Windows Tools* appear in the app as placeholders.

## Screenshots

<table>
  <tr>
    <td width="50%"><img src="docs/screenshots/02-network-tools.png" alt="Network Tools page"><br><sub><b>Network Tools</b>: checks and labelled repairs</sub></td>
    <td width="50%"><img src="docs/screenshots/03-system-repair.png" alt="System Repair page"><br><sub><b>System Repair</b>: SFC, DISM and CHKDSK</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/screenshots/04-cleanup.png" alt="Cleanup page"><br><sub><b>Cleanup</b>: preview first, then delete</sub></td>
    <td width="50%"><img src="docs/screenshots/07-confirm-dialog.png" alt="Type YES confirmation dialog"><br><sub><b>Destructive actions</b> require typing YES</sub></td>
  </tr>
</table>

<sub>Screenshots are preview renders made under Wine on Linux. Fonts and window borders differ on Windows.</sub>

## Safety model

Every action declares a risk level and runs through a single gate.

| Risk level | Label in the app | Before it runs |
|---|---|---|
| Read-only check | *(none)* | Runs directly |
| Changes the PC | `Changes PC` | Confirmation that defaults to not running |
| Destructive | `Hard to undo` | You must type `YES` |

- **Read-only mode** is enforced in the core executor, not just hidden in the interface.
- **A restore point is offered** before the Winsock reset, SFC, DISM restore, guided repair and Windows Update reset.
- **DNS settings are backed up** per adapter before each change.
- **Cleanups are conservative.** Temp cleanup only removes files unchanged for 2 days and does not follow folder links.
- **Windows system tools run from System32**, so a look-alike file beside the app is not picked up.
- **The app never looks winget up on PATH.** It is started from Microsoft's App Installer package.
- **Another administrator account cannot clean your files by mistake.** If you elevate with a different account, per-user changes are blocked.
- **Browser and thumbnail cache cleanup checks where a folder really leads**, and refuses system folders and other users' profiles.
- **Security checks never change security settings.** A Defender scan can still quarantine or remove what it detects.

## Build and run

Pre-release builds of `E4GO.exe` are on the [Releases page](https://github.com/dev-fahim-code/E4GO-Toolkit/releases). To build from source instead, follow the steps below.

### Requirements

- Windows 10 or Windows 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), or Visual Studio 2022 with the **.NET desktop development** workload
- Internet access for the first restore ([WPF UI](https://github.com/lepoco/wpfui) 4.3.0 from nuget.org)
- winget, for the app update features

### Run from source

From the repository root:

```powershell
dotnet run --project .\src\E4GO.App\E4GO.App.csproj
```

### Publish a single self-contained EXE

```powershell
dotnet publish .\src\E4GO.App\E4GO.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Output: `src\E4GO.App\bin\Release\net8.0-windows\win-x64\publish\E4GO.exe`

Use `-r win-arm64` for Windows on ARM. The EXE is not code-signed, so SmartScreen is likely to warn when you run a downloaded copy.

### Run the tests

```powershell
dotnet run --project .\tests\E4GO.Core.Tests
```

`dotnet test -c Release` runs the same tests. Add part of a test name to run a subset, for example `-- Gate`. The exit code is non-zero if a test fails. Tests that need PowerShell or a real Windows PC are reported as `SKIP` when unavailable.

## Data and privacy

E4GO keeps its data in `%APPDATA%\E4GO`:

| File | Contents |
|---|---|
| `settings.ini` | Read-only mode and logging preferences |
| `glowup.log` | Which actions ran and how they ended, never their output. Can be turned off or cleared |
| `dns-backups.json` | Previous DNS settings for each adapter |

**Settings > Clean uninstall** can back up your settings and log, then remove the data folder and the program.

## Architecture

```mermaid
flowchart LR
    UI["E4GO.App<br/>WPF pages and dialogs"] --> EX["ActionExecutor<br/>(E4GO.Core)"]
    EX --> G["Read-only and<br/>admin checks"]
    G --> C["Confirmation<br/>(changes only)"]
    C --> R["Run"]
    R --> L["Action log"]
```

```text
E4GO.sln
├── src/
│   ├── E4GO.Core/          Platform-neutral logic: actions, gate, process runner, storage
│   └── E4GO.App/           WPF interface: pages, dialogs, theming
├── tests/E4GO.Core.Tests/  Dependency-free test runner
├── tools/                  Original E4GO batch toolkit
└── docs/                   Plans, reports and screenshots
```

Actions are defined in `src/E4GO.Core/Actions`, separately from the interface, so they can be tested without a window. All changes to Windows go through `ActionExecutor`.

## Known limitations

- Hardware readings are one-off, not live. CPU temperature needs a third-party sensor driver, which the app does not install. AMD and Intel GPU temperatures are not available.
- Intrusion Check and the security audit show indicators, not proof of compromise or compliance.
- Driver download links are shown as text.
- If you elevate with a different administrator account, per-user changes are blocked, previews show that account's folders, and its settings (including read-only mode) apply. winget updates and imports are not blocked and run under that account.
- Not yet checked on Windows: whether switching DNS back to automatic also resets the adapter's IPv6 DNS servers.
- The batch toolkit in `tools/` shares `settings.ini` and the log with the app, but **does not enforce read-only mode**.

## Documentation

- [Changelog](CHANGELOG.md)
- [Implementation plan](docs/IMPLEMENTATION-PLAN.md)
- [Integration and testing report](docs/INTEGRATION-REPORT.md)

## Credits and license

- [WPF UI](https://github.com/lepoco/wpfui), MIT License, © Leszek Pomianowski and WPF UI Contributors
- The batch toolkit incorporates BetterCMD (MIT License)

No license has been chosen for this project yet.
