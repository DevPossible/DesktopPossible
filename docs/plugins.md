# Plugins and features

Open **Options → Plugins/Features** to choose which optional features DesktopPossible loads. Each loaded feature has its own page in the Options navigation. Available features include Monitoring, [Desktop Widgets](desktop-widgets.md), and the independent [Sticky Notes, Screen Capture, Windows Tweaks, and Themes & Backgrounds plugins](desktop-plugins.md).

- **Enable** loads and starts the feature immediately and adds its Options page and frame creation commands.
- **Disable** saves your choice for the next launch. The page shows **Loaded until restart; disabled for next launch**. The feature, its frames, collection and alerts continue running until you exit DesktopPossible. Restart to unload its libraries.
- Re-enable before restarting to cancel the pending disable. This does not restart the feature or clear its history.
- Settings and frames are preserved when disabled. On the next launch, disabled feature frames show a placeholder with an **Open Plugins/Features…** button. Enabling restores their contents.

New installations start with Monitoring disabled. When upgrading an installation that already has configured monitors, Monitoring is enabled automatically once to preserve their operation. After that, your explicit choice is saved in `Plugins.json` beside the global application data and applies across profiles. A disabled Monitoring plugin does not start collection, alerts, or its sensor helper, and does not load its chart or hardware libraries.

To start monitoring, enable **Monitoring**, then open its newly added **Monitoring** page. See [Hardware monitoring](hardware-monitoring.md). A saved elevated-helper task stays installed when the plugin is disabled, but DesktopPossible does not launch it. Updating the protected helper remains an explicit action in Monitoring → Advanced.

If a feature fails to load, Plugins/Features shows the failure. Other valid features can still load. Restart after repairing or updating the feature's files. An invalid preferences file is preserved instead of silently resetting your choices.

## Adding a feature in code

The host contract is `IAppFeature` in `src/DesktopPossible/AppFeature.cs`. Plugins target the same Windows/.NET framework as the host, implement this interface, and reference the host project with `Private="false"`. The host must **not** reference the plugin project or its optional dependencies. Use `EnableDynamicLoading=true` in the plugin project and publish its dependencies with the plugin.

Place each package in its own directory under `Plugins` beside `DesktopPossible.exe`. A package contains `plugin.json`, its entry assembly, `.deps.json`, managed dependencies and native runtime files. Example:

```json
{
  "ApiVersion": 1,
  "Id": "example",
  "Name": "Example feature",
  "Description": "What enabling this feature provides.",
  "Assembly": "DesktopPossible.Example.dll",
  "EntryPoint": "Example.ExampleFeature",
  "FrameTypes": [],
  "Commands": [],
  "ExistingDataFiles": []
}
```

Discovery reads bounded JSON metadata only. IDs, registered frame types and command switches must be unique. Invalid packages are reported without stopping other packages. `ExistingDataFiles` is an optional legacy monitoring migration hook: a nonempty `Monitors` JSON array enables that package on the first preferences migration. New features should leave it empty.

`FeatureRuntime` persists the enable preference before activation, calls `Start` once, and calls `Stop` at application exit. A failed activation is cleaned up and requires a restart to retry. Each enabled assembly loads in a noncollectible `AssemblyLoadContext` with `AssemblyDependencyResolver`. The host contract and Newtonsoft.Json are shared for type identity; plugin dependencies resolve from their package. This follows the [.NET plugin loading pattern](https://learn.microsoft.com/en-us/dotnet/core/tutorials/creating-app-with-plugin-support). There is deliberately no hot unload or file replacement while running.

`CreateOptionsPage` returns the feature's WPF page; the host creates its navigation entry from the manifest name and builds the page lazily on first selection. `NavigateOptions` handles optional section shortcuts. `OptionsFormManager.ShowFeaturePage(id, section)` opens that page or falls back to Plugins/Features if unavailable. Pages should release event subscriptions when unloaded and should not start their own feature lifetime.

The Options host gives each page a bounded viewport and does not add an outer scroll container. Use `FeatureOptionsPage` for long forms or galleries: it provides automatic vertical scrolling and keeps content within the available width. Tabbed pages such as Monitoring can own a scroll viewer in each tab instead. Test pages directly inside a bounded host, without adding a test-only scroll viewer. Navigation captions wrap and their buttons grow vertically; the sidebar scrolls independently from the page.

Optional `FrameTypes` entries declare `Type`, `CreateLabel`, and `EditLabel`. Implement `CreateFrame`, `EditFrame`, and `CreateFrameContent` for these registrations. Persist `FeatureId` in each frame so ownership survives a missing package. Legacy monitoring frames are recognized by their `ItemsType`. The host retains normal frame styling, title bar, border, persistence and context-menu behavior.

`Commands` register explicit process entry modes dispatched before normal desktop startup. `RunCommand` returns the process exit code and must validate arguments; the host does not call `Start` in this mode. Monitoring uses this for its restricted sensor helper and elevated setup command. Plugin code runs with the process's permissions: this framework is a trusted local extension mechanism, not a sandbox or a plugin download marketplace.

## Build and verification

Build `src/DesktopPossible.sln` for local development; plugin builds stage their packages into the host output's `Plugins` directory, with separate `Monitoring`, `Widgets`, `Notes`, `Capture`, `Tweaks`, and `Themes` folders. Building only the host intentionally produces a core-only application. `package.ps1` publishes the self-contained host and then the separate plugin packages, and includes the complete tree in both ZIP and MSI artifacts. Keep the `Plugins` folder when copying the app. License notices live inside each package. Desktop Widgets and the four desktop plugins are disabled by default. Browser controls start only for displayed widget frames or an explicitly applied live background. See [widget development and verification](desktop-widgets-development.md) and [desktop plugin verification](desktop-plugins.md).

Run the normal test suite and the host-only probe in separate processes:

```powershell
dotnet test tests/DesktopPossible.Tests/DesktopPossible.Tests.csproj -c Release
dotnet build tests/DesktopPossible.PluginProbe -c Release
dotnet run --project tests/DesktopPossible.PluginProbe -c Release --no-build -- disabled <publish-folder>/Plugins
dotnet run --project tests/DesktopPossible.PluginProbe -c Release --no-build -- enabled <publish-folder>/Plugins
```

The probe has no compile reference to monitoring. It verifies unloaded dependencies during discovery/settings creation, then loads the real package, constructs its Options page and all four displays, and exercises native Skia from the package. Lifecycle tests cover persistence failure, activation failure, restart semantics, migration, manifest validation, missing frames, restore safeguards and protected helper package fingerprints.
