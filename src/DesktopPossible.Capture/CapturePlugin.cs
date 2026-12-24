using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using Forms = System.Windows.Forms;

namespace Desktop_Frames.Capture;

public sealed class CapturePlugin : OptionsFeature
{
    public override FrameworkElement CreateOptionsPage() => new CapturePage();
}
public sealed class CapturePage : FeatureOptionsPage
{
    private readonly TextBlock _status = FeatureUi.Text("Choose what to capture. Nothing is uploaded or saved automatically.", 13, FeatureUi.Muted);
    private bool _busy;
    public CapturePage()
    {
        var page = FeatureUi.Page("Screen Capture", "Capture something useful, review it, then decide where it belongs."); Content = page;
        var settings = new StackPanel(); var delay = FeatureUi.Choice(settings, "Delay before capture", new[] { 0, 3, 5, 10 }, 0);
        page.Children.Add(FeatureUi.Card("1 · Prepare", "The Options window hides during capture. Escape cancels a region selection.", settings));
        var cards = new WrapPanel(); page.Children.Add(cards);
        void Card(string title, string hint, Action capture)
        {
            var actions = new WrapPanel(); FeatureUi.Button(actions, "Capture " + title.ToLowerInvariant(), capture, true);
            var card = FeatureUi.Card(title, hint, actions); card.Width = 295; card.MinHeight = 155; card.Margin = new Thickness(0, 8, 12, 8); cards.Children.Add(card);
        }
        Card("Region", "Drag a rectangle anywhere across your displays.", () => Capture(async () =>
        {
            var bounds = Forms.SystemInformation.VirtualScreen; var image = CaptureService.Screen(bounds); var picker = new RegionPicker(image, bounds);
            return picker.ShowDialog() == true ? picker.Result : null;
        }, (int)delay.SelectedItem));
        Card("Desktop", "All connected displays in one image, including their arrangement.", () => Capture(() => Task.FromResult<BitmapSource?>(CaptureService.Screen(Forms.SystemInformation.VirtualScreen)), (int)delay.SelectedItem));
        var source = new StackPanel(); var monitors = Forms.Screen.AllScreens;
        var monitor = FeatureUi.Choice(source, "Display", monitors.Select((s, i) => $"Display {i + 1} · {s.Bounds.Width} × {s.Bounds.Height}" + (s.Primary ? " · Primary" : "")).ToArray(), ""); monitor.SelectedIndex = 0;
        FeatureUi.Button(source, "Capture display", () => Capture(() => Task.FromResult<BitmapSource?>(CaptureService.Screen(monitors[monitor.SelectedIndex].Bounds)), (int)delay.SelectedItem), true);
        page.Children.Add(FeatureUi.Card("One display", "Choose a specific monitor.", source));
        var app = new StackPanel(); var windows = FeatureUi.Choice(app, "Application window", CaptureService.Windows(), "");
        var buttons = new WrapPanel(); app.Children.Add(buttons); FeatureUi.Button(buttons, "Refresh windows", () => windows.ItemsSource = CaptureService.Windows());
        FeatureUi.Button(buttons, "Capture window", () =>
        {
            if (windows.SelectedItem is not CaptureWindow selected) { _status.Text = "Choose an application window first."; return; }
            Capture(async () => await Task.Run(() => CaptureService.Window(selected.Handle)).WaitAsync(TimeSpan.FromSeconds(5)), (int)delay.SelectedItem);
        }, true);
        page.Children.Add(FeatureUi.Card("Application", "Some protected or GPU-rendered windows may appear blank. Use Region for those applications.", app));
        page.Children.Add(_status);
    }
    private async void Capture(Func<Task<BitmapSource?>> capture, int delay)
    {
        if (_busy) return; _busy = true; var owner = Window.GetWindow(this);
        try
        {
            owner?.Hide(); await Task.Delay(TimeSpan.FromMilliseconds(250 + delay * 1000));
            var image = await capture(); owner?.Show();
            if (image != null) CaptureReview.Show(image); else _status.Text = "Capture cancelled.";
        }
        catch (Exception ex) { _status.Text = ex is InvalidOperationException or ArgumentException ? ex.Message : "Capture could not complete. Try Region or check that the display is available."; }
        finally { owner?.Show(); _busy = false; }
    }
}

