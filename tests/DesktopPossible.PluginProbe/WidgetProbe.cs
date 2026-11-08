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
            try { await Check(plugins, results, window).WaitAsync(TimeSpan.FromSeconds(60)); File.WriteAllText(Path.Combine(results, "result.txt"), "PASS: dynamic loading, browser isolation, built-in and custom widget options, parameter mounting, validation, library chooser, frame layout and disposal."); exitCode = 0; }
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
        var allDefinitions = assembly.GetType("Desktop_Frames.Widgets.WidgetLibrary", true)!.GetMethod("BuiltIns")!.Invoke(null, null)!;
        var definitions = ((System.Collections.IEnumerable)allDefinitions).Cast<object>().ToArray();
        object Definition(string id) => definitions.Single(d => (string)d.GetType().GetProperty("Id")!.GetValue(d)! == "builtin-" + id);
        JObject Defaults(object definition) => (JObject)definition.GetType().GetProperty("Defaults")!.GetValue(definition)!;
        object LibrarySettings(string id, JObject? options = null) => JsonConvert.DeserializeObject(new JObject { ["Source"] = 2, ["Definition"] = JObject.FromObject(Definition(id)), ["Options"] = options ?? Defaults(Definition(id)) }.ToString(), assembly.GetType("Desktop_Frames.Widgets.WidgetSettings", true)!)!;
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
        using (var configuration = (IDisposable)await Open("options"))
        {
            foreach (object definition in definitions)
            {
                var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Action<string?> changed = message => { if (message == null) ready.TrySetResult(); else if (message != "Loading…") ready.TrySetException(new Exception(message)); };
                var evt = browserType.GetEvent("StatusChanged")!; evt.AddEventHandler(configuration, changed);
                try
                {
                    browserType.GetMethod("NavigateOptions")!.Invoke(configuration, new[] { definition, Defaults(definition) }); await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
                    var saved = await (Task<JObject>)browserType.GetMethod("ReadOptionsAsync")!.Invoke(configuration, null)!;
                    if (!JToken.DeepEquals(saved, Defaults(definition))) throw new Exception("Widget options did not round-trip: " + definition.GetType().GetProperty("Name")!.GetValue(definition));
                }
                finally { evt.RemoveEventHandler(configuration, changed); }
            }
            await Load(configuration, LibrarySettings("calculator", JObject.Parse("""{"accent":"#ff0000","showKeyboardHelp":false}""")), "Calculator");
            if (await Script(configuration, "document.querySelector('small').hidden") != "true") throw new Exception("Calculator settings were not mounted.");
            if (await Script(configuration, "document.querySelector('.eq').style.backgroundColor") != "\"rgb(255, 0, 0)\"") throw new Exception("Calculator accent was not applied.");
            await Load(configuration, LibrarySettings("contact", JObject.Parse("""{"name":"<script>alert(1)</script>","email":"test@example.com","phone":"123","location":"Here"}""")), "Contact card");
            if (JsonConvert.DeserializeObject<string>(await Script(configuration, "document.querySelector('#name').textContent")) != "<script>alert(1)</script>" || await Script(configuration, "document.querySelector('#name script')===null") != "true") throw new Exception("Contact values were not safely mounted.");
            await Load(configuration, LibrarySettings("calendar", JObject.Parse("""{"weekStartsOn":1,"showToday":false}""")), "Calendar");
            if (await Script(configuration, "document.querySelector('footer').hidden") != "true") throw new Exception("Calendar settings were not mounted.");
            var customJson = new JObject
            {
                ["Id"] = "probe-custom", ["Name"] = "Custom greeting", ["Category"] = "Samples",
                ["Html"] = "<!doctype html><title>Custom greeting</title><h1></h1><script>window.desktopWidget={mount(o){document.querySelector('h1').textContent=o.message}};</script>",
                ["OptionsHtml"] = "<!doctype html><input id='message'><script>window.desktopWidgetOptions={load(o){document.querySelector('input').value=o.message},save(){const message=document.querySelector('input').value;if(!message)throw Error('Message required.');return {message}}};</script>",
                ["Defaults"] = new JObject { ["message"] = "Original" }
            };
            object custom = customJson.ToObject(definitions[0].GetType())!;
            var readyCustom = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Action<string?> customStatus = message => { if (message == null) readyCustom.TrySetResult(); };
            var customEvent = browserType.GetEvent("StatusChanged")!; customEvent.AddEventHandler(configuration, customStatus);
            try { browserType.GetMethod("NavigateOptions")!.Invoke(configuration, new[] { custom, customJson["Defaults"] }); await readyCustom.Task.WaitAsync(TimeSpan.FromSeconds(15)); }
            finally { customEvent.RemoveEventHandler(configuration, customStatus); }
            await Script(configuration, "document.querySelector('input').value=''");
            bool rejected = false;
            try { await (Task<JObject>)browserType.GetMethod("ReadOptionsAsync")!.Invoke(configuration, null)!; }
            catch (ArgumentException ex) when (ex.Message == "Message required.") { rejected = true; }
            if (!rejected) throw new Exception("Options validation did not prevent a save.");
            await Script(configuration, "document.querySelector('input').value='Saved through my own form'");
            var customOptions = await (Task<JObject>)browserType.GetMethod("ReadOptionsAsync")!.Invoke(configuration, null)!;
            object customSettings = new JObject { ["Source"] = 2, ["Definition"] = customJson, ["Options"] = customOptions }.ToObject(assembly.GetType("Desktop_Frames.Widgets.WidgetSettings", true)!)!;
            await Load(configuration, customSettings, "Custom greeting");
            if (JsonConvert.DeserializeObject<string>(await Script(configuration, "document.querySelector('h1').textContent")) != "Saved through my own form") throw new Exception("Custom widget did not receive its saved parameters.");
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
        frame["Widget"] = JObject.FromObject(LibrarySettings("calculator"));
        var optionsBrowserType = assembly.GetType("Desktop_Frames.Widgets.WidgetOptionsBrowser", true)!;
        var optionsFactoryType = editorType.GetConstructors().Single().GetParameters()[4].ParameterType;
        var optionsCreate = System.Linq.Expressions.Expression.New(optionsBrowserType.GetConstructor(new[] { typeof(string) })!, System.Linq.Expressions.Expression.Constant(Path.Combine(results, "OptionsData")));
        var optionsFactory = System.Linq.Expressions.Expression.Lambda(optionsFactoryType, optionsCreate).Compile();
        var editor = (FrameworkElement)Activator.CreateInstance(editorType, frame, save, (Action)(() => { }), allDefinitions, optionsFactory)!;
        window.Width = 860; window.Height = 720; window.Content = editor;
        await (Task)editorType.GetProperty("Ready")!.GetValue(editor)!;
        if ((string)editorType.GetProperty("Error")!.GetValue(editor)!.GetType().GetProperty("Text")!.GetValue(editorType.GetProperty("Error")!.GetValue(editor))! != "") throw new Exception("Chooser options did not load.");
        window.UpdateLayout();
        var hostedOptions = editorType.GetField("_browser", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(editor)!;
        var optionsBrowser = hostedOptions.GetType().GetField("_browser", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(hostedOptions)!;
        var optionsView = (FrameworkElement)browserType.GetProperty("View")!.GetValue(optionsBrowser)!;
        if (optionsView.ActualWidth < 300 || optionsView.ActualHeight < 200) throw new Exception("Options page does not fill the chooser.");
        var optionsCore = Core(optionsBrowser); var optionsCapture = optionsCore.GetType().GetMethod("CapturePreviewAsync")!;
        using (var png = File.Create(Path.Combine(results, "options.png")))
            await (Task)optionsCapture.Invoke(optionsCore, new[] { Enum.ToObject(optionsCapture.GetParameters()[0].ParameterType, 0), (object)png })!;
        var bitmap = new RenderTargetBitmap(860, 720, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using (var png = File.Create(Path.Combine(results, "editor.png"))) encoder.Save(png);
        ((IDisposable)editor).Dispose(); window.Content = null; runtime.Stop();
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
