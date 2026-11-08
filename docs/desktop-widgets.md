# Desktop widgets

Desktop Widgets is an optional plugin for simple, self-contained controls in ordinary desktop frames. Widgets show their contents without an address bar, back/forward buttons, or a browser toolbar. The plugin uses Microsoft Edge WebView2 and is disabled by default.

## Choose and configure a widget

1. Enable **Desktop Widgets** in **Options → Plugins/Features**.
2. Open **Options → Desktop Widgets → Add widget…**, or choose **New Widget** from a frame's heart menu.
3. Choose a card in the widget library. Search or filter by category as your library grows.
4. Give the frame a name and fill in the settings supplied by that widget.
5. Click **Save** to create the frame. **Cancel** creates nothing and leaves existing frames unchanged.

The included library provides:

| Widget | Its own settings |
| --- | --- |
| Calculator | Accent color and keyboard-shortcut help |
| Calendar | Sunday/Monday week start and Today button |
| Contact card | Name, email, phone and location |
| Map | Latitude, longitude and zoom |
| Web page | The address of an existing web app |

Calculator, Calendar and Contact card run locally and require no URLs, JavaScript or code editing. Calendar is a monthly date view, not an appointment service. Map displays OpenStreetMap and needs an internet connection. Only the Web page widget asks for a web app address.

Every instance has independent settings. You can have a work contact and a personal contact, or calendars with different preferences. **Frame display settings** contains optional zoom (25–300%) and reload interval (0 for off, otherwise 10–3600 seconds).

To edit an existing widget, use **Configure widget…** in its frame context menu or **Edit…** on the Desktop Widgets Options page. That page also supports Reload and Delete. If the frame header is hidden, Options remains available.

## Add to the library

Choose **Add to library…** from the Desktop Widgets page or the chooser. This separate authoring window lets you:

- Copy an existing sample and adapt it.
- Import a `.widget.json` package, review it, then add it.
- Create a widget with its own HTML, options page and default settings.

Ordinary widget setup never opens the code editor. Authoring a new kind of widget requires HTML/JavaScript; see the [widget authoring contract](desktop-widgets-development.md#widget-package-and-entry-functions). Each widget supplies its own form, so its author controls the fields, layout and validation.

Library entries are shared across application profiles and saved in the application's data folder under `WidgetLibrary`. IDs must be unique; adding a package never overwrites an existing entry. Built-in samples cannot be overwritten. Only add packages whose code you trust.

Frames keep a copy of the chosen widget and their settings. Removing or changing a library file does not change existing frames. Frame exports therefore remain self-contained. To use an updated package, add it under a new ID and choose it for the frame.

## Existing widgets and frame appearance

Previously configured web pages and HTML widgets continue to work, with browser controls removed. When editing an unmodified original Calculator, Calendar or Contact card sample, the chooser offers the corresponding library widget and settings. Saving adopts the new format; cancelling preserves the original. User-edited HTML is retained as an **Existing widget** and can be copied into the library through Add to library.

Normal frame styling still applies: title bar **Show / Show on hover / Hide**, border color and thickness. A zero border hides the resize grip. Use Edit Frames Mode to move or resize a frame with a nonzero border. Scheduled reloads run while the frame is visible; a web app's own JavaScript may continue in a hidden frame. Changing profiles or closing a frame disposes its browser.

## Sessions, runtime and compatibility

Each frame/profile has separate cookies and web storage, retained across restarts and separate from your regular browser. Browser data is stored at `%LocalAppData%\DesktopPossible\WidgetBrowserData`, even for a portable installation. Deleting a frame retains this data. Exit DesktopPossible before deleting that folder to clear all widget sessions.

Widget code and settings are included in frame exports; browser cookies, cache and sign-ins are excluded. Do not put secrets in widget code or settings you intend to share.

The Microsoft Edge **WebView2 Evergreen Runtime** is required for both widgets and their options forms. If missing, use [Microsoft's download page](https://developer.microsoft.com/microsoft-edge/webview2/), install the runtime, then reopen the chooser or use **Restart browser** in an affected frame. No runtime is installed automatically. Run DesktopPossible normally; the hardware sensor helper may remain elevated separately.

Widgets do not grant camera, microphone, geolocation or notification permissions, download files, launch external applications, or expose desktop APIs to scripts. Password saving and autofill are disabled. Automatic popups are blocked; user-clicked web popups open within a display widget. Options pages stay on their local page and cannot open popups. Some sites and sign-in flows need a full browser. Failed pages retain their frame/settings; use Reload from Options or the recovery controls shown in the frame.