public sealed class RegionPicker : Window
{
    public BitmapSource? Result { get; private set; }
    private readonly Grid _surface = new();
    private readonly Border _selection = new() { BorderBrush = Brushes.White, BorderThickness = new Thickness(2), Background = new SolidColorBrush(Color.FromArgb(40, 70, 150, 240)), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden };
    private Point? _start;
    public RegionPicker(BitmapSource image, System.Drawing.Rectangle bounds)
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Cursor = Cursors.Cross; Background = Brushes.Black;
        _surface.Children.Add(new Image { Source = image, Stretch = Stretch.Fill }); _surface.Children.Add(_selection);
        _surface.Children.Add(new TextBlock { Text = "Drag to capture · Esc to cancel", Background = Brushes.Black, Foreground = Brushes.White, Padding = new Thickness(14), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false }); Content = _surface;
        SourceInitialized += (_, _) => SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0040);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { DialogResult = false; } };
        _surface.MouseLeftButtonDown += (_, e) => { _start = e.GetPosition(_surface); _surface.CaptureMouse(); };
        _surface.MouseMove += (_, e) =>
        {
            if (_start is not { } start) return; var end = e.GetPosition(_surface); _selection.Visibility = Visibility.Visible;
            _selection.Margin = new Thickness(Math.Max(0, Math.Min(start.X, end.X)), Math.Max(0, Math.Min(start.Y, end.Y)), 0, 0);
            _selection.Width = Math.Abs(end.X - start.X); _selection.Height = Math.Abs(end.Y - start.Y);
        };
        _surface.MouseLeftButtonUp += (_, e) =>
        {
            if (_start is not { } start) return; _surface.ReleaseMouseCapture(); _start = null; var end = e.GetPosition(_surface);
            try { Result = new CroppedBitmap(image, CaptureService.CropBounds(start.X, start.Y, end.X, end.Y, _surface.ActualWidth, _surface.ActualHeight, image.PixelWidth, image.PixelHeight)); Result.Freeze(); DialogResult = true; }
            catch (ArgumentException) { _selection.Visibility = Visibility.Hidden; }
        };
    }
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}

public static class CaptureReview
{
    public static void Show(BitmapSource image)
    {
        var dock = new DockPanel { Margin = new Thickness(22) };
        var header = FeatureUi.Text($"Review capture · {image.PixelWidth} × {image.PixelHeight}", 23); DockPanel.SetDock(header, Dock.Top); dock.Children.Add(header);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); dock.Children.Add(footer);
        var status = FeatureUi.Text("Your capture stays in memory until you save, copy, or create a frame.", 13, FeatureUi.Muted); footer.Children.Add(status);
        var actions = new WrapPanel(); footer.Children.Add(actions); var window = FeatureUi.Dialog("Review screen capture", dock, 1000, 760);
        FeatureUi.Button(actions, "Save PNG…", () => FeatureUi.Run(status, () =>
        {
            var dialog = new SaveFileDialog { Filter = "PNG image|*.png", FileName = "Capture-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png" };
            if (dialog.ShowDialog(window) != true) return; CaptureService.SavePng(image, dialog.FileName); status.Text = "Saved PNG.";
        }), true);
        FeatureUi.Button(actions, "Copy image", () => FeatureUi.Run(status, () => { Clipboard.SetImage(image); status.Text = "Copied to clipboard."; }));
        FeatureUi.Button(actions, "Create image frame", () => FeatureUi.Run(status, () =>
        {
            dynamic frame = FrameDataManager.CreateNewFrame("Screen Capture", "Image", 100, 100);
            ImageFramemanager.SetFromBitmap(frame, image); FrameDataManager.SaveFrameData(); Framemanager.CreateFrame(frame, Framemanager.GetOrCreateTargetChecker()); status.Text = "Created an image frame in the current profile.";
        }));
        FeatureUi.Button(actions, "Close", window.Close);
        dock.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(35, 42, 53)), Padding = new Thickness(16), Child = new Image { Source = image, Stretch = Stretch.Uniform } }); window.ShowDialog();
    }
}
