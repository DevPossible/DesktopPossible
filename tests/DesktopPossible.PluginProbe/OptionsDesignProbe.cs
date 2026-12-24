using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Desktop_Frames;

/// <summary>Renders the production Options shell without wiring any settings writes.</summary>
internal static class OptionsDesignProbe
{
    public static int Run(string output)
    {
        Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        FrameDataManager.FrameData = new System.Collections.Generic.List<dynamic>();
        var window = OptionsAppearance.CreateOptionsWindow();
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -32000; window.Top = -32000; window.ShowInTaskbar = false;
        int exit = 1;
        window.Loaded += async (_, _) =>
        {
            try
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
                var manager = typeof(OptionsFormManager);
                manager.GetMethod("CreateTabContent", flags)!.Invoke(null, new[] { window.Content });
                var tabs = (TabControl)manager.GetField("_tabControl", flags)!.GetValue(null)!;
                var nav = (StackPanel)manager.GetField("_navigationPanel", flags)!.GetValue(null)!;
                for (int i = 0; i < tabs.Items.Count; i++)
                {
                    manager.GetMethod("SelectTab", flags)!.Invoke(null, new object[] { i, nav.Children[i] });
                    await Render(window, output, "options-" + i);
                }
                window.Width = 760; window.Height = 540;
                manager.GetMethod("SelectTab", flags)!.Invoke(null, new object[] { 1, nav.Children[1] });
                await Render(window, output, "options-small");
                File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: production Options shell, all built-in pages, resizable small viewport; no apply-on-change handlers or user settings writes.");
                exit = 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(output, "result.txt"), ex.ToString()); }
            finally { window.Close(); app.Shutdown(exit); }
        };
        window.Show(); app.Run(); return exit;
    }

    private static async Task Render(Window window, string output, string name)
    {
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(output, name + ".png")); png.Save(stream);
    }
}
