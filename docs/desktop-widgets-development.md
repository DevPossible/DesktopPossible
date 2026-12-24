# Desktop Widgets implementation

Local anchor: **LOCAL-WIDGETS-001**. Desktop Widgets is a dynamically loaded feature with its own Options navigation page. The host has no compile-time reference to WebView2 or widget code.

## Widget package and entry functions

A library entry is a UTF-8 `.widget.json` file. Version 1 packages contain:

```json
{
  "Version": 1,
  "Id": "my-greeting",
  "Name": "Greeting",
  "Description": "A personal message on your desktop.",
  "Category": "Personal",
  "Website": false,
  "Html": "<!doctype html><h1 id='message'></h1><script>window.desktopWidget={mount(options){document.getElementById('message').textContent=options.message}};</script>",
  "OptionsHtml": "<!doctype html><label>Message<input id='message'></label><script>window.desktopWidgetOptions={load(options){document.getElementById('message').value=options.message||''},save(){const message=document.getElementById('message').value.trim();if(!message)throw Error('Enter a message.');return {message}}};</script>",
  "Defaults": { "message": "Hello!" }
}
```

The widget and options page are separate documents:

```javascript
// Widget HTML: called after navigation finishes, including each reload.
window.desktopWidget = {
  mount(options) {
    // Render or initialize using this frame's saved settings.
    document.querySelector("#message").textContent = options.message;
  }
};

// Options HTML: the widget supplies the entire form.
window.desktopWidgetOptions = {
  load(options) {
    document.querySelector("#message").value = options.message || "";
  },
  save() {
    const message = document.querySelector("#message").value.trim();
    if (!message) throw new Error("Enter a message.");
    return { message };
  }
};
```

All three entry functions must return synchronously. `save()` returns a plain JSON object; throwing an Error shows its message in the chooser and prevents the frame save. `mount` may start asynchronous work internally, but must not return a Promise. The settings page can have any HTML layout and validation; no host-specific field schema or native bridge is needed. Provide an options page even for a widget with no settings (a short explanation plus load/save returning an empty object suffices).

Keep assets inline or reference full HTTP(S) URLs. A package is one JSON file, not a directory or ZIP archive. All content is copied, so there are no arbitrary filesystem references. Imported packages are reviewed in the authoring window before being added. The code editor is separate from ordinary widget configuration.

IDs start with a lowercase letter and contain lowercase letters, numbers and hyphens (maximum 64 characters). `builtin-` is reserved. Names are 1–100 characters, categories 1–60, and descriptions at most 1,000. Each HTML document is bounded to 512,000 characters; settings are bounded to 64,000 JSON characters and depth 16. Packages over 8 MB or with unsupported versions are rejected. Syntax/entry-point errors surface when the options page loads or the display mounts; size/schema validation alone does not execute package code.

The bundled Web page entry has `Website: true` and returns an `address` option. Its display navigates directly to that HTTP(S) address. Other entries render their `Html` using `mount(options)`. Calculator, Calendar, Contact card and Map each ship an independent options HTML document under `Templates`.

## Storage and compatibility

`WidgetLibrary` combines bundled entries with `AppPaths.DataRoot/WidgetLibrary/*.widget.json`. Add validates and atomically writes a new entry without overwriting existing or damaged files. Invalid packages do not prevent other entries from loading. Definitions and nested defaults are copied to avoid shared mutable state.

A frame's `Widget` settings store `Source: 2` (Library), a complete `Definition` snapshot, its own `Options` object, zoom and reload interval. The snapshot travels with frame exports and makes existing frames independent of later library changes. Save replaces the definition/options snapshot rather than merging stale fields from another widget, while retaining unknown top-level settings fields.

The original Website/Html source values remain supported. The legacy `ShowToolbar` field is ignored. Editing an exact original sample recognizes its normalized SHA-256 fingerprint and selects the new built-in; modified HTML is never replaced by title-based guessing. Existing custom HTML gets a no-op mount fallback and a no-settings options page. Migration is applied only on Save.

