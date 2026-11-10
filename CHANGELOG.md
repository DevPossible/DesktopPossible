# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

DesktopPossible is a hard fork of
[Desktop Frames +](https://github.com/limbo666/DesktopFramesPlus). The pre-fork
release history is preserved in
[docs/upstream-version-history.md](docs/upstream-version-history.md).

## [Unreleased]

### Changed

- Windows Tweaks uses compact category groups and directly editable settings instead
  of per-setting cards with separate current/change values. Selections save immediately,
  show the actual configured choice, and offer inline undo.
- Redesigned Options with a resizable window, icon navigation, setting switches,
  choice chips, styled dropdowns, fields, tabs, sliders and scrollbars. Core pages
  and plugin editors share typography, spacing and visible control states.

### Fixed

- Tray menus retain their opening position through deferred size, DPI and location
  updates, including repeated openings and live content changes.
- Long plugin Options pages scroll vertically, and navigation captions wrap without clipping.
- Tray context menus remain beside the pointer on scaled displays, including when
  live menu updates change their size while opening.

### Added

- Four independent optional desktop plugins: Sticky Notes (colors, typography, checklists,
  reminders), Screen Capture (region/display/desktop/window review, PNG/clipboard/frame),
  Windows Tweaks (categorized settings with individual undo), and Themes & Backgrounds
  (gallery, component studio, image/slideshow/video/web/native app backgrounds, Windows
  colors, sounds, cursors and system fonts, with appearance recovery).

- What's New dialog with the complete bundled changelog, available from About and shown once
  when a new version starts. Its shared General/dialog preference defaults to enabled.
- Optional hardware monitoring with thermal status ranges, independent sampling intervals,
  charts, alerts, Pushbullet and optional elevated sensor access. Optional features are managed
  in Plugins/Features and each gets its own Options page.
- Per-frame title bar modes (Show, Show on hover, Hide), text-frame renaming, and border thickness
  from 0 to 99; a zero border hides the resize grip and disables sizing.

- Optional Desktop Widgets plugin: a library chooser with self-contained Calculator, Calendar,
  Contact card, Map and Web page controls; widget-owned options pages and a documented settings
  contract; custom library packages, isolated browser sessions, and its own Options page.

- MSI installer (`DesktopPossible-<version>-win-x64.msi`): installs to Program Files
  with a Start Menu shortcut and in-place upgrades; installed runs keep their data in
  `%LocalAppData%\DesktopPossible\Data`. The portable zip is unchanged.
- Text frames: bginfo-style live system information painted over the wallpaper
  (template tokens, fonts, colours, draw modes, refresh timer), with a starter
  System Info frame on the Default profile.
- Frame Edit Mode (tray toggle, off by default) gates moving, resizing and
  layering of frames; click-to-raise within the frame band.
- Send to Profile (copy/move a frame to another profile), Arrange Frames,
  an "Other" category for Arrange Now, grid-mode scroll/pan, transparent colours,
  a per-frame Title Bar Color, native Windows context menus on icons, and a
  configurable hover delay before a faded frame wakes.

- New application logo and icon set for the DesktopPossible brand.
- Root build and workflow scripts: `build.ps1`, `test-smoke.ps1`, `test-full.ps1`,
  `start-app.ps1`, `package.ps1`, and `create-release.ps1`.
- Conventional-commit version calculation scripts (`scripts/get-version.ps1` / `.sh`).
- Unit test project (`tests/DesktopPossible.Tests`) with headless-safe tests.
- GitLab CI pipeline that builds and tests on Windows, mirrors `main` and tags to
  GitHub, and publishes GitHub releases with a self-contained portable zip.
- Project documentation: `SECURITY.md`, `THIRD-PARTY-NOTICES.md`, `CLAUDE.md`,
  and a migration guide for upstream users.

### Changed

- Rebranded as **DesktopPossible**, a hard fork maintained by
  [DevPossible](https://devpossible.com); the executable is now
  `DesktopPossible.exe`. Existing profiles migrate automatically.
- Renamed the interim `DesktopFramesPossible` identity to **DesktopPossible**
  across the UI, docs, and update manifest. Installs of the interim build
  migrate automatically: the registry tree moves from
  `HKCU\SOFTWARE\DevPossible\DesktopFramesPossible` to
  `...\DevPossible\DesktopPossible`, the start-with-Windows Run entry is
  renamed, and the per-frame file store moves from
  `%LocalAppData%\DesktopFramesPossible` to `%LocalAppData%\DesktopPossible`
  (item paths are remapped on load; if both folders exist, neither is touched).
- Restructured the repository to the standard `src/` + `tests/` layout with a
  single solution (`src/DesktopPossible.sln`).
- Update/announcement manifest now served from this repository (`remote/`).
- Distribution is a self-contained single-file build; no separate .NET runtime
  install is required.

### Removed

- Upstream update channel, donation links, and upstream-specific branding.
