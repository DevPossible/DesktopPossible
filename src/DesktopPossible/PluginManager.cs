using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

public static class PluginManager
{
    private sealed class FeatureFrameHost : ContentControl
    {
        public IAppFeature? RenderedFeature { get; set; }
    }
    private static FeatureRuntime? _runtime;
    private static IReadOnlyList<FeaturePackage>? _packages;
    public static string? Error { get; private set; }
    public static event Action? Changed;
    public static string PluginRoot => Path.Combine(AppContext.BaseDirectory, "Plugins");
    public static IReadOnlyList<FeatureState> Features => _runtime?.Features ?? Array.Empty<FeatureState>();
    public static IReadOnlyList<FeaturePackage> Packages
    {
        get
        {
            if (_packages == null)
            {
                var errors = new List<string>();
                _packages = FeatureCatalog.Discover(PluginRoot, errors);
                if (errors.Count > 0) Error = string.Join(Environment.NewLine, errors);
            }
            return _packages;
        }
    }

    public static void Start()
    {
        if (_runtime != null) return;
        try
        {
            string path = Path.Combine(AppPaths.DataRoot, "Plugins.json");
            var preferences = FeaturePreferences.Load(path, Packages, AppPaths.DataRoot);
            _runtime = new FeatureRuntime(Packages, preferences.Enabled, FeatureCatalog.Load, (id, enabled) =>
            {
                var copy = new FeaturePreferences { Enabled = new Dictionary<string, bool>(preferences.Enabled) };
                copy.Enabled[id] = enabled; copy.Save(path); preferences = copy;
            });
            _runtime.Changed += () =>
            {
                Changed?.Invoke();
                RefreshOpenFeatureFrames();
                Framemanager.UpdateAllHeartContextMenus();
            };
            _runtime.StartEnabled();
        }
        catch (Exception ex) { Error = "Plugins could not start: " + ex.GetType().Name + ". Settings were preserved."; }
    }
    public static void Stop() => _runtime?.Stop();
    public static void SetEnabled(string id, bool enabled)
    {
        if (_runtime == null) throw new InvalidOperationException(Error ?? "Plugins are not initialized.");
        _runtime.SetEnabled(id, enabled);
    }
    public static FeatureState? Find(string id) => Features.FirstOrDefault(f => f.Package.Manifest.Id == id);

    public static bool TryRunCommand(string[] arguments, out int exitCode)
    {
        exitCode = 1;
        if (arguments.Length == 0) return false;
        bool registered = false;
        try
        {
            var package = Packages.FirstOrDefault(p => p.Manifest.Commands.Contains(arguments[0], StringComparer.Ordinal));
            if (package != null)
            {
                registered = true;
                exitCode = FeatureCatalog.Load(package).RunCommand(arguments);
                return true;
            }
        }
        catch { }
        // A missing helper plugin must never fall through into normal desktop startup (especially elevated).
        return registered || arguments[0] is "--hardware-sensor-host" or "--configure-sensor-elevation" or "--desktop-background-host";
    }

    public static string? FrameFeature(object frame)
    {
        var record = frame as JObject ?? JObject.FromObject(frame);
        if ((string?)record["FeatureId"] is string id && !string.IsNullOrWhiteSpace(id)) return id;
        string? type = (string?)record["ItemsType"];
        // Legacy monitoring frames predate explicit ownership; this is metadata, not a plugin reference.
        if (type == "Monitoring") return "monitoring";
        return Packages.FirstOrDefault(p => p.Manifest.FrameTypes.Any(f => f.Type == type))?.Manifest.Id;
    }
    public static bool IsFeatureFrame(object frame) => FrameFeature(frame) != null;

    public static void AddFrameMenuItems(ItemCollection items)
    {
        foreach (var state in Features.Where(f => f.Loaded))
            foreach (var frameType in state.Package.Manifest.FrameTypes)
            {
                var item = new MenuItem { Header = frameType.CreateLabel };
                item.Click += (_, _) => state.Instance!.EditFrame(state.Instance.CreateFrame(frameType.Type));
                items.Add(item);
            }
    }
    public static string FrameEditLabel(object frame)
    {
        var record = frame as JObject ?? JObject.FromObject(frame);
        return Packages.SelectMany(p => p.Manifest.FrameTypes).FirstOrDefault(f => f.Type == (string?)record["ItemsType"])?.EditLabel ?? "Configure feature…";
    }
    public static void EditFrame(object frame)
    {
        string? id = FrameFeature(frame);
        var feature = id == null ? null : Find(id)?.Instance;
        if (feature == null) OptionsFormManager.ShowFeaturesPage();
        else feature.EditFrame(frame);
    }
    public static void CreateFrameContent(object frame, DockPanel parent)
    {
        var host = new FeatureFrameHost
        {
            Tag = "PluginFrameContent",
            DataContext = frame,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        parent.Children.Add(host); RenderFrame(host, frame);
    }
    private static void RenderFrame(FeatureFrameHost host, object frame)
    {
        string? id = FrameFeature(frame);
        var feature = id == null ? null : Find(id)?.Instance;
        if (host.Content != null && host.RenderedFeature == feature) return;
        var panel = new DockPanel();
        if (feature != null)
        {
            try { feature.CreateFrameContent(frame, panel); host.Content = panel; host.RenderedFeature = feature; return; }
            catch (Exception ex) { panel.Children.Clear(); panel.Children.Add(new TextBlock { Text = "Feature display failed: " + ex.GetType().Name, Foreground = Brushes.White }); }
        }
        else
            panel.Children.Add(new TextBlock
            {
                Text = "This frame needs the " + (Find(id ?? "")?.Package.Manifest.Name ?? id) + " plugin. Your frame and settings are preserved.",
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(10)
            });
        var button = new Button { Content = "Open Plugins/Features…", Margin = new Thickness(10), Padding = new Thickness(8, 5, 8, 5) };
        button.Click += (_, _) => OptionsFormManager.ShowFeaturesPage(); DockPanel.SetDock(button, Dock.Bottom); panel.Children.Insert(0, button);
        host.Content = panel;
    }
    private static void RefreshOpenFeatureFrames()
    {
        if (Application.Current == null) return;
        void Visit(DependencyObject root)
        {
            if (root is FeatureFrameHost control)
            {
                // Loading another plugin or requesting disable must not reset a live web app.
                RenderFrame(control, control.DataContext);
                return;
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) Visit(VisualTreeHelper.GetChild(root, i));
        }
        foreach (Window window in Application.Current.Windows) Visit(window);
    }
}
