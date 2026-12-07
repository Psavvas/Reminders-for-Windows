# Release highlights

When a release adds a user-facing feature worth announcing, update the **What's new** dialog in `src/Reminders.WinUI/MainWindow.WhatsNew.cs` and advance `WhatsNewRevision` when the new highlights are ready to ship. Keep the revision unchanged for fixes that do not change the highlights.

Before tagging a release, verify that the dialog describes the changes being shipped. Replacing older highlights with current fixes also requires advancing the revision so returning users see the updated text.

Keep each highlight short and localize its resource keys in all bundled `Strings/*/Resources.resw` catalogs. Reuse the app's settings controls or link to the relevant settings page when a feature is configurable. Keep the dialog usable offline and leave sign-in, sign-out, or account migration to the user's explicit action.

Run the backend tests to check catalog parity and revision handling. When testing a release on Windows, open it against preferences from the previous release, dismiss the dialog, and reopen the app to check that it appears once. A fresh profile should start with the welcome flow.
