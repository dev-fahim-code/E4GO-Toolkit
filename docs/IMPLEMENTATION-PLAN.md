# Implementation plan

> Historical planning notes. Some ticked items were later removed (the Power actions and the Action History page), and
> a ticked item was not necessarily tested on Windows. For the current state see the [README](../README.md) and
> [changelog](../CHANGELOG.md).

## Phase 1 — Foundation (complete)
- [x] .NET 8 WPF solution
- [x] Requested theme and resizable native window
- [x] Navigation for every major module
- [x] Dashboard hardware/OS summary
- [x] On-demand elevation helper

## Phase 2 — Read-only inventory (initial modules implemented)
- [x] System and hardware summary
- [x] Graphics adapters, signed drivers and installed updates
- [x] Installed applications inventory
- [x] Network adapters, IP/DNS configuration and TCP connections
- [x] Saved Wi-Fi profile names without exposing stored passwords
- [x] Disk inventory, free space, volumes and supported health information
- [x] Process, service and startup inventory
- [x] Defender and firewall status
- [x] Read-only security indicator overview
- [x] Recent application crash events (Gaming & Crash Fix page; not yet run on Windows)
- [ ] Windows 10 and Windows 11 runtime validation

## Phase 2b — Safety framework (implemented in 1.2.0; WPF compiles; not yet run on Windows)
- [x] Action model with risk levels, admin flag and impact text
- [x] Single execution path: read-only mode, administrator check, confirmation, run, log
- [x] Confirmation dialog (Yes/No default No; destructive actions need YES)
- [x] Read-only mode setting shared with the batch toolkit
- [x] Streaming process runner with Cancel, optional time limit and System32 pinning
- [x] Restart as administrator
- [x] Action log and Action History page, Settings page
- [x] Core logic covered by automated tests (320: 317 pass, 3 need Windows)
- [x] Windows `dotnet build` and manual click-through of the WPF layer (reported working)

## Phase 3 — Guided maintenance
- [x] SFC and DISM actions (System Repair page; not yet run on Windows)
- [x] Guided repair sequence (DISM restore, then SFC; not yet run on Windows)
- [x] CHKDSK online scan (no repairs; not yet run on Windows)
- [x] Windows Update troubleshooting: services check, pending restart check, reset components (not yet run on Windows)
- [x] Cleanup with preview and confirmation for the two temp folders
- [x] Recycle Bin, thumbnail cache and browser cache cleanup (not yet run on Windows)
- [x] Create restore point action
- [x] Offer a restore point before risky actions; settings backup and restore (not yet run on Windows)
- [x] Startup app and service management (not yet run on Windows)

## Phase 4 — Network and package tools
- [x] Flush DNS cache (first changing action)
- [x] IP renew/release and Winsock/TCP-IP reset (not yet run on Windows)
- [x] DNS settings: providers, custom, automatic, test, backup/restore (not yet run on Windows)
- [x] winget: list available upgrades (read-only)
- [x] winget: install selected updates (not yet run on Windows)
- [x] Export/import package lists (not yet run on Windows)

## Phase 5 — Gaming and power
- [x] GPU/vendor detection and official driver links (not yet run on Windows)
- [x] VC++/DirectX checks (not yet run on Windows)
- [x] Crash log viewer, overlays and shader-cache cleanup (not yet run on Windows)
- [x] Power plan switching, shut down, restart, sleep (not yet run on Windows)
- [x] Safe DDU guidance with recovery safeguards

## Phase 6 — Security audit and publishing
- [x] Full read-only security report with access limitations clearly reported (not yet run on Windows)
- [x] On-demand Defender quick/full scans (not yet run on Windows)
- [x] Hardware monitor page: CPU, memory, GPU, disk, temperatures (not yet run on Windows)
- [x] Action history and settings
- [x] Clean uninstall in Settings: backup, then removal of the data folder, program file and unpack folder (not yet run on Windows)
- [ ] Favorites
- [ ] Further tests (UI and Windows runtime), documentation, accessibility and Windows 10/11 validation
- [ ] Single-file self-contained publishing
