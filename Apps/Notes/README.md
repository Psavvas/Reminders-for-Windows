<div align="center">
<img src="src/Notes.WinUI/Assets/Notes.png" width="100" alt="Notes icon">

# Notes for Windows

A native WinUI 3 app for iCloud Notes, built with C# and .NET 8.

[Install](#install-on-windows) · [Privacy](PRIVACY.md) · [Reminders for Windows](../../README.md)
</div>

**Early preview.** This independent app uses an undocumented iCloud interface. Apple does not sponsor or endorse it. Back up important notes and try the native editor with a disposable note before relying on it. The automated tests use sample data and simulated iCloud responses.

![The native Windows app showing folders, note previews and a sample trip plan](docs/images/notes.png)

[Apple-style view](docs/images/apple.png) · [Dark theme](docs/images/dark.png) · [Compact view](docs/images/compact.png) · [Compact editor](docs/images/compact-editor.png) · [Welcome screen](docs/images/welcome.png)

## Install on Windows

1. Open [Notes releases](https://github.com/Psavvas/Reminders-for-Windows/releases?q=notes-v). During preview, you can also sign in to GitHub and download the setup artifact from a successful [Notes build](https://github.com/Psavvas/Reminders-for-Windows/actions?query=workflow%3A%22Notes+for+Windows%22+is%3Asuccess).
2. Choose **Notes-for-Windows-x64-Setup.exe** for Intel or AMD, or **Notes-for-Windows-arm64-Setup.exe** for Windows on Arm.
3. Close Notes and run setup. It installs just Notes and keeps your existing profile.

**Settings → Check for Notes updates** checks GitHub for published Notes versions. Open the linked release to download an update.

The preview is unsigned, so Windows may show an unknown publisher warning. The app includes .NET and Windows App SDK. Apple sign-in needs the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

The separate artifacts without `-Setup.exe` are portable ZIPs. To use a portable copy, extract the entire ZIP and run `Notes.exe` with the neighboring files in place.

Use Windows 11 or Windows 10 version 1809 or later. Choose **Try with sample notes** for an account-free tour. Sample changes disappear when you leave the sample library. No iCloud connection is made in this mode.

## Choose your layout

The **Windows** layout opens by default, including after upgrading. Use the menu button to collapse the folder pane. **Settings → Interface style → Apple-style** switches to the rounded sidebar and gold toolbar. Both layouts use WinUI 3. Your choice is saved on this PC, separately from **Match Windows**, **Light** or **Dark**. You can switch layouts while editing a draft.

## Connect iCloud

Choose your iCloud account region, then **Sign in with Apple**. Complete sign-in and verification on Apple's page. Like Reminders for Windows, Notes switches back to the native library once it verifies your session and loads the note list. If your notes are visible on Apple’s page but the app hasn’t switched back, select **Continue in app**. If the connection fails, select **Try again**. If Apple requires web access approval or updated terms, follow the instructions on iCloud.com. You can also keep working directly on Apple's page.

The native library shows folders referenced by notes in your private iCloud Notes zone. Select a note to download its text. Search covers titles, previews, downloaded text and drafts. Pinning and sort order apply to this PC.

- **Edit** a note in one continuous writing area. The first line appears as the title, even if it wraps. Press **Enter** to start the body or **Backspace** at the start of the second line to join it with the title. Select, copy and paste text across both in one step. The heading style is local to Windows. Saving preserves supported formatting in the original iCloud note. For a note with a table, attachment, native checklist or unsupported data, use Apple’s editor to change the original. When the full text is available, **Edit a text copy** makes a separate local draft without formatting or attachments.
- **Write** a new note with **New note** or **Ctrl+N**. Creating from a folder puts it there. Other views use the default Notes folder. The list buttons add plain-text bullet or checkbox characters.
- **Save** explicitly to send a change to iCloud. Drafts are stored locally as you type. The app reads the note back before it clears the draft. If a save is interrupted, check iCloud before repeating it.
- **Refresh** to pick up changes from other devices or reconnect. A change on another device can block a save. In that case, refresh, review the iCloud version and save your draft as a copy or discard it.
- **Open iCloud Notes** for formatting controls, shared or locked notes, attachments, folder management, deletion and recovery. Features available there depend on Apple's web client. Native previews may omit formatting or attachments. The app does not unlock protected notes. When you open Apple’s editor from the library, it stays open until you choose **Return to Notes** or **Back**.
- **Settings** switches between light, dark and Windows themes. Signing out removes downloaded data and drafts for this account from this PC. Save any drafts you want to keep first.

| Shortcut | Action |
| --- | --- |
| Ctrl+N | New note |
| Ctrl+F | Search current folder |
| Ctrl+S | Save note |
| Ctrl+R | Refresh from iCloud |

## Develop

Clone the full repository so the `Shared` folder is available. From `Apps/Notes`, open `Notes.Windows.sln` in Visual Studio with the Windows SDK, WinUI and .NET 8 desktop development tools installed. Set **Notes.WinUI** as the startup project and select x64 or ARM64. For a portable build in PowerShell, run

```powershell
.\scripts\build-windows.ps1 -Architecture x64
.\dist\win-x64\Notes.exe --demo
```

To build the setup executable, install [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or later and run

```powershell
.\scripts\build-installer.ps1 -Architecture x64
```

Use `-Architecture ARM64` for the other target. Installers go under `dist\installers`. The account-free core tests run on any platform with the .NET 8 SDK.

```sh
dotnet run --project tests/Notes.Core.Tests -c Release
```

The Windows workflow installs the x64 app, verifies the Start menu shortcut, runs the installed app with `--demo --smoke`, and verifies removal. The test captures both layouts and the compact editor, switches styles with an unsaved draft, splits and rejoins the first line, checks blank lines and title styling, edits an existing note, creates and searches sample notes, and switches between locked and editable notes. The ARM64 job builds the installer without running it.

The theme, popup handling, build configuration and document codec draw on [Reminders for Windows](https://github.com/Psavvas/Reminders-for-Windows/tree/7bc3e760c95074e726583df274718874f9bb7c1f) (MIT, Paul Savvas). [Notes of Fruit's protocol notes](https://github.com/ericmigi/Notes-Of-Fruit#how-apple-notes-works-the-parts-that-matter) helped identify the Notes-specific CloudKit fields and folder lookups.
