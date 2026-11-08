# Desktop Widgets implementation

Local anchor: **LOCAL-WIDGETS-001**. The feature adds web apps to the existing frame/plugin system without a core dependency on browser assemblies.

## Boundaries and lifecycle

`src/DesktopPossible.Widgets` targets the host's .NET/Windows framework and implements `IAppFeature`. `plugin.json` registers `widgets`, its own Desktop Widgets Options page, and `WebWidget` frames. `Start` performs no browser initialization. The host discovers metadata only until enablement and retains loaded plugins until exit. `WidgetFrameManager` integrates frame creation, profile-scoped editing and live views; its save callback rejects a profile change or deleted frame.

`WidgetView` owns an `IWidgetBrowser`, created on Loaded, released on Unloaded or plugin Stop, and recreated on demand. Generation checks discard initialization completions after disposal. A dispatcher timer implements optional reload without collecting history. Editing a failed or unconfigured loaded frame retries startup. Widget settings use a draft until validation succeeds. Unknown JSON fields are retained. Unsupported settings versions are rejected.

`WebWidgetBrowser` uses `WebView2CompositionControl`, allowing WPF frame chrome to render above browser content. `WidgetView` temporarily enables the host's keyboard focus on mouse interaction and restores focus prevention on deactivation. Both content hosts stretch to fill the available frame. Plugin state changes only rebuild frames whose loaded feature changed; unrelated toggles leave running pages intact.

Browsers share a WebView2 environment/user-data directory but use distinct profiles: a 64-character SHA-256 name derived from the application profile path and frame ID, separated by a null character. The derived name meets WebView2's length and character constraints and cannot traverse paths. This isolates cookies and storage per widget. Renaming/moving a profile changes the derived browser profile; old data is retained. Browser data deliberately lives outside `AppPaths.DataRoot` so backups and exports cannot include authentication state.

## Content and restrictions

`WidgetSettings` stores version, source enum, address, HTML, zoom, toolbar visibility and reload interval in the frame's `Widget` object. Names are 1–200 characters; zoom is 25–300%; reload is 0 or 10–3600 seconds; HTML is bounded to 512,000 characters. Imported HTML is copied rather than keeping an arbitrary filesystem reference.

HTML is atomically written to each widget's content directory and served as `https://widget.desktoppossible.invalid/index.html` through a virtual host mapping with cross-origin access denied. The website source cannot select that reserved origin. Top-level navigations require HTTP(S), without embedded credentials; local content may also navigate within the reserved HTTPS origin. Default browser origin rules apply to subresources. External URI schemes, downloads, browser permissions and certificate exceptions are rejected; host objects and web messaging are disabled. User-initiated HTTP(S) popups navigate the current view. The plugin never grants web content a desktop host bridge.

## Build and distribution

The SDK dependency is pinned to `Microsoft.Web.WebView2` 1.0.4314.35. Local builds stage it, its native loaders and starter HTML into `Plugins/Widgets`. The native loader path is set explicitly from the plugin's own architecture directory (or publish root for RID-specific output), because the host has no WebView2 dependency. `package.ps1` publishes the package separately from the single-file host; the MSI's existing Plugins tree harvest includes it. `WEBVIEW2-NOTICES.txt` ships with the plugin. The Evergreen runtime remains an external prerequisite.

## Verification

`WidgetTests.cs` covers settings boundaries, unsupported sources/versions, URL policy, serialization, unknown-field preservation, profile isolation keys, starter validity, draft editing, failed startup/retry, unload and asynchronous disposal. Browser lifetime tests inject `IWidgetBrowser`; they do not require WebView2 or network access.

The host-only `DesktopPossible.PluginProbe` references neither plugin. Run it in a **normal, non-elevated Windows session** against the actual built/published Plugins tree:

```powershell
dotnet build tests/DesktopPossible.PluginProbe -c Release
dotnet run --project tests/DesktopPossible.PluginProbe -c Release --no-build -- disabled <publish-folder>/Plugins
dotnet run --project tests/DesktopPossible.PluginProbe -c Release --no-build -- widgets <publish-folder>/Plugins <temporary-results-directory>
```

The widgets probe creates a hidden WPF window and disposable browser profiles, tests dynamic managed/native loading, executes the real calculator and HTML button, renders the calendar/contact starters, checks storage isolation and persistence, rejects file navigation, and disposes/reopens browser controls. Results are written to `result.txt`; exit code is nonzero on failure. Remove the temporary results directory after the probe exits if no longer needed. The disabled probe checks that metadata discovery loads no monitoring, chart, hardware or WebView2 assemblies. Normal unit tests run through `test-smoke.ps1`.

Real site compatibility, accessibility and interactive desktop focus should also be checked manually on the target Windows setup. Runtime/download failures have recoverable UI; no automated test installs the runtime or alters a user's widget sessions.

Primary references: [WPF WebView2](https://learn.microsoft.com/en-us/microsoft-edge/webview2/platforms/wpf), [local content](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/working-with-local-content), [security](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security), and [runtime distribution](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution).
