# Desktop plugins

Enable each feature separately in **Options → Plugins/Features**. **Sticky Notes**, **Screen Capture**, **Windows Tweaks**, and **Themes & Backgrounds** each have their own assembly and Options page. They do not require one another, Widgets, or Monitoring. Enable loads immediately; disable takes effect after restart. Saved data remains available when a plugin is disabled.

## Sticky Notes

Open **Sticky Notes → New note**, or use **New sticky note** in a frame menu. The notes library shows color cards and searches names and contents. The editor separates writing from appearance and reminders; Save commits the draft and Cancel discards it.

- Choose a paper color, installed font and size; use the normal frame controls for title bar mode, border, position, pinning and visibility.
- Enable **Show as checklist** to turn each line into a checkbox. `[x]` marks a completed line; `[ ]` marks an incomplete line. Checkboxes save immediately.
- Pick a date and local 24-hour time for a reminder, or clear the date to remove it. Reminders are checked every 15 seconds while the note's profile is active and DesktopPossible is running. A past-due reminder appears when that profile next becomes active. Each scheduled reminder is delivered once; rescheduling permits a new delivery.
- Notes are stored in their profile's frame JSON and survive restarts, frame exports and backups. Deletion uses the existing deleted-frame backup flow. Text is plain text, up to 100,000 characters; no embedded HTML is executed.

## Screen Capture

Choose **Region**, **Desktop**, a **Display**, or an **Application window**. An optional delay gives you time to arrange the screen. Options hides during capture. Region capture lets you drag in any direction across the virtual desktop; Escape cancels.

Review the result before choosing **Save PNG**, **Copy image**, or **Create image frame**. The review window scales the preview without resizing the saved pixels. Captures remain in memory unless you explicitly save or create a frame; no upload or capture history is created. Closing review discards an unsaved capture. Files save through a temporary file and replace only the path chosen in the Save dialog.

Application capture depends on the target's support for Windows `PrintWindow`; protected video and some GPU-rendered apps may produce blank images. Use Region for these. Capture does not bypass protected content or the secure UAC desktop. Images are limited to 100 megapixels to avoid excessive allocation. This feature captures still images, not screen recordings.

## Windows Tweaks

Search or filter by **Start & taskbar**, **File Explorer**, or **Context menus**. Settings appear as compact rows grouped by category. The dropdown shows the configured value; selecting a different value saves it immediately. **Windows default** means no override is set, and choosing it removes the override. An unrecognized value appears as **Custom Windows value** until you choose an option. Opening, searching and filtering the page never changes a setting. Windows-version checks disable inapplicable controls. Available settings include Start alignment, Task View, taskbar search, filename extensions, hidden files, compact Explorer spacing, Explorer's initial location and a classic-context-menu compatibility override.

The classic context menu is marked **Experimental**: Windows builds can ignore the override. Start alignment is separate from moving the taskbar to another screen edge. DesktopPossible does not replace the Windows shell. Some changes require reopening Explorer or signing out; it never forcibly restarts Explorer.

Before writing a value, the plugin saves its original value (including whether it existed) in `WindowsTweaksUndo.json`. **Undo** appears beneath changed settings and restores the value from before your first change, even after repeated edits. If another app or Windows changed it in the meantime, undo stops rather than overwriting the new value. **More options (⋯) → Forget undo history** keeps the current value and discards the corresponding history. Cancelled confirmations and failed writes reload the actual configured selection; errors appear beside the affected setting. Disabling the plugin does not undo applied Windows settings.

## Themes & Backgrounds

The gallery offers starter designs, search, full-theme/background-only filtering, duplication, editing, import and export. **Create theme** opens the studio's **Overview**, **Background**, **Colors**, **Sounds**, **Cursors** and **Fonts** tabs. Saving adds a design to the library without changing Windows.

**Apply theme** applies the background plus the components checked in Overview. **Background only** leaves colors, sounds, cursors and fonts untouched, even if the saved theme includes them.

### Background types

| Type | Controls and behavior |
|---|---|
| Solid color | Hex entry or color picker; applies to the desktop. |
| Image | Local PNG/JPEG/BMP/TIFF; all displays or one connected display; Center, Tile, Stretch, Fit, Fill or Span. |
| Slideshow | Up to 500 selected images, shuffle, interval of 10–86,400 seconds. Windows manages playback across the desktop. |
| Video / MP4 | MP4/M4V using WebView2's supported codecs; automatic loop, mute, volume, fit or spanning, optional pause on battery/full-screen apps. H.264 MP4 is recommended. WMV availability depends on browser codec support. |
| Web app | HTTP(S) page or local HTML with assets in the same folder, no address bar; optional mute and battery/full-screen suspension. |
| Windows app | Launch a selected local EXE with optional arguments and embed its own window behind desktop icons. Requires explicit confirmation each launch. |

Windows wallpaper fit and background color are global settings, even when changing an image on one monitor. Video supports Center, Stretch, Fit, Fill and Span; Tile uses Fill. Web apps fill each selected display; native apps span the selected area. Windows images/slideshows persist after DesktopPossible exits. Live backgrounds exist only while the plugin runs.

