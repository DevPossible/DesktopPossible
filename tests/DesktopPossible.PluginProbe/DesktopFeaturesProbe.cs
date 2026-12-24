using System;
using System.IO;
using System.Linq;
using Expression = System.Linq.Expressions.Expression;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Desktop_Frames;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class DesktopFeaturesProbe
{
    public static int Run(string plugins, string output, bool visualOnly = false)
    {
        output = Path.GetFullPath(output); Directory.CreateDirectory(output);
        var packages = FeatureCatalog.Discover(Path.GetFullPath(plugins));
        string[] ids = { "sticky-notes", "screen-capture", "windows-tweaks", "themes" };
        if (ids.Any(id => !packages.Any(p => p.Manifest.Id == id))) throw new Exception("A desktop plugin is missing.");
        if (AppDomain.CurrentDomain.GetAssemblies().Any(a => new[] { "DesktopPossible.Notes", "DesktopPossible.Capture", "DesktopPossible.Tweaks", "DesktopPossible.Themes" }.Contains(a.GetName().Name))) throw new Exception("Discovery loaded a plugin.");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int exit = 1; var window = new Window { Title = "Desktop features probe", Left = -32000, Top = -32000, Width = 1000, Height = 800, ShowInTaskbar = false, Background = Brushes.White };
        OptionsAppearance.Apply(window);
        window.Loaded += async (_, _) =>
        {
            IDisposable? engine = null; object? live = null;
            try
            {
                var navigation = new StackPanel();
                foreach (string title in new[] { "General", "Plugins/Features", "Monitoring", "Desktop Widgets", "Sticky Notes", "Screen Capture", "Windows Tweaks", "Themes & Backgrounds" })
                    typeof(OptionsFormManager).GetMethod("CreateTabButton", BindingFlags.Static | BindingFlags.NonPublic)!
                        .Invoke(null, new object[] { navigation, title, 0, false });
                await Render(window, new ScrollViewer
                {
                    Content = navigation,
                    Width = 170,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                }, output, "options-navigation");
                foreach (string id in ids)
                {
                    var plugin = FeatureCatalog.Load(packages.Single(p => p.Manifest.Id == id)); var assembly = plugin.GetType().Assembly;
                    if (id == "themes")
                    {
                        object Create(string type, params object?[] arguments) => Activator.CreateInstance(assembly.GetType("Desktop_Frames.Themes." + type, true)!, arguments)!;
                        var wallpaper = Create("DesktopWallpaper"); var fonts = Create("WindowsSystemFonts"); live = Create("LiveBackground");
                        object monitors;
                        if (visualOnly)
                        {
                            var fixture = Array.CreateInstance(assembly.GetType("Desktop_Frames.Themes.WallpaperMonitor", true)!, 1);
                            fixture.SetValue(Create("WallpaperMonitor", "fixture", 0, 0, 1920, 1080), 0); monitors = fixture;
                        }
                        else
                        {
                            monitors = wallpaper.GetType().GetMethod("Monitors")!.Invoke(wallpaper, null)!;
                            if (((Array)monitors).Length == 0) throw new Exception("Native wallpaper API returned no displays.");
                            var snapshot = wallpaper.GetType().GetMethod("Capture")!.Invoke(wallpaper, null);
                            if (snapshot == null || fonts.GetType().GetMethod("Capture")!.Invoke(fonts, null) == null) throw new Exception("Native appearance read failed.");
                        }
                        engine = (IDisposable)Create("ThemeEngine", wallpaper, fonts, new WindowsUserSettings(), live, output, (Action)(() => { }));
                        var library = Create("ThemeLibrary", Path.Combine(output, "Library"));
                        var theme = Create("ThemeDefinition"); var themeType = theme.GetType(); var callbackType = typeof(Action<>).MakeGenericType(themeType);
                        var callback = Expression.Lambda(callbackType, Expression.Empty(), Expression.Parameter(themeType)).Compile();
                        await Render(window, (FrameworkElement)Create("ThemesPage", engine, library, null), output, "themes-gallery");
                        var editor = (FrameworkElement)Create("ThemeEditor", theme, monitors, callback);
                        await Render(window, editor, output, "theme-overview");
                        var tabs = Find<TabControl>(editor)!;
                        for (int i = 1; i < tabs.Items.Count; i++) { tabs.SelectedIndex = i; await Render(window, editor, output, "theme-tab-" + i); }
                        ((IDisposable)editor).Dispose();
                    }
                    else
                    {
                        var optionsPage = plugin.CreateOptionsPage();
                        await Render(window, optionsPage, output, id);
                        if (id == "windows-tweaks" && visualOnly)
                        {
                            window.Width = 720; await Render(window, optionsPage, output, "windows-tweaks-compact");
                            window.Width = 480; window.Height = 650; await Render(window, optionsPage, output, "windows-tweaks-narrow");
                            window.Width = 1000; window.Height = 800;
                        }
                        if (id == "sticky-notes")
                        {
                            var editor = (FrameworkElement)Activator.CreateInstance(assembly.GetType("Desktop_Frames.Notes.NoteEditor", true)!, new JObject { ["Title"] = "Project notes", ["Note"] = new JObject { ["Text"] = "A place to collect ideas.\nReview the new desktop plugins.", ["Color"] = 2 } }, "fixture")!;
                            await Render(window, editor, output, "note-editor");
                        }
                        if (id == "screen-capture" && !visualOnly)
                        {
                            var service = assembly.GetType("Desktop_Frames.Capture.CaptureService", true)!;
                            var image = (BitmapSource)service.GetMethod("Window")!.Invoke(null, new object[] { new WindowInteropHelper(window).Handle })!;
                            if (image.PixelWidth < 100 || image.PixelHeight < 100) throw new Exception("Native fixture capture was empty.");
                            service.GetMethod("SavePng")!.Invoke(null, new object[] { image, Path.Combine(output, "native-window-capture.png") });
                        }
                    }
                    plugin.Stop();
                }
                if (visualOnly)
                {
                    FrameDataManager.FrameData = new System.Collections.Generic.List<dynamic>();
                    await Render(window, new ScrollViewer { Content = new PluginsSetupControl(packages.Select(p => new FeatureState(p, false)).ToArray(), (_, _) => { }), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, output, "feature-library");
                    foreach (string id in new[] { "monitoring", "widgets" })
                    {
                        var plugin = FeatureCatalog.Load(packages.Single(p => p.Manifest.Id == id));
                        var page = plugin.CreateOptionsPage(); await Render(window, page, output, id);
                        if (id == "monitoring") { plugin.NavigateOptions(page, "advanced"); await Render(window, page, output, "monitoring-advanced"); }
                        window.Content = null; plugin.Stop();
                    }
                }
                File.WriteAllText(Path.Combine(output, "result.txt"), visualOnly
                    ? "PASS: real WPF plugin pages and component tabs with fixture display data. No native appearance/capture checks or Windows changes."
                    : "PASS: four independent packages; discovery without loading; real WPF pages and component tabs; native wallpaper/display/font reads; native fixture window capture to PNG. No Windows appearance changes applied.");
                exit = 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(output, "result.txt"), ex.ToString()); }
            finally { engine?.Dispose(); window.Close(); app.Shutdown(exit); }
        };
        window.Show(); app.Run(); return exit;
    }
    private static async Task Render(Window window, FrameworkElement content, string output, string name)
    {
        // Match the real Options host: never add scrolling that the plugin did not supply.
        window.Content = content;
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        if (content.ActualWidth < 150 || content.ActualHeight < 150) throw new Exception(name + " did not lay out.");
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
    }
    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T found) return found;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) if (Find<T>(VisualTreeHelper.GetChild(parent, i)) is T item) return item;
        return null;
    }
}
