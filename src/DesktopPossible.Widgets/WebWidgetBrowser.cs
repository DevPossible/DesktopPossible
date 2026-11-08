using System;
using System.IO;
using System.Security.Principal;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Desktop_Frames.Widgets;

public sealed class WebWidgetBrowser : IWidgetBrowser
{
    static WebWidgetBrowser()
    {
        string directory = Path.GetDirectoryName(typeof(WebWidgetBrowser).Assembly.Location)!;
        string native = Path.Combine(directory, "runtimes", "win-" + RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(), "native");
        if (!File.Exists(Path.Combine(native, "WebView2Loader.dll"))) native = directory;
        // Dynamic plugins do not inherit the host's native DLL search directory.
        CoreWebView2Environment.SetLoaderDllFolderPath(native);
    }
    private readonly WebView2CompositionControl _view = new() { DefaultBackgroundColor = System.Drawing.Color.White, AllowExternalDrop = false };
    private readonly string _dataRoot;
    private string _contentDirectory = "";
    private bool _localContent;
    private bool _disposed;
    public FrameworkElement View => _view;
    public event Action<string?>? StatusChanged;
    public WebWidgetBrowser(string? dataRoot = null) => _dataRoot = dataRoot ?? WidgetNavigation.BrowserDataRoot;
    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
    public static string RuntimeVersion()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException) { return "Not installed"; }
    }
    public async Task InitializeAsync(string profileName)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WebWidgetBrowser));
        if (!Regex.IsMatch(profileName, "\\A[a-f0-9]{64}\\z")) throw new ArgumentException("Invalid widget browser profile.");
        Directory.CreateDirectory(_dataRoot);
        var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(_dataRoot, "Browser"));
        if (_disposed) return;
        var options = environment.CreateCoreWebView2ControllerOptions(); options.ProfileName = profileName;
        await _view.EnsureCoreWebView2Async(environment, options);
        if (_disposed) return;
        _contentDirectory = Path.Combine(_dataRoot, "Content", profileName);
        var core = _view.CoreWebView2;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false; // retain the frame context menu
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.NavigationStarting += (_, e) =>
        {
            if (WidgetNavigation.CanNavigate(e.Uri, _localContent)) { StatusChanged?.Invoke("Loading…"); return; }
            e.Cancel = true; StatusChanged?.Invoke("This widget can open web addresses only.");
        };
        core.NavigationCompleted += (_, e) => StatusChanged?.Invoke(e.IsSuccess ? null : "Page could not load (" + e.WebErrorStatus + "). Use Reload to try again.");
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (e.IsUserInitiated && WidgetNavigation.IsWebAddress(e.Uri)) core.Navigate(e.Uri);
            else StatusChanged?.Invoke("Popup blocked. Open the page directly in this widget.");
        };
        core.PermissionRequested += (_, e) => { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; StatusChanged?.Invoke("This site requested a permission that desktop widgets do not grant."); };
        core.DownloadStarting += (_, e) => { e.Cancel = true; StatusChanged?.Invoke("Downloads are disabled in widgets. Use your browser to download this file."); };
        core.ServerCertificateErrorDetected += (_, e) => e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
        core.LaunchingExternalUriScheme += (_, e) => { e.Cancel = true; StatusChanged?.Invoke("External app links are disabled in widgets."); };
        core.ProcessFailed += (_, _) => StatusChanged?.Invoke("The browser stopped. Use Restart browser to recover.");
    }
    public void Navigate(WidgetSettings settings)
    {
        if (_disposed || _view.CoreWebView2 == null) return;
        settings.Validate(); _view.ZoomFactor = settings.ZoomPercent / 100d;
        var core = _view.CoreWebView2;
        _localContent = settings.Source == WidgetSource.Html;
        core.ClearVirtualHostNameToFolderMapping(WidgetNavigation.LocalHost);
        if (_localContent)
        {
            Directory.CreateDirectory(_contentDirectory);
            AtomicFile.WriteAllText(Path.Combine(_contentDirectory, "index.html"), settings.Html);
            core.SetVirtualHostNameToFolderMapping(WidgetNavigation.LocalHost, _contentDirectory, CoreWebView2HostResourceAccessKind.Deny);
            core.Navigate(WidgetNavigation.LocalAddress);
        }
        else core.Navigate(settings.Address.Trim());
    }
    public void Reload() => BrowserAction(() => _view.CoreWebView2?.Reload());
    public void Back() => BrowserAction(() => { if (_view.CoreWebView2?.CanGoBack == true) _view.CoreWebView2.GoBack(); });
    public void Forward() => BrowserAction(() => { if (_view.CoreWebView2?.CanGoForward == true) _view.CoreWebView2.GoForward(); });
    private void BrowserAction(Action action)
    {
        if (_disposed) return;
        try { action(); }
        catch (InvalidOperationException) { StatusChanged?.Invoke("The browser stopped. Use Restart browser to recover."); }
        catch (COMException) { StatusChanged?.Invoke("The browser stopped. Use Restart browser to recover."); }
    }
    public void Dispose() { if (_disposed) return; _disposed = true; StatusChanged = null; _view.Dispose(); }
}
