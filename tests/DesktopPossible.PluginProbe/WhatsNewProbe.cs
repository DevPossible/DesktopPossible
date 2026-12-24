using System;
using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Desktop_Frames;

internal static class WhatsNewProbe
{
    public static int Run(string output)
    {
        Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Title = "What's New probe", Width = 820, Height = 720, Left = -32000, Top = -32000, ShowInTaskbar = false, Background = Brushes.White };
        var content = new WhatsNewContent(WhatsNew.CurrentVersion, WhatsNew.ReadChangelog(), window.Close); window.Content = content;
        int exit = 1;
        window.Loaded += (_, _) => window.Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                window.UpdateLayout();
                var bounds = content.Preference.TransformToAncestor(window).TransformBounds(new Rect(content.Preference.RenderSize));
                if (bounds.Bottom > window.ActualHeight || content.Preference.ActualHeight < 10) throw new Exception("Preference is not visible at the bottom of the dialog.");
                if (content.Changelog.ActualHeight < 300) throw new Exception("Changelog viewport is too small.");
                string rendered = new TextRange(content.Changelog.Document.ContentStart, content.Changelog.Document.ContentEnd).Text;
                if (!rendered.Contains("What's New dialog") || !rendered.Contains("Changelog")) throw new Exception("Bundled changelog was not rendered.");
                var bitmap = new RenderTargetBitmap(820, 720, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using (var stream = File.Create(Path.Combine(output, "whats-new.png"))) png.Save(stream);
                File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: embedded full changelog, native WPF dialog, scrollable content and visible shared preference footer."); exit = 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(output, "result.txt"), ex.ToString()); }
            finally { window.Close(); app.Shutdown(exit); }
        }), DispatcherPriority.ApplicationIdle);
        window.Show(); app.Run(); return exit;
    }
}
