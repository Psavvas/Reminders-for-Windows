<div align="center">
<img src="src/Reminders.WinUI/Assets/icon-v2.png" width="112" alt="Reminders app icon">

# Reminders for Windows

**A native WinUI 3 client for iCloud Reminders, written in C#/.NET.**

[Website](https://remindersforwindows.paulsavvas.com/) · [Downloads](https://remindersforwindows.paulsavvas.com/#download) · [Changelog](https://remindersforwindows.paulsavvas.com/changelog/)

<a href="https://apps.microsoft.com/detail/9PH6GW0M6G86">
  <img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Get Reminders for Windows from the Microsoft Store">
</a>
</div>

Apple does not ship Reminders for Windows. This project provides an offline-capable
Windows client with background sync and due-date notifications. The UI and iCloud
engine run in one process. Apple-device verification opens Apple's sign-in page
in Microsoft Edge WebView2; the reminder interface uses native Windows controls.

> This independent project is not authorized, sponsored, endorsed, or otherwise
> approved by Apple Inc. It uses private, undocumented iCloud interfaces that may
> change or stop working without notice. Read [LEGAL.md](LEGAL.md) before use.

Read the [Privacy Policy](PRIVACY.md) for account data, iCloud syncing, local
storage, notifications, update checks, and removal instructions. The same policy
is available offline from the sign-in screen and **Settings → About → Privacy policy**.

## Two standalone Windows apps

| App | Get the app | Develop |
| --- | --- | --- |
| Reminders for Windows | [Microsoft Store](https://apps.microsoft.com/detail/9PH6GW0M6G86) · [GitHub releases](https://github.com/Psavvas/Reminders-for-Windows/releases/latest) | [Reminders.Windows.sln](Reminders.Windows.sln) |
| Notes for Windows | [Preview and setup](Apps/Notes/README.md#install-on-windows) · [Privacy](Apps/Notes/PRIVACY.md) | [Notes.Windows.sln](Apps/Notes/Notes.Windows.sln) |

Install either app or both. Each has its own sign-in, settings, storage, executable and uninstaller. Both compile the common iCloud document code and WinUI settings from [Shared](Shared). The sections below cover Reminders. See the [Notes guide](Apps/Notes/README.md) for editing, sync and sample notes.

## Develop in Visual Studio

Open **Reminders.Windows.sln** in Visual Studio 2022 or newer with .NET desktop
development and Windows Application Packaging Project tools installed. Select
**x64** or **ARM64** and set **Reminders.Package** as the startup project to debug
the MSIX application. Configure a local signing certificate in the packaging
project before deploying; no signing key is committed to this repository.

The solution contains the WinUI app, its C# backend library, the MSIX packaging
project, and account-free backend/updater tests. Existing SQLite caches and Windows
Credential Manager entries retain their formats and names.

## Repository layout

- `src/`: WinUI application, C# backend, and MSIX packaging project.
- `tests/`: account-free backend, layout, and updater checks.
- `scripts/`: development, build, packaging, and CI verification tools.
- `docs/`: setup, architecture, protocol findings, research, and release notes.
- [`website/`](website/README.md) contains the Astro website, screenshots, and Vercel configuration.

See the [documentation index](docs/README.md) for user guides, developer notes,
validation and protocol research.

To help with the project, read [Contributing](CONTRIBUTING.md) and our
[Code of Conduct](CODE_OF_CONDUCT.md).

## Quick start: demo mode

To test the installed app without an iCloud account, use the
[local test account](docs/demo-account.md) through the normal sign-in form.
Its sample reminders and edits are stored separately on this PC and never sync
to iCloud. The credentials are documented on GitHub only.

With the .NET 8 SDK or newer installed on Windows:

```powershell
.\scripts\run-windows.ps1 -Demo
```

Demo mode uses in-memory sample data, without opening the real cache or connecting
to iCloud. For a normal unpackaged development launch, omit `-Demo`.

Choose **Settings → General → Appearance → Interface style → Apple-style** for an alternate
three-pane layout with colored sidebar icons, circular completion controls, and
a rounded details form. **Windows (original)** switches back immediately. The
choice is saved on this PC, and both styles support **Match Windows**, **Light**,
and **Dark** under Theme. Demo-mode settings stay in memory.

## Before signing in

On first launch, a welcome screen introduces the app and lets you explore sample
reminders without an account. **Get started** opens a five-screen guide explaining this version's account setup:
iCloud Reminders enabled, two-factor authentication using an Apple device or a
trusted phone number for SMS codes, Advanced Data Protection off, web data access allowed, and account
setup/updated terms completed on iCloud.com. Turning Advanced Data Protection off
changes encryption protection for the whole iCloud account; the guide explains
that choice and links to Apple's help. The app does not inspect or change these
settings for you.

For **iCloud account region**, choose **China mainland** for an account using iCloud
operated by GCBD. That option uses `www.icloud.com.cn` and `setup.icloud.com.cn`.
Choose **All other countries and regions** for the worldwide iCloud service at
`www.icloud.com` and `setup.icloud.com`. Both use `idmsa.apple.com` for Apple
authentication and the CloudKit server returned for the signed-in account.
The app remembers the region with the signed-in account. Sync pending changes
and resolve conflicts before switching regions. [Apple’s iCloud guidance for China mainland](https://support.apple.com/en-us/111754) · [China-region fork](https://github.com/0Gemini/Reminders-for-Windows-cn)

Completion is remembered on this PC. Reopen the guide from the sign-in screen,
an error's **Review iCloud setup** button, or **Settings → Sync & storage → iCloud setup and
troubleshooting**. Error guidance preserves Apple's message and offers next
steps without guessing an unreported cause. Troubleshooting can copy the error
and open the actual diagnostic-log folder, including in a Store installation.
Opening or closing the guide does not send another verification code or restart
the current sign-in session.

After your first successful login, a short, skippable app tour introduces the
sidebar, search, new reminders, details, completion, and sync. Finishing or skipping
the tour is remembered on this PC. Replay it from **Settings → About → Take the app tour**.

## Build and package

```powershell
.\scripts\check-prereqs.ps1 -Msix
.\scripts\build-msix.ps1 -Architecture x64
.\scripts\build-msix.ps1 -Architecture ARM64
```

Packages are written to `dist-msix`. Windows requires a signed MSIX; use a
certificate whose publisher matches the package identity:

```powershell
.\scripts\build-msix.ps1 -Architecture x64 -CertificateThumbprint YOUR_THUMBPRINT
```

Visual Studio's **Create App Packages** command also builds the package from the
same checked-in manifest and assets. For Microsoft Store distribution, associate
the packaging project with the assigned Store identity. Package versions must
increase for upgrades. See [Getting started](docs/getting-started.md).

Portable builds remain available through `scripts/build-windows.ps1`; the optional
Inno Setup installer remains available through `scripts/build-installer.ps1` for
existing users. MSIX installations use Windows/Store package deployment for
upgrades. The app's GitHub updater executes installers only for Inno installations;
MSIX and portable builds show a release link.

## App updates

Installer builds check GitHub for updates on launch and every six hours while
running. A banner offers **Install and restart** when a newer stable release is
available. You can also use **Settings → About → Check for updates**. The app downloads
the matching x64 or ARM64 installer, checks its size and GitHub SHA-256 digest,
then upgrades the existing installation and reopens. Reminder data, queued
changes, preferences and sign-in credentials are kept. Save unfinished edits
before restarting. Failed checks never prevent normal app use.

After an update with new highlights, **What's new** opens once with a summary
and the settings for those features.

Install a build containing the updater once to enable it. Portable, development
and MSIX builds offer a link to the release instead of running an installer.

To ship a Reminders update, increase `<Version>` in the WinUI project and the MSIX version
in `src/Reminders.Package/Package.appxmanifest` together, commit the changes,
and push a matching tag (for
example `v1.0.0`). The tagged commit must be on `main`. CI creates a draft with
installers, portable ZIPs, and Store submission packages for both architectures. Review and publish
that draft as a stable GitHub release; drafts and prereleases are ignored by
the updater. Committing code alone does not distribute an update.

For Notes, update the WinUI version in `Apps/Notes` and push a matching `notes-vX.Y.Z` tag from a commit on `main`. The [Notes workflow](.github/workflows/notes.yml) builds its installers and portable ZIPs and creates an unpublished draft. Publish it with **Set as the latest release** unchecked so older Reminders clients keep their update channel. Notes releases never submit to the Reminders Store listing. A manual Notes build can run the side-by-side install and removal checks.

## What works

Choose the display language under **Settings → General → Appearance → App language**, save changes, and reopen the app. You can also follow your preferred Windows languages, with English as the fallback.

The app supports English, Simplified Chinese, Hindi, Spanish, Arabic, French, Bengali, Brazilian Portuguese, Indonesian, Urdu, Greek, German, and Italian. The first ten follow [Ethnologue’s 2026 worldwide ranking by total speakers](https://www.ethnologue.com/insights/ethnologue200/).

The Windows `.exe` setup asks which app language to install. A single-language install keeps that language and English. Choose **All languages** to switch among all 13 from Settings. To add languages later, run setup again. Silent upgrades retain the setup choice. For a silent install, pass `/APPLANGUAGE=de-DE` or `/APPLANGUAGE=all` with the usual Inno Setup silent flags. Portable and Store builds include all languages.

| Feature | Support |
|---|---|
| Lists and reminders | Read lists; read and write reminders |
| Subtasks | Nested display, expand/collapse and creation from task details ([behavior and validation](docs/subtasks.md)) |
| Titles, notes, due dates, priorities, completion and flags | Read and write |
| Smart lists | Today, Upcoming, All, Completed and Deleted |
| Search and sorting | Local SQLite queries |
| Tags | View and filter existing iCloud tags; manage tags in Apple Reminders ([research](docs/tag-sync-research.md)) |
| Repeated reminders | Create daily/weekly/monthly/yearly schedules; preserve supported repeats when completing |
| Sidebar list order | Saved on this PC across refreshes and restarts |
| Offline use | Cached reads; edits queue for upload |
| Automatic sync | Launch/return, after edits, and every minute by default; incremental list/tag/rule updates |
| Authentication | Apple-hosted device verification or native SMS, terms acceptance, saved trust tokens and cookies |
| Conflicts | Preserve local/remote versions; discard selected unsynced changes in Settings without clearing the cache |
| Windows integration | Native controls, theme, badges and due notifications |

Creating or changing lists is unsupported: CloudKit Web Services list records do
not propagate to Apple devices. **Sign in with an Apple device** opens Apple's
own sign-in page in an isolated WebView2 window, allowing Apple to handle its
current device-verification flow. Choose **Trust** when Apple offers it. The
trusted session is saved in Windows Credential Manager; Apple can still expire
or revoke it. App-specific passwords do not authenticate this Reminders service.
Custom repeat rules the app cannot safely advance must be completed on an Apple
device. Live Apple interoperability still requires account validation. See
[sign-in options](docs/authentication.md) and [protocol findings](docs/protocol-findings.md).

## Windows controls

Under **Settings → General**, choose a notification sound and the alert time
for all-day reminders. Individual alerts let you complete a reminder, snooze
for ten minutes, or get a new alert tomorrow at your all-day alert time.
Snoozing leaves the iCloud due date unchanged.

- Turn on **Keep running in the system tray when closed** to keep alerts and
  sync running after closing the window. Right-click the tray icon and choose
  **Exit Reminders** to quit. Automatic startup is optional on installed builds.
- Under **Windows integration**, enable **Quick add from any app**. Keep
  **Ctrl+Alt+R** or choose a modifier combination and a letter, digit, Space,
  or F1–F11. Use the reset button to restore the default. Save changes to
  apply the shortcut while Reminders is running.
- Press the shortcut and start typing. Add a date, time, repeat schedule,
  priority, flag or notes as needed. **Enter** saves, **Shift+Enter** adds a
  line in notes, and **Esc** closes quick add.
- In either creation window, try `Call the Doctor on 12/3 @ 4PM !!!`. Slash
  dates follow the Windows date order and use the next occurrence when the
  year is omitted. English weekdays, today, tomorrow, ISO dates and 12-hour
  or 24-hour times also work. A separate `!`, `!!` or `!!!` sets low, medium
  or high priority. Uncheck the preview to keep the literal title.
- Open **…** above the list for a calendar, bulk edits and **Ctrl+Z** undo.
  Bulk actions apply to selected open rows. Moving or completing a parent also
  affects its children. Rescheduling keeps existing local times. Undo covers
  the last completion or deletion in this session, except advancing repeats.
- Enable the overdue badge to show a count on the taskbar. On Windows 11
  with the MSIX app, add **Today** to the Widgets board and enable reminder
  titles in Settings. The widget shows the first four open reminders due by
  today, including overdue items. Open the app to sync newer iCloud changes.

## Recovering unsynced changes

Open **Settings → Sync & storage → Discard unsynced changes** to review tasks
with queued uploads or conflicts. Select only the tasks to recover: new tasks
that never reached iCloud are removed locally, and existing tasks are restored
from fresh iCloud copies. This does not delete tasks in iCloud or clear the rest
of the cache. Unselected edits and saved sign-in are preserved.

**Clear app cache** in the same section resets the entire local reminder cache
and downloads it again. It requires confirmation when uploads or conflicts
would be lost. **Settings → Account → Sign out** removes saved sign-in while
retaining cached tasks and queued edits for a later sign-in.

## Architecture

```text
Reminders.WinUI (C# / WinUI 3)
        | direct asynchronous calls and events
Reminders.Core (C# / .NET 8)
        +-- Apple SRP authentication and Windows Credential Manager
        +-- CloudKit records, text documents and sync/conflict handling
        +-- SQLite cache, durable outbox and notification planning
Reminders.Package (Visual Studio MSIX project)
```

Cache and account operations execute off the UI dispatcher. Local reads remain
available during network requests. Edits and outbox entries commit together;
upload acknowledgments preserve and rebase newer queued edits. Sync has bounded
responses, pagination and a ten-minute deadline. Timed reminders without a
time zone use the local clock. Reminders with an explicit time zone retain
their absolute timestamps. Repeats keep their scheduled clock time across
daylight saving changes.

Unpackaged data is under `%LOCALAPPDATA%\RemindersSync`; Windows may virtualize
LocalAppData for packaged installations. Passwords and session tokens remain in
Windows Credential Manager, never SQLite. Review logs before sharing. See
[the frontend notes](docs/native-windows-frontend.md).

## Updating translations

Edit the [English WinUI resource catalog](src/Reminders.WinUI/Strings/en-US/Resources.resw) and its translations when changing UI text. All 13 catalogs can be edited and built without a translation service.

To use [General Translation](https://generaltranslation.com/en-US/docs/cli/reference/formats/resx-files) for a future refresh, confirm the project has sufficient translation quota. In GitHub, set `GT_API_KEY` as an Actions repository secret and `GT_PROJECT_ID` as an Actions repository variable. Once the workflow is on `main`, open **Actions → Update translations → Run workflow** and select `main`. Download the `translated-resources` artifact from the successful run and extract it into the repository root to review the catalogs and any updated lockfile.

From the repository root, run the CLI with Node.js 20 or later:

```sh
npx --yes gt@2.28.5 translate --config gt.config.json --dry-run
```

To refresh translations, set `GT_PROJECT_ID` and `GT_API_KEY` for your General Translation project in your shell, then run:

```sh
npx --yes gt@2.28.5 translate --config gt.config.json --save-local
```

On the first run, review the generated strings against the existing catalogs. After the first download, `--save-local` syncs edits tracked by `gt-lock.json`. Run the backend tests below and commit the reviewed catalogs and the generated lockfile together. The Windows build packages the checked-in resources and works without General Translation credentials.

## Tests

```powershell
dotnet run --project .\tests\Reminders.Core.Tests\Reminders.Core.Tests.csproj -c Release
dotnet run --project .\tests\AppUpdater.Tests\AppUpdater.Tests.csproj -c Release
dotnet build .\src\Reminders.WinUI\Reminders.WinUI.csproj -c Release -p:Platform=x64
```

Tests are account-free and cover independent SRP vectors, credential chunk recovery,
Apple text documents, cache/outbox behavior, DST dates and mocked HTTP. Live iCloud
interoperability requires a disposable account; see [SECURITY_AUDIT.md](SECURITY_AUDIT.md).

## Credits

Maintained and published by [Paul Savvas](https://paulsavvas.com).
Apple and iCloud are trademarks of Apple Inc., registered in the U.S. and other
countries and regions. Windows is a trademark of Microsoft Corporation.
Product names describe compatibility only; this project is not affiliated with
Apple or Microsoft.
