# Privacy in Notes for Windows

This independent preview connects directly to Apple. It has no developer-operated sync service, advertising or analytics. Sample mode runs in memory without contacting iCloud.

## Sign-in and network

Apple handles credentials and verification in Microsoft Edge WebView2. The native client uses the profile’s iCloud cookies in memory to validate the signed-in session and contact the CloudKit service Apple identifies. The selected region uses icloud.com or icloud.com.cn. WebView2 may store cookies, history, cached web content and other site data in its own profile. Apple and Microsoft operate their respective online services under their own terms.

The native client requests note metadata, referenced folders and selected note contents, including during startup when reopening a library. Saving sends note content and metadata directly to Apple. Unsaved drafts are never automatically uploaded. Edits made on Apple's web page follow Apple's saving behavior.

Choosing **Check for Notes updates** contacts GitHub for public release information. The request includes the app version and your network address. No iCloud account details or note contents are sent to GitHub. Downloads open in your browser.

## Local data

The app stores its files under `%LOCALAPPDATA%\NotesForWindows`.

- Windows Data Protection (DPAPI, current user) protects the library file. It contains previews, opened documents, folder names, pins and local drafts, including original versions used to detect conflicts.
- Settings include theme, sort order, region, whether native saving is enabled and a numeric account identifier. The app uses this identifier to keep account data separate.
- WebView2 manages its own per-region browser profiles under `WebView2`.

Anyone with access to your signed-in Windows session may be able to open downloaded notes offline, even after your iCloud session expires. Copying text places it on the Windows clipboard, which can have its own history or synchronization settings.

## Removal

**Settings → Sign out** clears the current profile’s browsing data and removes the account’s local library, including unsaved drafts. This does not delete notes in iCloud. To remove all app data, including settings and any web profiles left from canceled sign-ins, close the app and delete `%LOCALAPPDATA%\NotesForWindows`. To uninstall, open **Windows Settings → Apps**, select **Notes for Windows** and choose **Uninstall**. This leaves local data in place. For a portable copy, remove the extracted program folder.
