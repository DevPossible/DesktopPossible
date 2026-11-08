# What's New

Open **About → What's New…** to read the complete changelog included with your installed build. The dialog works offline and does not require an optional plugin.

By default, it also appears on the first normal launch of a version you have not run yet, including the first launch after installing this feature. Restarting the same version does not show it again. Prerelease versions are distinct; a change only to build metadata (the commit hash after `+`) does not count as an update.

Disable **Show What's New on first run after an update** in **Options → General → Startup**, or use the identical checkbox at the bottom of the dialog. Both controls change the same setting immediately, across all profiles. Opting out keeps the About button available. Re-enabling does not replay the current version; it applies to the next different version.

The footer stays visible while the changelog scrolls. The dialog supports resizing, selectable text, headings, bullets, bold/code text and web links. HTML is displayed as text, never executed. The entire changelog is included, not just the latest section.

## Implementation and release packaging

`WhatsNew.cs` implements the version gate, startup lifecycle, shared checkbox and native WPF dialog. `SettingsManager` persists `ShowWhatsNewOnUpdate` (default true) and `LastWhatsNewVersion` in global `MasterOptions.json`. Startup runs after the application has created its frames; helper processes, duplicate launches and direct context-menu draw launches do not show or consume the dialog. Manual opening also records the current version.

The host project embeds the repository's full `CHANGELOG.md` and copies it beside the executable during builds/publish. The dialog reads the embedded copy so it remains available in single-file builds or if the external file is missing. ZIP releases include the external file, and the MSI installs it through its own component. Keep `CHANGELOG.md` current before building a release; an already-built executable's embedded notes do not change when the source file changes.

`WhatsNewTests` cover defaults and persistence, version normalization, opt-out/re-enable behavior, once-per-process startup, shared UI state, rendering and equality between embedded and shipped changelog contents. The host-only probe's `whatsnew <results-directory>` mode captures the real WPF layout and checks the footer remains visible. No browser runtime or network access is used by the dialog.
