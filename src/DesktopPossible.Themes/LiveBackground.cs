using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;
using Forms = System.Windows.Forms;

namespace Desktop_Frames.Themes;

public interface ILiveBackground : IDisposable
{
    Task Start(BackgroundDefinition definition, WallpaperMonitor[] monitors);
    void Stop();
}
/// <summary>Native child surfaces avoid WPF composition locks when Explorer reparents/resizes them.</summary>
public sealed class LiveBackground : ILiveBackground
{
    private const string PlayerAddress = "https://player.desktoppossible.invalid/index.html";
    static LiveBackground()
    {
        string directory = Path.GetDirectoryName(typeof(LiveBackground).Assembly.Location)!;
        string native = Path.Combine(directory, "runtimes", "win-" + RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(), "native");
        CoreWebView2Environment.SetLoaderDllFolderPath(File.Exists(Path.Combine(native, "WebView2Loader.dll")) ? native : directory);
    }
    private readonly List<Forms.Form> _windows = new();
    private readonly List<WebView2> _web = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly string _browserRoot;
    private Process? _process;
    private IntPtr _appWindow, _appStyle, _desktop;
    private BackgroundDefinition? _definition;
    private WallpaperMonitor[] _monitors = Array.Empty<WallpaperMonitor>();
    private CancellationTokenSource? _lifetime;
    private bool _paused;
    public event Action<string>? Failed;
    public event Action<string>? StageChanged;
    public LiveBackground() : this(null) { }
    public LiveBackground(string? browserRoot)
    {
        _browserRoot = browserRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopPossible", "BackgroundBrowserData");
        _timer.Tick += Tick;
    }
    public async Task Start(BackgroundDefinition definition, WallpaperMonitor[] monitors)
    {
        Stop(); if (!definition.IsLive) return;
        definition.Validate(true); var lifetime = _lifetime = new CancellationTokenSource(); var cancellation = lifetime.Token;
        _definition = definition; _monitors = definition.Monitor.Length == 0 ? monitors : monitors.Where(m => m.Id == definition.Monitor).ToArray();
        if (_monitors.Length == 0) throw new InvalidOperationException("The selected display is disconnected.");
        _desktop = DesktopSurface.Find(); StageChanged?.Invoke("Desktop surface found.");
        try
        {
            if (definition.Kind == BackgroundKind.Application)
            {
                _process = Process.Start(new ProcessStartInfo(definition.Source, definition.Arguments) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(definition.Source)!, WindowStyle = ProcessWindowStyle.Hidden })
                    ?? throw new InvalidOperationException("The background app could not start.");
                var process = _process;
                for (int i = 0; i < 100; i++)
                {
                    cancellation.ThrowIfCancellationRequested(); process.Refresh();
                    if (process.HasExited) throw new InvalidOperationException("The background app exited or handed off to another instance. Choose an app that creates its own window.");
                    var handle = process.MainWindowHandle != IntPtr.Zero ? process.MainWindowHandle : DesktopSurface.ProcessWindow((uint)process.Id);
                    if (handle != IntPtr.Zero) { _appWindow = handle; break; }
                    await Task.Delay(100, cancellation);
                }
                if (_appWindow == IntPtr.Zero) throw new InvalidOperationException("The background app did not create a window within 10 seconds.");
                _appStyle = DesktopSurface.GetWindowLongPtr(_appWindow, -16);
                DesktopSurface.Attach(_appWindow, _desktop, Bounds(_monitors));
            }
            else
            {
                var environment = await CoreWebView2Environment.CreateAsync(null, _browserRoot).WaitAsync(TimeSpan.FromSeconds(30), cancellation);
                var areas = definition.Fit == WallpaperFit.Span ? new[] { Bounds(_monitors) } : _monitors;
                foreach (var area in areas)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var window = new Forms.Form
                    {
                        FormBorderStyle = Forms.FormBorderStyle.None,
                        ShowInTaskbar = false,
                        StartPosition = Forms.FormStartPosition.Manual,
                        Location = new System.Drawing.Point(-32000, -32000),
                        Size = new System.Drawing.Size(400, 300),
                        BackColor = System.Drawing.ColorTranslator.FromHtml(definition.Color)
                    };
                    _windows.Add(window);
                    var browser = new WebView2 { Dock = Forms.DockStyle.Fill, AllowExternalDrop = false }; _web.Add(browser); window.Controls.Add(browser); window.Show();
                    StageChanged?.Invoke("Creating native browser surface.");
                    await browser.EnsureCoreWebView2Async(environment).WaitAsync(TimeSpan.FromSeconds(30), cancellation); cancellation.ThrowIfCancellationRequested();
                    var core = browser.CoreWebView2; bool video = definition.Kind == BackgroundKind.Video;
                    core.Settings.AreHostObjectsAllowed = false; core.Settings.IsWebMessageEnabled = video; core.Settings.AreDevToolsEnabled = false;
                    core.Settings.AreDefaultContextMenusEnabled = false; core.Settings.AreDefaultScriptDialogsEnabled = false; core.IsMuted = definition.Muted;
                    core.NewWindowRequested += (_, e) => e.Handled = true; core.DownloadStarting += (_, e) => e.Cancel = true;
                    core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
                    core.NavigationStarting += (_, e) =>
                    {
                        if (!(video && e.Uri == "about:blank") && !BackgroundDefinition.IsWeb(e.Uri) && !e.Uri.StartsWith("https://background.desktoppossible.invalid/", StringComparison.Ordinal)) e.Cancel = true;
                    };
                    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    core.NavigationCompleted += (_, e) =>
                    {
                        if (e.IsSuccess) { if (!video) ready.TrySetResult(); }
                        else { ready.TrySetException(new InvalidOperationException("The background page could not load (" + e.WebErrorStatus + "). Check its address or local assets.")); Failed?.Invoke("The background page could not load."); }
                    };
                    if (video)
                    {
                        core.WebMessageReceived += (_, e) =>
                        {
                            if (e.Source != PlayerAddress) return;
                            try
                            {
                                string message = e.TryGetWebMessageAsString();
                                if (message == "ready") ready.TrySetResult();
                                else if (message == "failed") { ready.TrySetException(new InvalidOperationException("The video could not play. Try an H.264 MP4 with supported audio.")); Failed?.Invoke("Video playback failed."); }
                            }
                            catch (ArgumentException) { }
                        };
                        core.SetVirtualHostNameToFolderMapping("background.desktoppossible.invalid", Path.GetDirectoryName(definition.Source)!, CoreWebView2HostResourceAccessKind.DenyCors);
                        core.AddWebResourceRequestedFilter(PlayerAddress, CoreWebView2WebResourceContext.Document);
                        core.WebResourceRequested += (_, e) =>
                        {
                            if (e.Request.Uri == PlayerAddress) e.Response = environment.CreateWebResourceResponse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(VideoDocument(definition))), 200, "OK", "Content-Type: text/html; charset=utf-8");
                        };
                        core.Navigate(PlayerAddress);
                    }
                    else if (BackgroundDefinition.IsWeb(definition.Source)) core.Navigate(definition.Source);
                    else
                    {
                        core.SetVirtualHostNameToFolderMapping("background.desktoppossible.invalid", Path.GetDirectoryName(definition.Source)!, CoreWebView2HostResourceAccessKind.DenyCors);
                        core.Navigate("https://background.desktoppossible.invalid/" + Uri.EscapeDataString(Path.GetFileName(definition.Source)));
                    }
                    await ready.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellation);
                }
                // Create every controller before cross-process parenting can change the process DPI context.
                for (int i = 0; i < _windows.Count; i++) { DesktopSurface.Attach(_windows[i].Handle, _desktop, areas[i]); StageChanged?.Invoke("Native background attached."); }
            }
            cancellation.ThrowIfCancellationRequested(); _timer.Start();
        }
        catch { if (_lifetime == lifetime) Stop(); throw; }
    }
    public static string VideoDocument(BackgroundDefinition background)
    {
        string fit = background.Fit switch { WallpaperFit.Stretch => "fill", WallpaperFit.Fit => "contain", WallpaperFit.Center => "none", _ => "cover" };
        string source = JsonConvert.SerializeObject("https://background.desktoppossible.invalid/" + Uri.EscapeDataString(Path.GetFileName(background.Source)), new JsonSerializerSettings { StringEscapeHandling = StringEscapeHandling.EscapeHtml });
        return "<!doctype html><html><head><meta charset='utf-8'><style>html,body{margin:0;width:100%;height:100%;overflow:hidden;background:" + background.Color +
            "}video{width:100%;height:100%;object-fit:" + fit + "}</style></head><body><video id='video' loop autoplay playsinline " + (background.Muted ? "muted" : "") +
            "></video><script>const v=document.getElementById('video');v.volume=" + (background.Volume / 100.0).ToString(System.Globalization.CultureInfo.InvariantCulture) +
            ";v.addEventListener('playing',()=>chrome.webview.postMessage('ready'));v.addEventListener('error',()=>chrome.webview.postMessage('failed'));v.src=" + source +
            ";v.play().catch(()=>chrome.webview.postMessage('failed'));</script></body></html>";
    }
    public static Stretch StretchFor(WallpaperFit fit) => fit switch { WallpaperFit.Stretch => Stretch.Fill, WallpaperFit.Fit => Stretch.Uniform, WallpaperFit.Center => Stretch.None, _ => Stretch.UniformToFill };
    public static WallpaperMonitor Bounds(WallpaperMonitor[] monitors)
    {
        if (monitors.Length == 0) throw new ArgumentException("No displays are available.");
        int x = monitors.Min(m => m.X), y = monitors.Min(m => m.Y); return new("", x, y, monitors.Max(m => m.X + m.Width) - x, monitors.Max(m => m.Y + m.Height) - y);
    }
    private async void Tick(object? sender, EventArgs e)
    {
        if (_definition == null) return;
        if (!DesktopSurface.IsWindow(_desktop)) { Stop(); Failed?.Invoke("Windows Explorer restarted. Reapply the background to reconnect it."); return; }
        bool pause = (_definition.PauseOnBattery && Forms.SystemInformation.PowerStatus.PowerLineStatus == Forms.PowerLineStatus.Offline) ||
            (_definition.PauseWhenFullScreen && DesktopSurface.FullScreen(_monitors));
        if (pause == _paused) return; _paused = pause; bool video = _definition.Kind == BackgroundKind.Video;
        foreach (var browser in _web.ToArray())
        {
            try
            {
                if (video) await browser.CoreWebView2.ExecuteScriptAsync(pause ? "document.getElementById('video').pause()" : "document.getElementById('video').play()");
                else if (pause) { browser.Visible = false; await browser.CoreWebView2.TrySuspendAsync(); }
                else { browser.CoreWebView2.Resume(); browser.Visible = true; }
            }
            catch { /* Disposal can race asynchronous pause/resume. */ }
        }
    }
    public void Stop()
    {
        _lifetime?.Cancel(); _lifetime?.Dispose(); _lifetime = null; _timer.Stop();
        foreach (var browser in _web) browser.Dispose(); _web.Clear();
        foreach (var window in _windows) { window.Close(); window.Dispose(); }
        _windows.Clear();
        if (_process != null)
        {
            try
            {
                if (!_process.HasExited)
                {
                    if (_appWindow != IntPtr.Zero && DesktopSurface.IsWindow(_appWindow)) { DesktopSurface.SetParent(_appWindow, IntPtr.Zero); DesktopSurface.SetWindowLongPtr(_appWindow, -16, _appStyle); }
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException) { }
            finally { _process.Dispose(); _process = null; }
        }
        _appWindow = IntPtr.Zero; _definition = null; _paused = false;
    }
    public void Dispose() => Stop();
}

