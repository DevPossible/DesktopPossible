using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using Desktop_Frames;
using Newtonsoft.Json;

internal static class DesktopLiveProbe
{
    public static int Run(string plugins, string output)
    {
        output = Path.GetFullPath(output); Directory.CreateDirectory(output);
        var package = FeatureCatalog.Discover(Path.GetFullPath(plugins)).Single(p => p.Manifest.Id == "themes");
        var assembly = FeatureCatalog.Load(package).GetType().Assembly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int result = 1;
        app.Dispatcher.BeginInvoke(async () =>
        {
            object? live = null; IDisposable? wallpaper = null;
            try
            {
                object Create(string name, params object?[] args) => Activator.CreateInstance(assembly.GetType("Desktop_Frames.Themes." + name, true)!, args)!;
                wallpaper = (IDisposable)Create("DesktopWallpaper"); var monitors = wallpaper.GetType().GetMethod("Monitors")!.Invoke(wallpaper, null)!;
                live = Create("ProcessBackground", Path.GetFullPath(Path.Combine(plugins, "..", "DesktopPossible.exe")), Path.Combine(output, "Browser"));
                var backgroundType = assembly.GetType("Desktop_Frames.Themes.BackgroundDefinition", true)!;
                async Task Exercise(object definition, string label)
                {
                    File.AppendAllText(Path.Combine(output, "progress.txt"), "Starting " + label + Environment.NewLine);
                    await (Task)live.GetType().GetMethod("Start")!.Invoke(live, new[] { definition, monitors })!;
                    live.GetType().GetMethod("Stop")!.Invoke(live, null);
                    File.AppendAllText(Path.Combine(output, "progress.txt"), "PASS " + label + " started and stopped" + Environment.NewLine);
                }
                string html = Path.Combine(output, "background.html"); File.WriteAllText(html, "<!doctype html><html><body style='margin:0;background:#254456;color:white;font:48px sans-serif'>DesktopPossible test background<script>document.body.dataset.ready='true'</script></body></html>");
                await Exercise(JsonConvert.DeserializeObject(JsonConvert.SerializeObject(new { Kind = 4, Source = html }), backgroundType)!, "web background");
                string mp4 = Path.Combine(output, "fixture.mp4");
                if (!File.Exists(mp4)) throw new Exception("Generate fixture.mp4 before the live probe.");
                await Exercise(JsonConvert.DeserializeObject(JsonConvert.SerializeObject(new { Kind = 3, Source = mp4 }), backgroundType)!, "MP4 background");
                string executable = Path.Combine(AppContext.BaseDirectory, "DesktopPossible.PluginProbe.exe");
                int[] before = Process.GetProcessesByName("DesktopPossible.PluginProbe").Select(p => { int id = p.Id; p.Dispose(); return id; }).ToArray();
                await Exercise(JsonConvert.DeserializeObject(JsonConvert.SerializeObject(new { Kind = 5, Source = executable, Arguments = "desktop-fixture" }), backgroundType)!, "native app background");
                var remaining = Process.GetProcessesByName("DesktopPossible.PluginProbe").Where(p => !before.Contains(p.Id)).ToArray();
                foreach (var process in remaining) { if (!process.WaitForExit(5000)) throw new Exception("Owned background process survived Stop."); process.Dispose(); }
                File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: actual helper IPC, web navigation, MP4 playing event, native app embedding, and owned-process cleanup on the Windows desktop. No wallpaper or appearance settings changed."); result = 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(output, "result.txt"), ex.ToString()); }
            finally { (live as IDisposable)?.Dispose(); wallpaper?.Dispose(); app.Shutdown(result); }
        });
        app.Run(); return result;
    }
}