Web backgrounds use a separate WebView2 browser-data directory outside exported settings. They have no host-object or message bridge; popups, downloads and device permission requests are blocked. A local page can access its mapped asset folder. Use a dedicated folder for a background app. Desktop icons remain above live backgrounds; these are display surfaces, not interactive replacements for widget frames.

Live backgrounds run in a separate helper at the desktop application's normal user permissions, isolating Explorer's process-DPI changes from the main app. Video and web backgrounds require Microsoft Edge WebView2 Runtime. Native background apps run with the same user permissions. Use purpose-built visual apps that create their own window; apps that hand off to an existing process cannot be hosted. Only the newly launched process is owned by the plugin, and it is terminated when the background stops or the app exits. Native apps are not suspended by the video/web power-saving controls. Imported themes never launch an EXE on import or at startup.

**Startup & background behavior → Resume my live background** resumes a saved video/web background after launch, default off. Native apps require Apply and confirmation for each run. **Stop live background** closes live surfaces and disables resume. Explorer restarts can remove its wallpaper host; reapply the background to reconnect. An unsupported desktop host produces an error rather than putting an app above your working windows.

### Full-theme components

- **Colors:** Windows app/system light or dark mode, accent color, transparency and accent on window borders. Applications that draw their own theme may not follow Windows.
- **Sounds:** assign local WAV files to supported Windows events, preview audio, set an event silent, or keep its existing sound. Unconfigured events stay unchanged.
- **Cursors:** choose CUR/ANI files per role, preview on hover, or keep the existing role.
- **Fonts:** select an installed family and 6–24 point size for classic Windows captions, menus, status text, message boxes and icon labels. This does not replace system font files or force modern apps to use a different font.

**Restore Windows appearance** restores the snapshot taken before the first theme change. Registry values changed elsewhere are protected from overwrite. Restoring wallpaper and fonts is an explicit request to return those components to the snapshot. A failed apply attempts to restore its immediate previous Windows settings; a prior live background must be reapplied. If Windows refuses recovery, the on-disk recovery data remains for retry.

### Theme files and portability

Definitions live in `Data/Themes/<id>.theme.json`. Export saves a versioned JSON definition referencing local assets; it does **not** bundle or copy image, video, sound, cursor, HTML or executable files. Keep source assets in a stable location; when moving to another computer, copy the assets and update their paths in the studio.

Import accepts `.theme.json` and Windows `.theme` text files. Windows import reads supported wallpaper/fit/background color, app mode, cursor and sound entries. It does not execute screensavers, load unsigned `.msstyles`, install fonts, or unpack `.themepack`/`.deskthemepack` archives. Unsupported Windows theme sections remain outside this importer; review the imported design before applying. Native Windows theme resource-string names become a generic editable title.

Recovery journals and startup preferences are machine-specific. `ThemeRecovery.json`, `ThemeSettingsUndo.json`, `ThemePreferences.json` and `WindowsTweaksUndo.json` are excluded from portable full exports and ignored on import, so another machine's registry snapshots are not restored or its live background started. Library definitions and note content remain exportable.

## Developer notes and validation

Projects: `DesktopPossible.Notes`, `.Capture`, `.Tweaks`, `.Themes`. All implement host API v1 and stage a separate `Plugins/<name>` payload. Of these four plugins, only Themes carries WebView2. `FeatureUi` supplies a small shared visual vocabulary; `FeatureJson` provides bounded JSON reads and atomic writes; `UserSettingsJournal` provides per-user registry undo with an injected adapter and allowlist. No plugin initializes from discovery.

`ProcessBackground` owns a `--desktop-background-host` subprocess, communicating through a current-user-only named pipe with bounded JSON, startup timeouts and parent-exit cleanup. The helper creates native Forms/WebView2 surfaces before attaching them to Explorer; WPF remains in the Options UI. The generated video player accepts only its own fixed-origin ready/error messages. General web backgrounds have messaging disabled. Windows app backgrounds are launched only after explicit parent-side consent. No command takes elevation and a missing helper plugin cannot fall through to normal startup.

Theme Windows integration uses [`IDesktopWallpaper`](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-idesktopwallpaper), [`SystemParametersInfo`](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow), and the documented [Windows theme format](https://learn.microsoft.com/en-us/windows/win32/controls/themesfileformat-overview). Live surfaces use Explorer's version-dependent WorkerW arrangement; that portion is a compatibility integration, not a guaranteed Windows API contract. See [SetParent DPI restrictions](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setparent).

Run `dotnet test tests/DesktopPossible.Tests -c Release`. `DesktopFeaturesTests` and `ThemeTests` exercise persistence, validation, coordinate mapping, PNG encoding, reminder delivery, registry conflicts, theme component boundaries, rollback and application-launch consent with injected native adapters.

The host-only probe `desktop <Plugins directory> <results directory>` checks dynamic discovery/loading, real WPF layouts, native font/wallpaper reads and fixture-window capture. `desktop-live` uses an isolated HTML page, a generated `fixture.mp4` in the results directory, and its own `desktop-fixture` child app to test the actual helper, navigation/video playback, desktop embedding and cleanup. Run live probes at ordinary user integrity, matching the app. They do not apply wallpaper, colors, fonts, sounds or cursor settings. Screenshots and output stay in the ignored verification directory.
