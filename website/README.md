# Reminders and Notes for Windows website

[remindersforwindows.paulsavvas.com](https://remindersforwindows.paulsavvas.com/)
uses Astro, Bun, and the Vercel adapter. The site and the two Windows apps
build independently from the same checkout.

| Page | Landing page | Changelog | Privacy |
| --- | --- | --- | --- |
| Reminders | `/reminders` | `/changelog/` | `/privacy/` |
| Notes | `/notes` | `/notes/changelog/` | `/notes/privacy/` |

The home page at `/` introduces both apps. Existing links to `/#download`,
`/#help`, and `/#features` open the shared sections. Each app page has its own
`#download` section, screenshots and FAQ.

## Develop locally

Use [Bun](https://bun.sh/) 1.4.x. The exact version used in CI is pinned in
[package.json](package.json). From the repository root, run

```sh
cd website
bun install --frozen-lockfile
bun run dev
```

Open the local URL printed by Astro. Run the following checks from `website/`
before submitting a change.

```sh
bun run test
bun run check
bun run build
```

The [Website workflow](../.github/workflows/website.yml) runs these checks for
changes to the site or its shared files. The build produces a Vercel function
for the app pages, home page and changelogs, plus static files under
`.vercel/output/static/`.

## Deploy on Vercel

Use the existing Vercel project to keep its domains and deployment history.
Connect it to `Psavvas/Reminders-for-Windows` with production branch `main`.
Set **Root Directory** to `website`, enable **Include source files outside of
the Root Directory in the Build Step**, and select the **Astro** preset.
[vercel.json](vercel.json) configures the install command, build command, and Bun
runtime. Make sure builds also run when the shared files below change.

No environment variables are required. Set `SITE_URL` to the public HTTPS URL
to override Vercel's production URL for canonical links. If anonymous GitHub API
limits become a problem, set `GITHUB_TOKEN` on the server with read access to
public release metadata.

## Shared files

- The [Reminders policy](../PRIVACY.md), [Notes policy](../Apps/Notes/PRIVACY.md)
  and [shared legal notice](../LEGAL.md) at `/legal/` are rendered at build time.
- The [Reminders](../src/Reminders.WinUI/Assets/icon-v2.png) and
  [Notes](../Apps/Notes/src/Notes.WinUI/Assets/Notes.png) icons are served at
  `/reminders-icon.png` and `/notes-icon.png`.
- The [Notes sample screenshots](../Apps/Notes/docs/images) are served under
  `/previews/notes/`.

Edit these originals and rebuild the site to publish changes.

## Release updates

The site reads the [shared GitHub release feed](https://github.com/Psavvas/Reminders-for-Windows/releases)
and selects stable releases by tag. Use `vX.Y.Z` for Reminders and `notes-vX.Y.Z`
for Notes. Keep the GitHub **Latest** designation for Reminders so installed
clients continue to find updates. Each changelog lists up to 12 releases of
its app. Drafts and prereleases are excluded.

The home and product pages link to x64 and ARM64 installers and portable ZIPs
by exact asset name. The [Reminders](../docs/ci.md) and
[Notes](../.github/workflows/notes.yml) builds produce these files.
Until the first Notes release, the Notes download panel points to successful
preview builds. Downloading preview artifacts requires a GitHub account.

Vercel caches a successful feed for 10 minutes and refreshes in the background.
Publishing a release requires no site rebuild. If the API is unavailable, the
pages link directly to GitHub and retry after one minute.

## Screenshots and assets

The Reminders gallery shows [v1.4.0](https://github.com/Psavvas/Reminders-for-Windows/releases/tag/v1.4.0)
demo sessions. To refresh it on Windows, run `Reminders.exe --demo` and capture
Today, Upcoming, All reminders, Task details, and New reminder at both window
sizes. Save the PNGs in [public/previews/](public/previews/) with the `-compact`
suffix for narrow windows. Check the dimensions and alt text in
[AppPreview.astro](src/components/AppPreview.astro).

The Microsoft Store badge comes from the
[Microsoft PowerToys repository](https://github.com/microsoft/PowerToys/blob/5978d89540f19caa708bf30a3c0511e7a1c88d34/doc/images/readme/StoreBadge-dark.png).
