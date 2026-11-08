using System;
using System.Threading.Tasks;
using System.Windows;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Widgets;

public interface IWidgetOptionsBrowser : IDisposable
{
    FrameworkElement View { get; }
    Task LoadAsync(WidgetDefinition definition, JObject options);
    Task<JObject> ReadAsync();
}

public sealed class WidgetOptionsBrowser : IWidgetOptionsBrowser
{
    private readonly WebWidgetBrowser _browser;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _disposed;
    public WidgetOptionsBrowser(string? dataRoot = null) => _browser = new WebWidgetBrowser(dataRoot);
    public FrameworkElement View => _browser.View;
    public async Task LoadAsync(WidgetDefinition definition, JObject options)
    {
        if (WebWidgetBrowser.IsElevated()) throw new InvalidOperationException("Restart DesktopPossible normally to configure widgets.");
        _browser.StatusChanged += OnStatus;
        await _browser.InitializeAsync(WidgetNavigation.ProfileName("options", definition.Id));
        if (_disposed) return;
        _browser.NavigateOptions(definition, options);
        await _ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
    private void OnStatus(string? status)
    {
        if (status == null) _ready.TrySetResult();
        else if (status != "Loading…") _ready.TrySetException(new ArgumentException(status));
    }
    public Task<JObject> ReadAsync() => _browser.ReadOptionsAsync();
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _ready.TrySetCanceled(); _browser.StatusChanged -= OnStatus; _browser.Dispose();
    }
}
