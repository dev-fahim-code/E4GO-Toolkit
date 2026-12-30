# Release checklist

Pushing a `v*` tag makes CI build, test and publish `E4GO.exe` as a **pre-release**. Do not push the tag until the checks
above it are done.

## Prepare

- [ ] Version matches in both `.csproj` files under `src/` (`Version`, and `FileVersion` / `AssemblyVersion` in the app).
- [ ] `CHANGELOG.md` has the version's section with the release date in place of "not yet released".
- [ ] README version badge, warning box and screenshots match the version.
- [ ] `LICENSE` has a real year, not `[YEAR]`.
- [ ] The bundled .NET version is still [supported by Microsoft](https://dotnet.microsoft.com/platform/support/policy/dotnet-core).
- [ ] CI is green on `main`, with no `NU190x` package vulnerability warnings in the build step.

## Test on real Windows 10 and Windows 11

Use the `E4GO-win-x64` artifact from the CI run on `main`, on a test PC or virtual machine.

- [ ] Starts on a PC without .NET installed; every page opens, in light and dark theme.
- [ ] Every read-only check runs without red errors or blank output.
- [ ] Read-only mode blocks changes.
- [ ] winget: check, update one app, export and import, both normally and elevated.
- [ ] Elevate with your own account: per-user cleanups run. Elevate with another admin account: they are blocked.
- [ ] A normal start does not show the "different account" message (try a Microsoft or work account too).
- [ ] Adapter, Defender and installed-app checks work in Windows PowerShell 5.1.
- [ ] Change and restore DNS; check whether custom IPv6 DNS servers survive "automatic".
- [ ] Disabling Windows Update is refused; then run the Update reset.
- [ ] Both temp cleanups run and report sensible counts.
- [ ] Clean uninstall removes the data folder, the EXE and `%TEMP%\.net\E4GO`.

## Publish

- [ ] Tag the tested commit: `git tag v1.3.1 <commit>` then `git push origin v1.3.1`. The tag must match the app version.
- [ ] The release has `E4GO.exe`, `E4GO.exe.sha256`, `LICENSE` and `THIRD-PARTY-NOTICES.md`.
- [ ] Download the EXE from the release and check it against the `.sha256` file.
- [ ] Replace the generic release notes with the changelog section, listing what was and was not tested and that the EXE is unsigned.
- [ ] Untick "pre-release" only after the Windows tests above have passed.
