# Frame title bars

A border thickness of **0** hides the border and corner resize grip and disables resizing. The compact two-digit input accepts **0–99** and shows **Frame hidden / sizing disabled** next to zero. The frame's contents remain visible. Restoring a visible border restores resizing and the grip when Frame Edit Mode is enabled; locked frames and automatically sized text frames remain non-resizable.

All frame types support the per-frame `TitleBarMode` property: `Show`, `ShowOnHover`, or `Hide`. The user-visible label is “Show on hover”. Missing or unrecognized values retain legacy behavior: text frames hide the header; other frame types show it. The property travels with the existing JSON frame record through saves, profile changes, backups, and exports.

`FrameTitleBar` resolves that setting and attaches one controller to each frame window. Show reserves the existing docked header space. Hide collapses it. Hover keeps the title element measurable but removes its reserved height with a negative bottom margin, raises it above the contents, and switches opacity and hit testing on pointer enter/leave. This avoids content movement and geometry writes while hovering. The header stays usable while its context menu is open or its inline editor has keyboard focus. Closing or reattaching releases event handlers; the controller table uses weak window keys.

A rolled-up frame always shows its title, whatever the mode, because the rolled-up strip has room for nothing else and double-clicking the title is how it opens again. The saved mode is unchanged and applies again when the frame rolls down. Text frames are excluded because they size themselves to their text.

The controller never changes border color or thickness. Text frames now honor those settings independently of Edit Frames Mode. Their size calculation includes actual borders and a permanently shown header; a hover header is an overlay. Hidden text retains its previous click-through behavior outside edit mode. Show/hover text accepts pointer input, and hover uses a nearly transparent background so the whole frame can reveal its header.

Customize has the same three choices for every frame type. Its Apply/Save path persists the setting and refreshes the current window. The frame context menu provides the same choices for quick recovery when the header is hidden. Inline renaming temporarily reveals the header and restores the saved mode on completion or cancellation. Existing bulk customization continues to exclude text frames so generic tint/icon settings do not overwrite their wallpaper-style configuration.

`FrameTitleBarTests` covers all frame-type defaults, malformed settings, JSON round trips, three-mode layout, unchanged content geometry on hover, border independence including zero thickness, menu interaction, live mode changes, repeated attachment, text edit-mode styling, and Customize's save/cancel boundary. Run:

```powershell
dotnet test tests/DesktopPossible.Tests/DesktopPossible.Tests.csproj -c Release --filter FullyQualifiedName~FrameTitleBarTests
```

Validation (2026-11-06): 21 focused tests and all 772 regression tests passed. Release build completed with zero warnings/errors. An isolated WPF probe rendered Show, idle/active hover, and Hide with zero border, checked unchanged content position across hover, and exercised live refresh from a frame record. Text sizing increased by the measured header plus both borders (32px header + 3px top/bottom border in the probe). These checks used synthetic frames without saving user settings. The single-file win-x64 package was published with the existing dependencies.
