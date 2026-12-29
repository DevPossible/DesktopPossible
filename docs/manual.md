# DesktopPossible User Manual


<div style="width:20%; margin: auto;">


</div>


## Overview

DesktopPossible is a powerful desktop organization tool that creates virtual "Frames" on your desktop, allowing you to group and organize icons in a clean and convenient way. Think of Frames as visible containers that help you organize your desktop shortcuts, files, and folders into logical groups.

---

## Getting Started

### What's New after updates

The complete bundled changelog is available from **About → What's New…**. It opens once on the first normal launch of a new version by default. Change **Show What's New on first run after an update** in General or at the bottom of the dialog. See [What's New](whats-new.md).

### Options appearance and navigation

Options uses an independently scrollable navigation rail and content area. Resize
the window from its edges; long section names wrap. General, Style & FX and other
settings use trailing switches for on/off choices, sliders with exact numeric
values, and dropdowns for named choices. Keyboard focus, selected choices and
disabled controls have distinct states. Plugin pages and their editors share the
same control styling; desktop frame appearance remains independently configured.

### System Requirements

- Windows 10 or Windows 11
- The download is self-contained (.NET 10 is bundled); Desktop Widgets and video/web backgrounds in Themes require Microsoft Edge WebView2 Runtime.


### First Launch

When you first start DesktopPossible, the application will:

1. Create necessary basic configuration files
2. Add itself to the system tray

---

## Core Features

### Optional desktop plugins

Enable **Sticky Notes**, **Screen Capture**, **Windows Tweaks**, and **Themes & Backgrounds** individually in **Plugins/Features**. Each adds its own Options page. See the [desktop plugins guide](desktop-plugins.md) for the notes library, capture workflow, reversible Windows settings and theme studio, including live background requirements and theme component support.

### 1. Creating Frames

**What are Frames?**
Frames are containers on your desktop that group related shortcuts and files together. You can think of them as boxes that keep your desktop organized.

**frame Types:**

- **Web Widget Frames**: Interactive websites or HTML/JavaScript apps. Enable Desktop Widgets in Options → Plugins/Features, then configure frames in its own Options page. See the [desktop widgets guide](desktop-widgets.md).

- **Frames (Data Frames)**: Regular containers for shortcuts targeting files or folders and web links
- **Portal Frames**: Special Frames mirroring the contents of folders, with navigation, filters and an Explorer-style Details view
- **Image Frames**: Frames that display a picture (pasted, or copied from / linked to a file)
- **Text Frames**: Chromeless live text drawn straight onto the wallpaper, with tokens such as `{ComputerName}`, `{IP}`, `{CPUUsage}`, `{RAMUsage}`, `{Uptime}`, `{Date}`, `{Time}`, `{Profile}` (managed from Options → Text Frames)
- **Monitoring Frames**: Hardware readings as numbers, bars, gauges, or history charts, with per-reading update intervals and configurable alerts (managed from Options → Monitoring). See the [hardware monitoring guide](hardware-monitoring.md).

**How to Create a frame:**

1. The first two Frames are created automatically on first run. Look on the top left corner of your screen.
2. From there, the heart ♥ menu offers *New Frame*, *New Portal Frame*, *New Image Frame*, *New Text Frame*, and *New Monitoring Frame*.
3. Optionally enable *Show 'New Frame' in Desktop Context Menu* (Options → General) and draw a rectangle on the desktop where the frame should go.

**Moving and resizing frames:** frames are locked in place by default. Turn on **Edit Frames Mode** (tray menu, or right-click a frame) to move and resize them, then turn it off again.

**Rename a frame:**

- CTRL + Click the frame title (or right-click the frame → *Rename Frame*). Type your preferred name and click out of the edit area to finish.

### 2. Adding Items to Frames

**Adding Shortcuts:**

- Drag and drop existing desktop shortcuts, folders, or files into any frame. This will generate automatically a shortcut for the target.

A profile keeps one icon per backing file or matching shortcut launch action. Paste and categorization skip existing items. With *Keep framed items on the Desktop* on, desktop shortcuts that match a framed icon are hidden along with it; they reappear when you remove the item from its frame or quit. Dropping a match from File Explorer moves the framed icon to the frame you dropped on. If the framed icon cannot move (its frame is locked, you held `Ctrl`, or *Keep framed items on the Desktop* is off), a message tells you which frame holds it. Shortcuts that use different arguments, working folders, or launch settings are kept separate. To change which frame holds an item, use **Move to...**.

  **Supported types**

- Shortcuts (.lnk files)
- Web links (.url files), shortcuts targeting web sites or links from web browsers
- Folders and directories
- Document files
- Network targers

### 3. Moving Items Between Frames

**Using the Move Dialog:**

1. Right-click on any item in a frame
2. Select "Move to..." from the context menu
3. Choose the destination frame from the hierarchical list
4. Confirm the move operation

**Using Copy Item:**

1. Right-click on any item in a frame
2. Select "Copy Item" from the context menu
3. Switch to the destination profile, then right-click a frame and select "Paste Item"

Pasting an item already present in the current profile is skipped.

---

## Customization Options

### 1. frame Appearance

Access frame customization by right-clicking on a frame title bar and selecting "Customize...":
This will show the Customize frame window.



**frame Settings:**

- **Custom Color**: Choose from 13 preset colors (Red, Green, Teal, Blue, Bismark, White, Beige, Gray, Black, Purple, Fuchsia, Yellow, Orange) or Transparent; leave on Default to follow the global colour (and Chameleon mode)
- **Override default transparency**: per-frame tint instead of the global Frame Tint
- **Focus Hotkey**: a key combination that brings this frame to the front
- **Custom Launch Effect**: Customize the effect on icon click. See Launch Effects below
- **Border Color**: Customize the frame border appearance
- **Border Thickness**: Adjust border width (0–5 pixels; 0 removes the border)

**Title**

- **Title Text Color**: Change frame title color
- **Title Bar Color**: Colour the title bar independently of the frame body
- **Title bar mode**: **Show**, **Show on hover**, or **Hide**, available for Data, Portal, Image, Text, and Monitoring frames. Hover shows the header over the contents without moving or resizing them. Hide removes the title bar and its buttons, while preserving the configured border. Set **Frame Border Thickness** to **0** for a frameless look. You can also change the mode directly from the frame's right-click menu → **Title bar mode**.
- **Title Text Size**: Small, Medium, or Large
- **Bold Title Text**: Make frame titles bold

**Icons**

- **Icon Size**: Tiny (24px), Small (32px), Medium (40px), Large (48px), Huge (64px)
- **Icon Spacing**: Adjust space between icons (0-20 pixels)
- **Text Color**: Color for item labels
- **Disable Text Shadow**: Remove shadow effects from text
- **Grayscale Icons**: Convert all icons to grayscale ()

### 2. Launch Effects

When you click on items in Frames, choose from these visual effects:

- **Zoom**: Items grow before launching
- **Bounce**: Items bounce up and down
- **FadeOut**: Items fade away
- **SlideUp**: Items slide upward
- **Rotate**: Items spin before launching
- **Agitate**: Items shake vigorously
- **GrowAndFly**: Items grow and fly off screen
- **Pulse**: Items pulse with light
- **Elastic**: Items stretch elastically
- **Flip3D**: Items flip in 3D space
- **Spiral**: Items spiral outward
- **Shockwave**: Creates a shockwave effect
- **Matrix**: Matrix-style digital rain effect
- **Supernova**: Explosive light effect
- **Teleport**: Items teleport with particle effects


## Change Icon Order

Hold down the CTRL button and drag the icon to its new position within the frame.


## Customize Shortcuts

You can check and change the icons properties by right clicking the icon and selecting "Edit..."

In the edit window you can set name, target path, arguments and icon for the shortcut. Note: The program supports ico, exe and dll files as icon sources. 



## Manage Invalid Shortcuts

The icons on the Frames which are targeting files and folders are getting continuously checked for target validity. If target is missing or it is not accessible an icon indicate that this shortcut is not functioning, so you can check the target and fix it or delete the dead shortcut. You can right click on this icon and select "Remove".   

**Clear Dead Shortcuts:** If you want to remove all dead shortcuts within a frame with just one move right click on the frame and select "Clear Dead Shortcuts"



## Convenient Usage Functions

**Hide frame**: Right click a frame an select "Hide frame". This sets the frame as hidden and the number of hidden Frames increases ion the tray icon. To show the frame again you can use the tray icon context menu where the hidden Frames are shown as items on "Show Hidden Frames" menu

**Peek Behind**: Right click a frame and select "Peek Behind". The frame hides for 10 second to help access the desktop behind the frame. This feature is helpful if for some reason you need to see behind the frame for a short time. A count down timer is shown in place.

**Hide/Unhide All Frames**: Double click the tray icon. All Frames will toggle. Note: This function doesn't change the status of hidden Frames with teh above mentioned "Hide frame" function.

**Rollup/RollDown a frame**: Double click on frame title. The frame will roll up into its title; double click the title again to roll it back down. Options → Style & FX → *Idle Auto-Roll* can do this automatically after a period of inactivity.

**Frame Lock**: Click the lock icon in the top-right corner of the frame to pin its position and size; the move handle next to it drags the frame, and the pin keeps it on top of other windows. Rollup/Rolldown is still available when locked. Note that all frames are unmovable unless **Edit Frames Mode** is on.

**Content Lock**: Right-click → "Lock (prevent changes)" stops accidental edits — an Image frame refuses new pictures, and Data/Portal frames refuse drops.



## Advanced usage

Right clicking any shortcut the following usage options are available:
**Run as Administrator :** Executes the target program using administrator rights. Note: This uses also the passed arguments on the icon.

**Always run as Administrator :** Marks the shortcut to be executed using administrator rights on each launch. Note: This uses also the passed arguments on the icon.

**Copy Path -> Folder Path** : Copies the target folder path

**Copy Path -> Full Path** : Copies the target file path

**Open target folder** : Open target folder in file explorer



## Import/Export Frames

Click on the heart ❤️ menu and select "Export this frame" to export a frame into a  *.frame file.  The file is written to the "Exports" subfolder of the data folder (see File Locations).
To import a frame exported previously click on the heart ❤️ menu and select "Import a frame", browse for a *.frame file and import it.



---

## Application Settings

Access settings through the system tray icon → "Options":

### General Tab

**Startup:** Start with Windows.

**Selections:** Single Click to Launch (restart required) · Snap frames to other frames and screen edges · Keep framed items on the Desktop (on by default: items dropped into a frame stay real files on the Desktop and their desktop icons are hidden while DesktopPossible runs, for every profile and virtual desktop; they reappear when you quit. While icons are hidden, the desktop's View → "Auto arrange icons" and "Align icons to grid" are switched off (Windows would otherwise pull the hidden icons back into view) and switched back on when you quit. Items that older versions stored in frame folders are moved to the Desktop automatically at startup, keeping their frame and position; a backup of the frame data is taken first) · Enable Tray Icon · Use Recycle Bin on Portal Frames 'Delete item' · Show 'New Frame' in Desktop Context Menu · Enable Portal Frames Watermark · Disable Frame Scrollbars.

**Virtual Desktops:** Automatically Switch Profiles with Virtual Desktop.

### Style & FX Tab

**Appearance:** Enable Chameleon Mode (frames take the dominant colour of your wallpaper and follow it when the wallpaper changes) · Frame Tint and Menu Tint sliders · default Color and Launch Effect.

**Auto-Hide Frames / Idle Fade-Out / Idle Auto-Roll:** hide, fade or roll frames up after a period of inactivity, with a configurable wake-up hover delay.

**Desktop Icon Visibility:** hide the native desktop icons while the program runs or while frames are hidden; double-click the empty desktop to show/hide them.

**Frames:** Enable Show/Hide all frames hotkey · Striped rows in Portal Details view.

**Icons:** pick the menu, position-lock and filter glyphs and the tray icon style.

### Tools Tab

**Backup:** Backup · Restore... · Open Backups Folder · Automatic Backup (Daily) · Keep last automatic backups (default 7) · Max backup size in MB (default 1000 — a larger backup is refused with an error until you raise the limit).

Backups are zip archives containing the application settings and **all** profiles (frames, positions, stored files). Restore accepts these archives; older plain-folder backups still restore by switching the file filter to "All files" and picking any file inside the backup folder.

**Maintenance:** Screen Bound Frames (pull every frame back onto a visible monitor).

**Reset:** Reset Styles · Clear All Data. Clear All Data never deletes your files: everything stored inside frames is moved back to the Desktop (and a safety backup is created) before the profile's frames and settings are cleared.

### Profiles Tab

Create, rename, reorder and delete profiles, and *Empty Frames to Desktop* for frames that store files.

Naming a profile the same as a Windows virtual desktop activates that profile automatically when you switch to that desktop (with General → *Automatically Switch Profiles with Virtual Desktop* enabled); desktops without a matching profile fall back to Default.

### Hotkeys Tab

Profile switching hotkeys (direct profile 0–9, previous, next). Changes take effect after a restart.

### Smart Desktop Tab

Enable Auto-Organize · Show execution toast notifications · Arrange Now · Arrange Frames. See [Tips & Tricks](tips.md#smart-desktop-auto-organize).

### Text Frames Tab

Add and remove Text frames. Editing (frame name, template, font, colour, draw mode, refresh, opacity, border, and title bar mode) happens in the shared Customize dialog — open it from this tab's *Customize...* button, or right-click the Text frame in Edit Frames Mode → *Customize...*. Change **Frame name (shown in Options)** and click **Apply** or **Save** to rename a text frame. Its **Rename Frame** menu command also opens this dialog.

Existing text frames default to **Hide** with no border; other frame types default to **Show**. Text frames using **Show** or **Show on hover** accept mouse input so their headers can be used. Hidden text frames remain click-through outside Edit Frames Mode; enable that mode or use **Options → Text Frames → Customize…** to restore a header. Border settings apply in either mode, and text frames size themselves to include a shown header and the configured border. Right-clicking the contents of other frame types still opens their menu when the header is hidden. Renaming temporarily shows the header's inline editor, then restores the chosen mode.

### Look Deeper Tab

Enable logging · Open Log · log level and per-category switches.

### Plugins/Features Tab

Enable optional features here. Enabling loads a feature immediately and adds its own page to Options. Disabling takes effect after restarting DesktopPossible; the feature keeps running until then. Its settings and frames are preserved. New installations leave Monitoring unloaded; upgrading with existing monitors keeps it enabled. See [Plugins and features](plugins.md).

### Monitoring Tab

Use **Monitors** to manage shared readings and their 1–3600 second update intervals; **Frames** to name and arrange monitoring frames in the current profile; **Alerts** for thermal, usage, and no-data rules plus Pushbullet; and **Advanced** for sensor status and elevated permissions. The frame editor combines layout, monitor selection, visualization, scales, and display ordering. Editors have explicit Save buttons. See [Hardware monitoring](hardware-monitoring.md) for the full workflow, history retention, and troubleshooting.

In **Advanced**, changing sensor permissions immediately refreshes your enabled monitors. **Always start elevated (sensor helper only)** uses one-time Windows approval to remember sensor elevation for later launches, including Start with Windows, while the main app keeps normal permissions. Uncheck it to remove the saved elevation task.

In the monitoring frame editor, **Show health status and ranges** is an optional checkbox on each display, off by default. It adds colored status text, range bands or history reference lines without requiring alerts. Edit shared thresholds under **Monitors → Edit… → Ranges & status**; individual frames retain their own display choices.

---

## Troubleshooting

### Common Issues

**Elements on help forms are not aligned properly **

1. Check the resolution scaling.

2. Set scaling to 100% if it is possible.

   This is an ongoing development and will be fixed in future versions 

**Performance Issues**

1. Disable logging if enabled. Log can delay the program performance

2. Set launch effect to Zoom or FadeOut

   

**Configuration Issues**

1. Reset the program: Options → Tools → *Reset Styles* (keeps your frames) or *Clear All Data* (factory reset)



**Portal Frames Issues**

1. Verify the path exists and is accessible
2. Delete the Portal frame and create it again



---

## Tips for Best Use

### Organization Strategies

**By Category:**

- Create Frames for different types of applications (Games, Work, Utilities)
- Use color coding to visually distinguish categories
- Keep related items together for easy access

**By Frequency:**

- Place frequently used items in easily accessible Frames
- Use larger icon sizes for important applications
- Consider using launch effects for visual feedback

**By Project:**

- Create temporary Frames for specific projects

- Include all related files, documents, and tools

  

---

## Technical Information

### File Locations

**Data root:** beside `DesktopPossible.exe` for the portable zip; `%LocalAppData%\DesktopPossible\Data` for the MSI install.

Inside the data root:

- `ProfileOptions.json`: the list of profiles and which one is active
- `Profiles\<name>\frames.json`: that profile's frames and layout
- `Profiles\<name>\options.json`: that profile's settings (see [Tweaks](tweaks.md))
- `Profiles\<name>\Shortcuts\`: the shortcut files held by Data frames
- `Profiles\<name>\Backups\`: timestamped backups
- `Exports\`: exported `.frame` files
- `Desktop_Frames.log`: application log file

**Dependencies:** none to install — .NET 10 (WPF + Windows Forms) is bundled in the executable.

---

### Version Information

The application version is displayed in the About dialog, accessible through the system tray menu. This information is useful when reporting issues or checking for updates.

---

*This manual covers the core functionality of DesktopPossible. The application includes many additional features and customization options discoverable through exploration and experimentation.*

*Ctrl + Click is your friend* <br>


Originally written by Nikos Georgousis (Desktop Frames +, Nov 2025); updated for DesktopPossible.

