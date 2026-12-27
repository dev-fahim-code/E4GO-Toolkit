# E4GO Toolkit

A Windows desktop toolkit for system diagnostics, maintenance, network troubleshooting, and common repair tasks. E4GO brings frequently used Windows tools into one focused interface, with clear explanations and safeguards before system changes.

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0D7377)
![.NET](https://img.shields.io/badge/.NET-8-512BD4)
![Language](https://img.shields.io/badge/language-C%23-239120)
![UI](https://img.shields.io/badge/UI-WPF-323232)

## Overview

- **Native Windows app:** C#, .NET 8 and WPF, with a resizable interface and light/dark themes.
- **Focused execution:** no background service, startup entry, scheduled task, or tray process.
- **On-demand elevation:** administrator access is requested only when a selected action requires it.
- **Safety first:** read-only mode, clear action descriptions, confirmation before changes, and an additional typed confirmation for destructive operations.
- **Action output and logging:** view command output while an action runs, cancel supported operations, and review the action log in Settings.

## Features

| Area | Capabilities |
|---|---|
| **Dashboard** | System summary and shortcuts to key sections |
| **System Information** | Windows and hardware details, graphics adapters, hotfixes, signed drivers, and installed applications |
| **Network Tools** | Adapter and connection diagnostics, ping and DNS tests, DNS presets/custom IPv4, DHCP restore, DNS backup/restore, IP renew, Winsock reset, and DNS cache flush |
| **System Repair** | SFC, DISM, guided repair, CHKDSK scan, and restore-point creation |
| **Cleanup & Optimization** | Temporary-file preview and cleanup, thumbnail cache, browser cache cleanup, and Recycle Bin management |
| **Updates & Packages** | Windows Update status and reset, winget app updates, and installed-app list export/import |
| **Processes & Services** | Process and service information, startup entry controls, and guarded service management |
| **Disk & Storage** | Drive and volume information and supported physical-disk health details |
| **Security & Defender** | Defender status and scans, firewall information, local administrator review, and security indicators |
| **Intrusion Check** | Review of listeners, startup entries, non-Microsoft scheduled tasks, selected process paths, and recent Defender detections |
| **Gaming & Crash Fix** | Recent application crashes/hangs, GPU and driver details, DirectX and Visual C++ information, shader-cache cleanup, and troubleshooting guidance |
| **Hardware Monitor** | On-demand CPU, memory, GPU, disk, and available temperature readings |

Some hardware readings depend on driver support. CPU temperature may require a third-party sensor driver; E4GO does not install one.

### Not yet implemented

- Files & Folders utilities
- Windows Tools shortcuts
- Search within the action log
- Desktop notifications
- Custom-folder Defender scans
- Continuous hardware monitoring

## Safety model

E4GO is designed to make system actions understandable and deliberate:

1. Diagnostic checks are read-only.
2. Actions that change Windows are identified and explained before they run.
3. Confirmation dialogs default to **Cancel**; destructive actions also require typing **YES**.
4. Read-only mode blocks actions that change the PC.
5. UAC elevation is requested only when needed.
6. Restore-point creation is offered before selected repair and reset operations.
7. DNS settings are backed up per adapter before changes.
8. Cleanup operations are limited to their intended cache or temporary folders and skip linked folders/files where supported.

Security and intrusion findings are indicators for further investigation, not proof that a PC is compromised. E4GO does not disable antivirus or other security protections.

## Requirements

### Run the application

- Windows 10 or Windows 11.
- The .NET 8 Desktop Runtime is required for framework-dependent builds. A self-contained publish includes the runtime.

### Build from source

- .NET 8 SDK.
- Visual Studio 2022 with the **.NET desktop development** workload, or the .NET CLI.
- Internet access for the initial NuGet restore. The WPF application uses [WPF UI 4.3.0](https://github.com/lepoco/wpfui) (MIT license).

## Getting started

Clone the repository:

```powershell
git clone https://github.com/dev-fahim-code/E4GO-Toolkit.git
cd E4GO-Toolkit
```

Restore and run:

```powershell
dotnet restore .\E4GO.sln
dotnet run --project .\src\E4GO.App\E4GO.App.csproj
```

## Run tests

The Core test project uses a lightweight console test runner and does not require a separate test framework:

```powershell
dotnet run --project .\tests\E4GO.Core.Tests
```

Run a subset by including part of a test name:

```powershell
dotnet run --project .\tests\E4GO.Core.Tests -- Gate
```

The runner returns a non-zero exit code when a test fails. Tests that require Windows or PowerShell are reported as skipped when those requirements are unavailable.

## Publish a self-contained executable

Run the following on Windows:

```powershell
dotnet publish .\src\E4GO.App\E4GO.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

The executable is generated at:

```text
src\E4GO.App\bin\Release\net8.0-windows\win-x64\publish\E4GO.exe
```

For Windows on ARM64, replace `win-x64` with `win-arm64`.

## Project structure

```text
E4GO-Toolkit/
├── src/
│   ├── E4GO.App/          # WPF application and user interface
│   └── E4GO.Core/         # Actions, safety rules, execution, and services
├── tests/
│   └── E4GO.Core.Tests/   # Core logic and integration-oriented tests
├── docs/                  # Audit, implementation, and integration notes
├── E4GO.sln
└── README.md
```

## Current status

The repository is at **version 1.3.0**. The current UI redesign and merged feature set have been built and checked in a Linux/.NET 8 development environment, but the application has **not yet been validated on physical Windows 10 or Windows 11 systems**. Windows-specific behavior, UAC flows, hardware readings, and real system-changing operations still need testing on supported Windows machines before a production release.

See the [changelog](CHANGELOG.md) for version history and [integration report](docs/INTEGRATION-REPORT.md) for verification details and known limitations.

## License

No license file is currently included in this repository. Unless a license is added, the default copyright rules apply and reuse or redistribution is not automatically granted.
