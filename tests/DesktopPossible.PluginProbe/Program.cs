using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Desktop_Frames;
using Newtonsoft.Json;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "desktop-fixture")
            {
                var fixtureApp = new Application(); fixtureApp.Run(new Window
                {
                    Title = "DesktopPossible background fixture",
                    Width = 320,
                    Height = 200,
                    Content = new TextBlock { Text = "Background fixture", FontSize = 32 },
                    Background = Brushes.Teal
                }); return 0;
            }
            if (args.Length == 3 && args[0] == "desktop") return DesktopFeaturesProbe.Run(args[1], args[2]);
            if (args.Length == 3 && args[0] == "desktop-design") return DesktopFeaturesProbe.Run(args[1], args[2], visualOnly: true);
            if (args.Length == 3 && args[0] == "desktop-live") return DesktopLiveProbe.Run(args[1], args[2]);
            if (args.Length == 2 && args[0] == "whatsnew") return WhatsNewProbe.Run(args[1]);
            if (args.Length == 2 && args[0] == "options-design") return OptionsDesignProbe.Run(args[1]);
            if (args.Length == 3 && args[0] == "widgets") return WidgetProbe.Run(args[1], args[2]);
            if (args.Length != 2 || args[0] is not ("disabled" or "enabled")) throw new ArgumentException("Usage: PluginProbe disabled|enabled <Plugins directory> OR widgets <Plugins directory> <results directory>");
            var packages = FeatureCatalog.Discover(Path.GetFullPath(args[1]));
            var package = packages.Single(p => p.Manifest.Id == "monitoring");
            var app = new Application();
            _ = new PluginsSetupControl(new[] { new FeatureState(package, false) }, (_, _) => { });
            AssertNoMonitoringAssemblies();
            if (args[0] == "disabled") { Console.WriteLine("PASS: discovery and feature settings load no monitoring/chart/hardware/WebView2 assemblies."); return 0; }
            var feature = FeatureCatalog.Load(package);
            if (AssemblyLoadContext.GetLoadContext(feature.GetType().Assembly) == AssemblyLoadContext.Default) throw new Exception("Plugin used default load context.");
            var options = feature.CreateOptionsPage();
            feature.NavigateOptions(options, "advanced");
            var assembly = feature.GetType().Assembly;
            var placementType = assembly.GetType("Desktop_Frames.MonitorPlacement", true)!;
            var displayType = assembly.GetType("Desktop_Frames.MonitorDisplayControl", true)!;
            // Build a real engine snapshot to avoid relying on constructor/property JSON names.
            var engineType = assembly.GetType("Desktop_Frames.HardwareMonitoringEngine", true)!;
            object engine = Activator.CreateInstance(engineType)!;
            var configure = engineType.GetMethod("Configure")!;
            object config = JsonConvert.DeserializeObject("""{"Monitors":[{"Id":"fixture","Name":"CPU package","Sensor":{"Key":"fixture","Name":"CPU package","Unit":"°C","Provider":"fake"}}]}""", configure.GetParameters()[0].ParameterType)!;
            configure.Invoke(engine, new[] { config, (object)TimeSpan.Zero });
            var observe = engineType.GetMethod("Observe")!;
            object reading = JsonConvert.DeserializeObject("{\"Value\":80}", observe.GetParameters()[1].ParameterType)!;
            observe.Invoke(engine, new[] { "fixture", reading, DateTimeOffset.UtcNow, (object)TimeSpan.Zero });
            object snapshot = engineType.GetMethod("SnapshotMonitor")!.Invoke(engine, new object[] { "fixture", true })!;
            var panel = new StackPanel { Background = Brushes.White };
            for (int kind = 0; kind < 4; kind++)
            {
                object placement = JsonConvert.DeserializeObject("{\"MonitorId\":\"fixture\",\"Visualization\":" + kind + ",\"ShowHealth\":true}", placementType)!;
                var display = (FrameworkElement)Activator.CreateInstance(displayType, placement)!;
                displayType.GetMethod("RenderSnapshot")!.Invoke(display, new[] { snapshot, null });
                panel.Children.Add(display);
            }
            panel.Measure(new Size(500, 1200)); panel.Arrange(new Rect(0, 0, 500, 1200)); panel.UpdateLayout();
            var bitmap = new RenderTargetBitmap(500, 1200, 96, 96, PixelFormats.Pbgra32); bitmap.Render(panel);
            var skia = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "SkiaSharp");
            using var surface = (IDisposable)Activator.CreateInstance(skia.GetType("SkiaSharp.SKBitmap", true)!, 8, 8, false)!;
            foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies().Where(IsMonitoringAssembly))
                if (!Path.GetFullPath(loaded.Location).StartsWith(package.Directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Dependency escaped plugin directory: " + loaded.FullName);
            Console.WriteLine("PASS: custom load context, Options page, all four displays and native Skia loaded from plugin payload.");
            app.Shutdown(); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    private static bool IsMonitoringAssembly(Assembly a) => a.GetName().Name is string n &&
        (n == "DesktopPossible.Monitoring" || n == "DesktopPossible.Widgets" || n == "DesktopPossible.Notes" || n == "DesktopPossible.Capture" || n == "DesktopPossible.Tweaks" || n == "DesktopPossible.Themes" || n.StartsWith("Microsoft.Web.WebView2") || n.StartsWith("LiveCharts") || n.StartsWith("SkiaSharp") || n.StartsWith("LibreHardwareMonitor"));
    private static void AssertNoMonitoringAssemblies()
    {
        if (AppDomain.CurrentDomain.GetAssemblies().Any(IsMonitoringAssembly)) throw new Exception("Disabled plugin code was loaded.");
    }
}
