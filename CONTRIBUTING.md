# Contributing to Reminders for Windows

Bug reports, documentation improvements, translations, and code contributions are
welcome. Please follow our [Code of Conduct](CODE_OF_CONDUCT.md) when participating.
For a substantial feature or protocol change, open an issue to discuss the approach
before starting implementation.

## Reporting a bug

Open a [GitHub issue](https://github.com/Psavvas/Reminders-for-Windows/issues) with:

- The app name and version, Windows version, and architecture (x64 or ARM64).
- Steps to reproduce, expected behavior, and what actually happened.
- The interface style and theme for UI issues, plus a screenshot if useful.
- Relevant error messages or a short diagnostic log excerpt.

Remove personal note and reminder contents, account identifiers, credentials, and session
tokens from reports and screenshots. Report suspected vulnerabilities privately to
[hello@paulsavvas.com](mailto:hello@paulsavvas.com) rather than including sensitive
details in a public issue.

## Development setup

For website changes, follow the [website setup and checks](website/README.md).
The site runs locally with Bun on Windows, macOS, or Linux.

The app uses C#/.NET 8 and native WinUI 3. To build and run the UI, use Windows
with the .NET 8 SDK or newer. Visual Studio 2022 or newer with .NET desktop
development and Windows Application Packaging Project tools supports packaged
debugging. MSIX packaging also needs the Windows SDK tools.

Fork the repository if needed, clone your fork, and create a focused branch from
`main`. Run commands below from the repository root in PowerShell.

```powershell
.\scripts\check-prereqs.ps1
.\scripts\run-windows.ps1 -Demo
```

Demo mode uses in-memory sample reminders without opening the real cache or
connecting to iCloud. It is the preferred way to check UI changes. The separate
[local test account](docs/demo-account.md) provides persistent sample data.

For Visual Studio setup, isolated Debug data directories, and signing local MSIX
packages, see [Getting started](docs/getting-started.md). The native Windows UI
requires Windows; the account-free .NET test projects can also run on Linux.

For [Notes](Apps/Notes/README.md), use `Apps/Notes/Notes.Windows.sln`. Run `dotnet run --project Apps/Notes/tests/Notes.Core.Tests -c Release` for account-free checks. Changes in `Shared/` affect both apps, so run both suites.

## Finding the code

| Location | Purpose |
| --- | --- |
| `src/Reminders.WinUI/` | Native controls, layout, appearance, localization, and Windows services |
| `src/Reminders.Core/` | iCloud authentication, sync, reminder editing, cache, and outbox |
| `src/Reminders.Package/` | MSIX packaging project and manifest |
| `tests/` | Account-free backend, layout, and updater checks |
| `scripts/` | Build, packaging, and CI tools |
| `docs/` | User guides, architecture, validation, and protocol findings |
| [`website/`](website/README.md) | Astro pages, download links, changelog, and demo screenshots |

## Making changes

Follow the surrounding C# and XAML conventions and keep changes focused. Add or
update meaningful automated checks for changed behavior where practical. Keep
cache compatibility, offline edits, and queued uploads intact when changing sync
or storage behavior. Protocol changes should include evidence and account-free
fixtures where possible; see the [protocol findings](docs/protocol-findings.md).

For UI changes, check both **Windows (original)** and **Apple-style** under
Settings → General → Appearance → Interface style. Check light and dark themes,
narrow windows, keyboard navigation, and accessible labels. Use demo data in
screenshots. See the [frontend notes](docs/native-windows-frontend.md) for more
manual checks.

For user-visible text, update the English resource catalog at
`src/Reminders.WinUI/Strings/en-US/Resources.resw` and the corresponding entries in
the other language catalogs. Preserve resource keys and format placeholders, and
avoid hard-coded English in controls. The [translation instructions](README.md#updating-translations)
explain the optional translation service; editing checked-in catalogs does not
require it.

When changing dependencies, include the relevant NuGet lockfile updates for both
Windows architectures. Keep generated builds, caches, signing keys, and account
data out of commits.

## Checking your work

Run the account-free checks relevant to your change:

```powershell
dotnet restore .\tests\Reminders.Core.Tests\Reminders.Core.Tests.csproj --locked-mode
dotnet run --project .\tests\Reminders.Core.Tests\Reminders.Core.Tests.csproj -c Release --no-restore
dotnet run --project .\tests\AppUpdater.Tests\AppUpdater.Tests.csproj -c Release
```

On Windows, verify the native app build:

```powershell
.\scripts\build-windows.ps1 -Architecture x64 -LockedRestore
.\scripts\build-windows.ps1 -Architecture ARM64 -LockedRestore
```

If you intentionally changed dependencies, regenerate the affected lockfiles
before running a locked restore. Demo mode and mocked tests cannot prove live
iCloud interoperability. Describe any live checks separately and use a disposable
account for protocol validation. See [feature validation](docs/feature-validation.md)
and [security verification](SECURITY_AUDIT.md) for current coverage and limitations.

## Opening a pull request

Target `main` and describe the problem, resulting behavior, and validation you ran.
Include demo screenshots for visible changes when useful, and call out checks you
could not run. Link related issues and update documentation when behavior changes.

CI runs backend checks and Windows builds and packaging for x64 and ARM64. Review
the results and resolve failures before requesting a merge. The
[CI guide](docs/ci.md) explains the workflow and artifacts. Release tags, version
bumps, signing, and publication belong to the release process; ordinary
contributions do not need to publish a release.
