# Desktop widgets

Desktop Widgets is an optional plugin for interactive web content inside ordinary desktop frames. It uses Microsoft Edge WebView2 and is disabled by default. Enabling the plugin adds its own Options page; browsers start only when widget frames are displayed. Disabling takes effect after restarting DesktopPossible.

## Create a widget

1. Open **Options → Plugins/Features** and enable **Desktop Widgets**.
2. Open the new **Desktop Widgets** navigation page and choose **Add widget…**. The frame's heart menu also offers **New Web Widget**.
3. Give the widget a name and choose **Web address** or **HTML / JavaScript**.
4. Enter a complete `https://` or `http://` URL, or paste HTML. **Import HTML file…** copies a single file into the frame; accompanying files are not imported. Embed CSS/JavaScript/images or reference them by full web URLs.
5. Optionally select a starter and click **Use starter**: Calculator, Calendar, Contact card, Map, or a minimal HTML/JavaScript example. Using a starter replaces the editor's content; Save applies it. Cancel leaves existing settings intact. A newly created frame remains unconfigured if you cancel its first edit.
6. Choose zoom (25–300%), optional page reload (0 means off; otherwise 10–3600 seconds), and whether to show the browser toolbar. Click **Save**.

The calculator, calendar, and contact card are self-contained HTML apps. The calendar shows dates, not an appointment service. Edit the contact card's HTML to replace its example details. The Map starter opens OpenStreetMap and needs internet access. A website can supply more advanced calendars, calculators or other apps; compatibility depends on that site.

Click inside a widget to use its controls or type. The optional toolbar provides Back, Forward, Reload and Configure. With the toolbar hidden, use the frame context menu's **Configure widget…** or the Desktop Widgets Options page. The Options page lists widgets in the current profile and supports editing, reloading and deleting them. **Refresh list** updates the list after changes elsewhere.

All normal frame styling applies, including title bar **Show / Show on hover / Hide**, border color, and border thickness. A zero border hides the resize grip. Use Edit Frames Mode to move or resize a frame with a nonzero border. Scheduled reloads run while the widget is visible; JavaScript may continue running in a hidden browser. Changing profiles or closing a frame disposes its browser.

## Browser sessions and portability

Each frame in each profile has its own cookies and web storage. They persist when you restart DesktopPossible. They are separate from your normal Edge browser. Widget settings, source URLs and HTML travel with frame backups and exports; browser cookies, caches and saved sign-ins do not.

Browser data is stored at `%LocalAppData%\DesktopPossible\WidgetBrowserData`, including when the app itself is portable. Deleting a frame retains its browser data. To clear all widget sessions, exit DesktopPossible and delete that folder; this signs out every widget and clears local web-app data. Imported HTML is stored in frame settings and copied into the browser data directory for rendering. Avoid putting passwords or other secrets in widget source code or URLs, since frame settings are exportable.

## Runtime and compatibility

Widgets require the Microsoft Edge **WebView2 Evergreen Runtime**. Windows may already have it. If it is missing, the frame explains the problem and offers **Get WebView2 Runtime…**, which opens [Microsoft's download page](https://developer.microsoft.com/microsoft-edge/webview2/). Install the runtime, then choose **Restart browser** in the frame. DesktopPossible does not install it automatically. Microsoft maintains the runtime through its updater.

Run DesktopPossible at normal permissions to use widgets. The separate hardware sensor helper can remain elevated. An elevated desktop application shows guidance in the widget instead of starting a browser.

Widgets support HTTP(S) pages and their own HTML content. They do not launch external applications, load arbitrary local files, expose DesktopPossible APIs to scripts, or allow downloads. Camera, microphone, location, notifications and other browser permission requests are denied. Password saving and autofill are disabled. A user-clicked web popup opens in the same widget; automatic popups are blocked. Some sign-in flows, maps requiring geolocation, DRM media and sites relying on a full browser will therefore need your regular browser. Use only HTML and web apps you trust.

Network and browser failures leave the frame and settings intact. Use **Reload** after a page-load failure, or **Restart browser** if the browser process stopped.
