using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Desktop_Frames.Widgets;

public sealed class WidgetView : DockPanel, IDisposable
{
    private readonly Func<IWidgetBrowser> _create;
    private readonly Func<bool> _isElevated;
    private readonly string _profileName;
    private readonly ContentControl _content = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8), Foreground = Brushes.DimGray };
    private readonly WrapPanel _toolbar = new();
    private readonly StackPanel _statusPanel = new();
    private readonly DispatcherTimer _refresh = new();
    private readonly Button _runtimeLink;
    private IWidgetBrowser? _browser;
    private NonActivatingWindow? _window;
    private WidgetSettings _settings;
    private int _generation;
    private bool _disposed;
    public string FrameId { get; }
    public string Status => _status.Text;
    public bool HasBrowser => _browser != null;
    public WidgetView(string frameId, string profile, WidgetSettings settings, Action configure,
        Func<IWidgetBrowser>? create = null, Func<bool>? isElevated = null)
    {
        FrameId = frameId; _profileName = WidgetNavigation.ProfileName(profile, frameId);
        _settings = settings.Copy(); _create = create ?? (() => new WebWidgetBrowser()); _isElevated = isElevated ?? WebWidgetBrowser.IsElevated;
        Background = Brushes.White; ClipToBounds = true;
        AddButton(_toolbar, "←", () => _browser?.Back(), "Back"); AddButton(_toolbar, "→", () => _browser?.Forward(), "Forward");
        AddButton(_toolbar, "Reload", () => _browser?.Reload()); AddButton(_toolbar, "Configure…", configure);
        SetDock(_toolbar, Dock.Top); Children.Add(_toolbar);
        _statusPanel.Children.Add(_status);
        var recovery = new WrapPanel(); _statusPanel.Children.Add(recovery);
        AddButton(recovery, "Configure…", configure); AddButton(recovery, "Restart browser", async () => { StopBrowser(); await StartAsync(); });
        _runtimeLink = AddButton(recovery, "Get WebView2 Runtime…", () =>
        {
            try { Process.Start(new ProcessStartInfo("https://developer.microsoft.com/microsoft-edge/webview2/") { UseShellExecute = true }); }
            catch { ShowStatus("Could not open the runtime download page. Visit Microsoft's WebView2 website in your browser."); }
        });
        _runtimeLink.Visibility = Visibility.Collapsed;
        SetDock(_statusPanel, Dock.Top); Children.Add(_statusPanel); Children.Add(_content);
        _refresh.Tick += (_, _) => { if (IsVisible) _browser?.Reload(); };
        Loaded += async (_, _) => { WidgetFrameManager.Register(this); AttachFocus(); await StartAsync(); };
        Unloaded += (_, _) => { WidgetFrameManager.Unregister(this); DetachFocus(); StopBrowser(); };
        PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (_window != null && _browser != null) _window.BeginKeyboardInteractiveEdit(_browser.View);
        };
        UpdateToolbar(); ShowStatus("Loading widget…");
    }
    private static Button AddButton(Panel panel, string title, Action action, string? tooltip = null)
    {
        var button = new Button { Content = title, ToolTip = tooltip ?? title, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(3) };
        button.Click += (_, _) => action(); panel.Children.Add(button); return button;
    }
    public async Task StartAsync()
    {
        if (_disposed || _browser != null) return;
        int generation = ++_generation;
        try
        {
            _settings.Validate();
            if (_isElevated()) { ShowStatus("Restart DesktopPossible normally to use web widgets. The sensor helper can remain elevated separately."); return; }
            ShowStatus("Loading…"); _runtimeLink.Visibility = Visibility.Collapsed;
            var browser = _create(); _browser = browser;
            browser.StatusChanged += ShowStatus; _content.Content = browser.View;
            await browser.InitializeAsync(_profileName);
            if (_disposed || generation != _generation) return;
            browser.Navigate(_settings); StartRefresh();
        }
        catch (Exception ex)
        {
            if (_disposed || generation != _generation) return;
            StopBrowser();
            bool missingRuntime = ex is Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException;
            _runtimeLink.Visibility = missingRuntime ? Visibility.Visible : Visibility.Collapsed;
            ShowStatus(missingRuntime ? "Microsoft Edge WebView2 Runtime is required. Install it, then choose Restart browser."
                : ex is ArgumentException ? ex.Message : "Widget could not start (" + ex.GetType().Name + "). Try Restart browser.");
        }
    }
    public void Apply(WidgetSettings settings)
    {
        settings.Validate(); _settings = settings.Copy(); UpdateToolbar();
        try { if (_browser == null && IsLoaded) _ = StartAsync(); else { _browser?.Navigate(_settings); StartRefresh(); } }
        catch { StopBrowser(); ShowStatus("Widget could not refresh. Use Restart browser."); }
    }
    public void Reload() => _browser?.Reload();
    private void UpdateToolbar() => _toolbar.Visibility = _settings.ShowToolbar ? Visibility.Visible : Visibility.Collapsed;
    private void StartRefresh()
    {
        _refresh.Stop();
        if (_browser != null && _settings.RefreshSeconds > 0) { _refresh.Interval = TimeSpan.FromSeconds(_settings.RefreshSeconds); _refresh.Start(); }
    }
    private void ShowStatus(string? message)
    {
        _status.Text = message ?? ""; _statusPanel.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }
    private void AttachFocus()
    {
        _window = Window.GetWindow(this) as NonActivatingWindow;
        if (_window != null) _window.Deactivated += OnDeactivated;
    }
    private void OnDeactivated(object? sender, EventArgs e) => _window?.EndKeyboardInteractiveEdit();
    private void DetachFocus()
    {
        if (_window != null) { _window.Deactivated -= OnDeactivated; _window.EndKeyboardInteractiveEdit(); _window = null; }
    }
    private void StopBrowser()
    {
        _generation++; _refresh.Stop();
        var browser = _browser; _browser = null; _content.Content = null;
        if (browser != null) { browser.StatusChanged -= ShowStatus; browser.Dispose(); }
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        WidgetFrameManager.Unregister(this); DetachFocus(); StopBrowser();
    }
}
