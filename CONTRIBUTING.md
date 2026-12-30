# Contributing to E4GO Toolkit

## Report a bug or suggest a feature

Open an [issue](https://github.com/dev-fahim-code/E4GO-Toolkit/issues/new/choose) and pick a template. Search first, and
remove user names, computer names and IP addresses from pasted output. Security problems go through
[SECURITY.md](SECURITY.md), not an issue.

## Development setup

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Windows to build and run the app. The `E4GO.Core` library and its tests also run on Linux.
- PowerShell: Windows PowerShell 5.1 on Windows, `pwsh` elsewhere. Without it, script tests are skipped.

```powershell
dotnet build E4GO.sln -c Release
dotnet run --project tests/E4GO.Core.Tests -c Release
```

## Submit a pull request

1. For anything larger than a small fix, open an issue first so the approach can be agreed.
2. Branch from `main` and keep the change to one topic.
3. Add or update a test in `tests/E4GO.Core.Tests`. The runner has no test framework package: mark methods with `[Test]`.
4. Run the build and tests above. CI runs them again on Windows.
5. Describe what you tested on real Windows, or say that you did not.

## Rules for changes that touch Windows

- Every change to the PC is an `ActionDefinition` that runs through `ActionExecutor`, with an honest risk level and impact text.
- Text a user typed, or read from a file, is never pasted into a script. Validate it, then quote it with `PowerShellLiteral`.
- Scripts never download or run code that did not ship with the app.
- Deletions name an exact folder and never follow links.
- Do not add a package unless the change cannot reasonably be made without it.

By contributing you agree that your work is released under the [MIT License](LICENSE).