## UI and lifecycle

`WidgetEditor` is a library chooser with category/search filters, widget cards and an embedded, widget-owned options page. An injected `IWidgetOptionsBrowser` makes its behavior independently testable. Save reads that page's current settings, validates them, then commits a draft; selection changes and disposal invalidate in-flight reads. New frame creation is deferred until Save. Profile changes or deleted frames reject edits.

`WidgetLibraryAuthor` handles package import and authoring separately, with tabs for widget HTML, options HTML and default JSON. Copying a sample creates a separate entry. It never alters running frames.

`WidgetView` has no browser navigation toolbar. It owns an `IWidgetBrowser` from Loaded through Unloaded, exposes frame-context/Options editing, and shows recovery controls only while loading or on failure. It temporarily enables keyboard focus in non-activating desktop frames. Browser initialization and document callbacks use generation/navigation checks to prevent stale work after replacement or disposal. Plugin toggles do not rebuild unrelated live pages.

`WebWidgetBrowser` uses WebView2's WPF composition control so frame chrome can overlay the content. HTML is served from a per-browser directory at `https://widget.desktoppossible.invalid/index.html` with cross-origin virtual-host access denied. The host passes settings using JSON serialization and `ExecuteScriptAsync`, without building executable code from user values. It invokes mount/load after navigation and reads the bounded save result on explicit Save. A matching navigation must still be current before reporting readiness.

Browsers share an environment but have distinct 64-character SHA-256 profile names derived from application profile path + null separator + frame ID. Options pages use a separate namespace keyed by library ID and receive a fresh settings draft on each load. Browser data lives outside the backed-up application data root. Renaming/moving a profile changes its browser profile key; old browser data is retained.

Host objects and web messaging remain disabled. HTTP(S) is permitted for displays; the reserved origin is allowed only for local documents. Options pages cannot navigate away or open popups. External protocols, downloads, permissions and certificate exceptions are rejected. DesktopPossible must run at normal permissions; the separate monitoring helper may be elevated.

## Build and verification

The SDK is pinned to `Microsoft.Web.WebView2` 1.0.4314.35. Solution builds stage managed/native dependencies and all template/options HTML under `Plugins/Widgets`. Native loader lookup explicitly uses that package's architecture directory. `package.ps1` publishes the plugin separately from the single-file host; ZIP/MSI include the package and notices. Evergreen WebView2 Runtime is an external prerequisite.

Run the normal suite and host-only probe:

```powershell
dotnet test tests/DesktopPossible.Tests/DesktopPossible.Tests.csproj -c Release
dotnet build tests/DesktopPossible.PluginProbe -c Release
dotnet run --project tests/DesktopPossible.PluginProbe -c Release --no-build -- disabled <publish-folder>/Plugins
dotnet run --project tests/DesktopPossible.PluginProbe -c Release --no-build -- widgets <publish-folder>/Plugins <temporary-results-directory>
```

Run the browser probe from a normal Windows session. It uses temporary browser data, verifies dynamic managed/native loading, HTTP content, JavaScript, calculator/calendar behavior, storage isolation, file-navigation rejection, layout and disposal. It also loads every built-in options page, reads its defaults back, mounts changed settings, checks HTML-like contact data is rendered as text, and opens the real chooser. Results and screenshots are written to the temporary results directory.

`WidgetTests` and `WidgetLibraryTests` cover validation, package persistence/collisions, unsafe IDs, malformed packages, immutable snapshots, legacy samples, bounded JSON, chooser saves/validation failures, asynchronous selection/disposal races, and browser lifetime using fakes. Manual real-site sign-in compatibility and physical keyboard interaction remain exploratory checks.

Primary references: [WPF WebView2](https://learn.microsoft.com/en-us/microsoft-edge/webview2/platforms/wpf), [local content](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/working-with-local-content), [security](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security), and [runtime distribution](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution).
