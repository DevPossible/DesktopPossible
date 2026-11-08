using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Desktop_Frames;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// No compile-time widget/WebView2 references: exercises the shipped dynamic payload.
internal static class WidgetProbe
{
    public static int Run(string plugins, string results)
    {
        results = Path.GetFullPath(results); Directory.CreateDirectory(results);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new NonActivatingWindow { Width = 480, Height = 400, Left = -32000, Top = -32000, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent };
        int exitCode = 1;
        window.Loaded += async (_, _) =>
        {
            try { await Check(plugins, results, window).WaitAsync(TimeSpan.FromSeconds(60)); File.WriteAllText(Path.Combine(results, "result.txt"), "PASS: dynamic loading, JavaScript, calculator, calendar, profile isolation/persistence, navigation filtering, frame layout, live configuration and browser disposal."); exitCode = 0; }
            catch (Exception ex) { File.WriteAllText(Path.Combine(results, "result.txt"), ex.ToString()); }
            finally { window.Close(); app.Shutdown(exitCode); }
        };
        window.Show(); app.Run(); return exitCode;
    }
    private static async Task Check(string plugins, string results, Window window)
    {
        var package = FeatureCatalog.Discover(Path.GetFullPath(plugins)).Single(p => p.Manifest.Id == "widgets");
        var feature = FeatureCatalog.Load(package); feature.Start(); _ = feature.CreateOptionsPage();
        var assembly = feature.GetType().Assembly;
        if (AssemblyLoadContext.GetLoadContext(assembly) == AssemblyLoadContext.Default) throw new Exception("Default load context used.");
        var browserType = assembly.GetType("Desktop_Frames.Widgets.WebWidgetBrowser", true)!;
        var templateType = assembly.GetType("Desktop_Frames.Widgets.WidgetTemplates", true)!;
        var navigation = assembly.GetType("Desktop_Frames.Widgets.WidgetNavigation", true)!;
        string Profile(string id) => (string)navigation.GetMethod("ProfileName")!.Invoke(null, new object[] { "probe", id })!;
        object Template(string name) => templateType.GetMethod("Create")!.Invoke(null, new object[] { name })!;
        async Task<object> Open(string id)
        {
            object browser = Activator.CreateInstance(browserType, Path.Combine(results, "Data"))!;
            window.Content = browserType.GetProperty("View")!.GetValue(browser);
            await (Task)browserType.GetMethod("InitializeAsync")!.Invoke(browser, new object[] { Profile(id) })!;
            return browser;
        }
        object Core(object browser)
        {
            object view = browserType.GetProperty("View")!.GetValue(browser)!;
            return view.GetType().GetProperty("CoreWebView2")!.GetValue(view)!;
        }
        async Task<string> Script(object browser, string code) => await (Task<string>)Core(browser).GetType().GetMethod("ExecuteScriptAsync")!.Invoke(Core(browser), new object[] { code })!;
        async Task Load(object browser, object settings, string title)
        {
            var complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Action<string?> status = message => { if (message == null) complete.TrySetResult(); };
            var evt = browserType.GetEvent("StatusChanged")!; evt.AddEventHandler(browser, status);
            try
            {
                browserType.GetMethod("Navigate")!.Invoke(browser, new[] { settings });
                await complete.Task.WaitAsync(TimeSpan.FromSeconds(20));
                if (await Script(browser, "document.title") != JsonConvert.SerializeObject(title)) throw new Exception("Wrong document: " + title);
            }
            finally { evt.RemoveEventHandler(browser, status); }
        }
        using (var first = (IDisposable)await Open("first"))
        {
            using var website = new FixtureWebsite();
            object webSettings = JsonConvert.DeserializeObject(JsonConvert.SerializeObject(new { Address = website.Address }), assembly.GetType("Desktop_Frames.Widgets.WidgetSettings", true)!)!;
            await Load(first, webSettings, "Website fixture");
            if (await Script(first, "document.querySelector('input').value='42';document.querySelector('input').value") != "\"42\"") throw new Exception("Website input failed.");
            await Load(first, Template("Calculator"), "Calculator");
            if (await Script(first, "key('2');key('+');key('3');key('=');document.querySelector('output').textContent") != "\"5\"") throw new Exception("Calculator failed.");
            await Script(first, "localStorage.setItem('probe','kept')");
            await Load(first, Template("Calendar"), "Calendar");
            if (await Script(first, "document.querySelectorAll('#days .today').length") != "1") throw new Exception("Calendar failed.");
            await Load(first, Template("Contact card"), "Contact card");
            await Load(first, Template("HTML / JavaScript"), "My widget");
            await Script(first, "document.querySelector('button').click()");
            if (await Script(first, "document.querySelector('button').textContent") != "\"Hello from JavaScript!\"") throw new Exception("JavaScript failed.");
            var core = Core(first); core.GetType().GetMethod("Navigate")!.Invoke(core, new object[] { "file:///C:/Windows/win.ini" });
            await Task.Delay(300);
            if (await Script(first, "location.protocol") != "\"https:\"") throw new Exception("Local file navigation escaped policy.");
        }
        using (var second = (IDisposable)await Open("second"))
        {
            await Load(second, Template("Calculator"), "Calculator");
            if (await Script(second, "localStorage.getItem('probe')") != "null") throw new Exception("Profiles share storage.");
        }
        using (var reopened = (IDisposable)await Open("first"))
        {
            await Load(reopened, Template("Calculator"), "Calculator");
            if (await Script(reopened, "localStorage.getItem('probe')") != "\"kept\"") throw new Exception("Storage did not persist.");
        }
        // Exercise the production plugin host, placeholder-to-live startup and stretching in a transparent frame.
        var runtime = new FeatureRuntime(new[] { package }, new Dictionary<string, bool> { ["widgets"] = true }, _ => feature, (_, _) => { });
        typeof(PluginManager).GetField("_runtime", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, runtime); runtime.StartEnabled();
        var frame = new JObject { ["Id"] = "widgets-probe-" + Guid.NewGuid().ToString("N"), ["Title"] = "Probe", ["FeatureId"] = "widgets", ["ItemsType"] = "WebWidget" };
        var parent = new DockPanel(); PluginManager.CreateFrameContent(frame, parent);
        var host = (ContentControl)parent.Children[0]; var view = (FrameworkElement)((DockPanel)host.Content).Children[0];
        // Redirect the production view's browser factory to the probe's temporary data directory.
        var factoryField = view.GetType().GetField("_create", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var create = System.Linq.Expressions.Expression.New(browserType.GetConstructor(new[] { typeof(string) })!, System.Linq.Expressions.Expression.Constant(Path.Combine(results, "Data")));
        factoryField.SetValue(view, System.Linq.Expressions.Expression.Lambda(factoryField.FieldType, create).Compile());
        window.Content = parent;
        // A new blank frame is configured after it has already loaded.
        await Task.Delay(100); view.GetType().GetMethod("Apply")!.Invoke(view, new[] { Template("Calculator") });
        object? liveBrowser = null;
        for (int i = 0; i < 200; i++)
        {
            liveBrowser = view.GetType().GetField("_browser", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(view);
            if (liveBrowser != null && (string)view.GetType().GetProperty("Status")!.GetValue(view)! == "") break;
            await Task.Delay(50);
        }
        if (liveBrowser == null || (string)view.GetType().GetProperty("Status")!.GetValue(view)! != "") throw new Exception("Live frame did not start: " + view.GetType().GetProperty("Status")!.GetValue(view));
        window.UpdateLayout(); var browserView = (FrameworkElement)browserType.GetProperty("View")!.GetValue(liveBrowser)!;
        if (browserView.ActualWidth < 400 || browserView.ActualHeight < 250) throw new Exception("Browser does not fill the frame.");
        if (await Script(liveBrowser, "document.documentElement.scrollHeight > innerHeight") != "false") throw new Exception("Calculator does not fit the default frame.");
        var liveCore = Core(liveBrowser); var capture = liveCore.GetType().GetMethod("CapturePreviewAsync")!;
        using (var png = File.Create(Path.Combine(results, "calculator.png")))
            await (Task)capture.Invoke(liveCore, new[] { Enum.ToObject(capture.GetParameters()[0].ParameterType, 0), (object)png })!;
        var editorType = assembly.GetType("Desktop_Frames.Widgets.WidgetEditor", true)!;
        var settingsType = assembly.GetType("Desktop_Frames.Widgets.WidgetSettings", true)!;
        var saveType = typeof(Action<,>).MakeGenericType(typeof(string), settingsType);
        var parameter1 = System.Linq.Expressions.Expression.Parameter(typeof(string)); var parameter2 = System.Linq.Expressions.Expression.Parameter(settingsType);
        var save = System.Linq.Expressions.Expression.Lambda(saveType, System.Linq.Expressions.Expression.Empty(), parameter1, parameter2).Compile();
        frame["Widget"] = JObject.FromObject(Template("Calculator"));
        var editor = (FrameworkElement)Activator.CreateInstance(editorType, frame, save, (Action)(() => { }))!;
        editor.Width = 650; editor.Measure(new Size(650, 1000)); editor.Arrange(new Rect(0, 0, 650, editor.DesiredSize.Height)); editor.UpdateLayout();
        var bitmap = new RenderTargetBitmap(650, (int)Math.Ceiling(editor.ActualHeight), 96, 96, PixelFormats.Pbgra32); bitmap.Render(editor);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using (var png = File.Create(Path.Combine(results, "editor.png"))) encoder.Save(png);
        window.Content = null; runtime.Stop();
        foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name!.StartsWith("Microsoft.Web.WebView2")))
            if (!Path.GetFullPath(loaded.Location).StartsWith(package.Directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new Exception("Browser dependency escaped plugin folder.");
    }

    private sealed class FixtureWebsite : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        public string Address { get; }
        public FixtureWebsite()
        {
            _listener.Start(); Address = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port + "/";
            _ = Serve();
        }
        private async Task Serve()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    using var stream = client.GetStream(); var buffer = new byte[8192]; int read = 0;
                    while (read < buffer.Length)
                    {
                        int received = await stream.ReadAsync(buffer.AsMemory(read));
                        if (received == 0) break;
                        read += received;
                        if (Encoding.ASCII.GetString(buffer, 0, read).Contains("\r\n\r\n")) break;
                    }
                    if (read == 0) continue;
                    byte[] body = Encoding.UTF8.GetBytes("<!doctype html><title>Website fixture</title><input aria-label='Test input'>");
                    byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(header); await stream.WriteAsync(body);
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or IOException) { }
        }
        public void Dispose() => _listener.Stop();
    }
}