internal static class DesktopSurface
{
    public static IntPtr ProcessWindow(uint processId)
    {
        IntPtr result = IntPtr.Zero;
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out uint id);
            if (id == processId && GetWindow(handle, 4) == IntPtr.Zero && GetWindowRect(handle, out var rect) && rect.Right > rect.Left && rect.Bottom > rect.Top) result = handle;
            return result == IntPtr.Zero;
        }, IntPtr.Zero);
        return result;
    }
    public static IntPtr Find()
    {
        var progman = FindWindow("Progman", null); if (progman == IntPtr.Zero) throw new InvalidOperationException("Windows Explorer's desktop is unavailable.");
        SendMessageTimeout(progman, 0x052c, new IntPtr(0xD), new IntPtr(1), 2, 1000, out _);
        // Newer Windows 11 builds nest the wallpaper worker under Progman.
        var worker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
        if (worker != IntPtr.Zero) return worker;
        SendMessageTimeout(progman, 0x052c, IntPtr.Zero, IntPtr.Zero, 2, 1000, out _);
        EnumWindows((window, _) =>
        {
            if (FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) worker = FindWindowEx(IntPtr.Zero, window, "WorkerW", null);
            return worker == IntPtr.Zero;
        }, IntPtr.Zero);
        if (worker == IntPtr.Zero) throw new InvalidOperationException("This Windows desktop does not expose a compatible live-background surface. Use an image background or retry after restarting Explorer.");
        return worker;
    }
    public static void Attach(IntPtr handle, IntPtr parent, WallpaperMonitor bounds)
    {
        long style = GetWindowLongPtr(handle, -16).ToInt64(); SetWindowLongPtr(handle, -16, new IntPtr((style & ~0x80CF0000L) | 0x40000000L));
        Marshal.SetLastPInvokeError(0); var previous = SetParent(handle, parent);
        if (previous == IntPtr.Zero && Marshal.GetLastPInvokeError() != 0) throw new InvalidOperationException("This application's window cannot be hosted on the desktop (permissions or display scaling may differ).");
        Place(handle, parent, bounds);
    }
    public static void Place(IntPtr handle, IntPtr parent, WallpaperMonitor bounds)
    {
        var point = new NativePoint { X = bounds.X, Y = bounds.Y }; ScreenToClient(parent, ref point);
        if (!SetWindowPos(handle, IntPtr.Zero, point.X, point.Y, bounds.Width, bounds.Height, 0x4074)) throw new InvalidOperationException("The background window could not be positioned.");
    }
    public static bool FullScreen(WallpaperMonitor[] monitors)
    {
        var window = GetForegroundWindow(); GetWindowThreadProcessId(window, out uint pid); if (pid == Environment.ProcessId || window == IntPtr.Zero) return false;
        var name = new System.Text.StringBuilder(128); GetClassName(window, name, name.Capacity); if (name.ToString() is "Progman" or "WorkerW") return false;
        if (!GetWindowRect(window, out var rect)) return false;
        return monitors.Any(m => rect.Left <= m.X && rect.Top <= m.Y && rect.Right >= m.X + m.Width && rect.Bottom >= m.Y + m.Height);
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    private delegate bool EnumWindow(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string name, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string name, string? title);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindow callback, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr hwnd, ref NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out DesktopRect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int count);
}
