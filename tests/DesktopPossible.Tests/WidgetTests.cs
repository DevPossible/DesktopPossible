using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Desktop_Frames.Widgets;
using Desktop_Frames;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class WidgetSettingsTests
{
    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("http://localhost:8080/app?x=1#test", true)]
    [InlineData("HTTPS://EXAMPLE.COM", true)]
    [InlineData("https://[::1]:8080/", true)]
    [InlineData("https://example.com/path?q=mailto:test", true)]
    [InlineData("example.com", false)]
    [InlineData("file:///C:/secret.txt", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,hello", false)]
    [InlineData("ftp://example.com", false)]
    [InlineData("mailto:a@example.com", false)]
    [InlineData("ms-settings:privacy", false)]
    [InlineData("\\\\server\\share", false)]
    [InlineData("https://user:secret@example.com", false)]
    [InlineData("https://widget.desktoppossible.invalid/index.html", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void WebsitePolicy(string? address, bool allowed) => WidgetNavigation.IsWebAddress(address).ShouldBe(allowed);

    [Theory]
    [InlineData("https://widget.desktoppossible.invalid/index.html", true)]
    [InlineData("https://widget.desktoppossible.invalid/path#fragment", true)]
    [InlineData("http://widget.desktoppossible.invalid/index.html", false)]
    [InlineData("https://widget.desktoppossible.invalid:444/index.html", false)]
    [InlineData("https://widget.desktoppossible.invalid.evil.test/index.html", true)]
    [InlineData("file:///C:/Windows/win.ini", false)]
    [InlineData("about:blank", false)]
    public void LocalContentNavigationPolicy(string address, bool allowed) => WidgetNavigation.CanNavigate(address, true).ShouldBe(allowed);

    [Fact]
    public void WebsiteCannotNavigateToLocalContentOrigin()
    {
        WidgetNavigation.CanNavigate(WidgetNavigation.LocalAddress, false).ShouldBeFalse();
        WidgetNavigation.IsWebAddress("https://example.com/" + new string('a', 8192)).ShouldBeFalse();
    }
    [Theory]
    [InlineData(25, 0)]
    [InlineData(100, 10)]
    [InlineData(300, 3600)]
    public void AcceptsBounds(int zoom, int refresh) => new WidgetSettings { Address = "https://example.com", ZoomPercent = zoom, RefreshSeconds = refresh }.Validate();
    [Theory]
    [InlineData(24, 0)]
    [InlineData(301, 0)]
    [InlineData(100, -1)]
    [InlineData(100, 1)]
    [InlineData(100, 9)]
    [InlineData(100, 3601)]
    public void RejectsOutOfRange(int zoom, int refresh) => Should.Throw<ArgumentException>(() => new WidgetSettings { Address = "https://example.com", ZoomPercent = zoom, RefreshSeconds = refresh }.Validate());
    [Fact]
    public void ValidatesSourceHtmlAndVersion()
    {
        Should.Throw<ArgumentException>(() => new WidgetSettings().Validate());
        Should.Throw<ArgumentException>(() => new WidgetSettings { Source = (WidgetSource)123 }.Validate());
        Should.Throw<ArgumentException>(() => new WidgetSettings { Version = 2 }.Validate());
        Should.Throw<ArgumentException>(() => new WidgetSettings { Source = WidgetSource.Html, Html = "  " }.Validate());
        Should.Throw<ArgumentException>(() => new WidgetSettings { Source = WidgetSource.Html, Html = new string('x', WidgetSettings.MaximumHtmlLength + 1) }.Validate());
        Should.Throw<ArgumentException>(() => new WidgetSettings { Address = "https://example.com", Html = null! }.Validate());
        new WidgetSettings { Source = WidgetSource.Html, Html = new string('x', WidgetSettings.MaximumHtmlLength) }.Validate();
    }
    [Fact]
    public void ApplyingValidSettingsPreservesUnrelatedFieldsAndRoundTrips()
    {
        var frame = JObject.Parse("""{"Title":"Original","Width":500,"Widget":{"Future":42}}""");
        var settings = new WidgetSettings { Address = "https://example.com", ShowToolbar = false, ZoomPercent = 150, RefreshSeconds = 60 };
        settings.Apply(frame, "  Calendar  ");
        frame["Title"]!.Value<string>().ShouldBe("Calendar"); frame["Width"]!.Value<int>().ShouldBe(500);
        frame["FeatureId"]!.Value<string>().ShouldBe("widgets"); frame["ItemsType"]!.Value<string>().ShouldBe("WebWidget");
        frame["Widget"]!["Future"]!.Value<int>().ShouldBe(42);
        var restored = WidgetSettings.Read(JObject.Parse(frame.ToString()));
        restored.Address.ShouldBe(settings.Address); restored.ShowToolbar.ShouldBeFalse(); restored.ZoomPercent.ShouldBe(150); restored.RefreshSeconds.ShouldBe(60);
        var copy = settings.Copy(); copy.ZoomPercent = 25; settings.ZoomPercent.ShouldBe(150);
    }
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyNameCannotMutateFrame(string name)
    {
        var frame = new JObject { ["Title"] = "Original" }; string before = frame.ToString();
        Should.Throw<ArgumentException>(() => new WidgetSettings { Address = "https://example.com" }.Apply(frame, name)); frame.ToString().ShouldBe(before);
    }
    [Fact]
    public void RejectsLongNameAndLeavesFrameIntact()
    {
        var frame = new JObject(); Should.Throw<ArgumentException>(() => new WidgetSettings { Address = "https://example.com" }.Apply(frame, new string('a', 201))); frame.Count.ShouldBe(0);
        new WidgetSettings { Address = "https://example.com" }.Apply(frame, new string('a', 200));
    }
    [Fact]
    public void DefaultSettingsAndCorruptData()
    {
        var defaults = WidgetSettings.Read(new JObject()); defaults.ZoomPercent.ShouldBe(100); defaults.RefreshSeconds.ShouldBe(0); defaults.ShowToolbar.ShouldBeFalse();
        Should.Throw<Newtonsoft.Json.JsonException>(() => WidgetSettings.Read(JObject.Parse("""{"Widget":"corrupt"}""")));
    }
    [Fact]
    public void BrowserProfilesAreStableUniqueAndSafeForWebView2AndPaths()
    {
        string first = WidgetNavigation.ProfileName("../profile", "frame/a");
        first.ShouldBe(WidgetNavigation.ProfileName("../profile", "frame/a"));
        first.Length.ShouldBe(64); first.All(c => char.IsAsciiHexDigitLower(c)).ShouldBeTrue();
        first.ShouldNotBe(WidgetNavigation.ProfileName("other", "frame/a")); first.ShouldNotBe(WidgetNavigation.ProfileName("../profile", "frame/b"));
        WidgetNavigation.ProfileName("a", "bc").ShouldNotBe(WidgetNavigation.ProfileName("ab", "c"));
        WidgetNavigation.BrowserDataRoot.ShouldEndWith("DesktopPossible\\WidgetBrowserData");
    }
    [Theory]
    [InlineData("HTML / JavaScript")]
    [InlineData("Calculator")]
    [InlineData("Calendar")]
    [InlineData("Contact card")]
    [InlineData("Map")]
    public void StartersAreValidAndFresh(string name)
    {
        var settings = WidgetTemplates.Create(name); settings.Validate(); settings.ShouldNotBeSameAs(WidgetTemplates.Create(name));
        if (settings.Source == WidgetSource.Html) settings.Html.ShouldContain("<!doctype html>");
    }
    [Fact]
    public void StartersDoNotAcceptArbitraryFiles()
    {
        Should.Throw<ArgumentException>(() => WidgetTemplates.Create("../../secret")); WidgetTemplates.Create("Web address").Address.ShouldBeEmpty();
    }
}

public class WidgetViewTests
{
    private sealed class Browser : IWidgetBrowser
    {
        public FrameworkElement View { get; } = new Border();
        public event Action<string?>? StatusChanged;
        public Task Initialization { get; set; } = Task.CompletedTask;
        public int Navigations, Reloads, Disposals;
        public WidgetSettings? Settings;
        public string Profile = "";
        public bool FailNavigation;
        public Task InitializeAsync(string profileName) { Profile = profileName; return Initialization; }
        public void Navigate(WidgetSettings settings) { if (FailNavigation) throw new InvalidOperationException("private"); Navigations++; Settings = settings.Copy(); StatusChanged?.Invoke(null); }
        public void Reload() => Reloads++;
        public void Back() { }
        public void Forward() { }
        public void Dispose() => Disposals++;
        public void Status(string? text) => StatusChanged?.Invoke(text);
    }
    private static WidgetSettings Valid() => new() { Address = "https://example.com" };
    [Fact]
    public Task BrowserIsLazyConfiguredAndDisposedOnce() => OnSta(async () =>
    {
        var browser = new Browser(); int creations = 0;
        var view = new WidgetView("frame", "profile", Valid(), () => { }, () => { creations++; return browser; }, () => false);
        creations.ShouldBe(0); view.HasBrowser.ShouldBeFalse();
        await view.StartAsync(); await view.StartAsync(); creations.ShouldBe(1); browser.Navigations.ShouldBe(1); browser.Profile.ShouldBe(WidgetNavigation.ProfileName("profile", "frame"));
        view.Status.ShouldBeEmpty(); browser.Status("offline"); view.Status.ShouldBe("offline");
        var settings = Valid(); settings.ZoomPercent = 175; settings.ShowToolbar = false; view.Apply(settings); settings.ZoomPercent = 20;
        browser.Settings!.ZoomPercent.ShouldBe(175); view.Children[0].Visibility.ShouldBe(Visibility.Collapsed);
        view.Reload(); browser.Reloads.ShouldBe(1);
        view.Dispose(); view.Dispose(); browser.Disposals.ShouldBe(1); view.HasBrowser.ShouldBeFalse();
        browser.Status("stale"); view.Status.ShouldNotBe("stale"); await view.StartAsync(); creations.ShouldBe(1);
    });
    [Fact]
    public Task ElevatedOrInvalidWidgetsNeverCreateBrowser() => OnSta(async () =>
    {
        int created = 0; Func<IWidgetBrowser> factory = () => { created++; return new Browser(); };
        using var elevated = new WidgetView("id", "profile", Valid(), () => { }, factory, () => true);
        await elevated.StartAsync(); elevated.Status.ShouldContain("normally");
        using var invalid = new WidgetView("id", "profile", new(), () => { }, factory, () => false);
        await invalid.StartAsync(); invalid.Status.ShouldContain("address"); created.ShouldBe(0);
    });
    [Fact]
    public Task DisposalDuringInitializationPreventsLateNavigation() => OnSta(async () =>
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var browser = new Browser { Initialization = pending.Task };
        var view = new WidgetView("id", "profile", Valid(), () => { }, () => browser, () => false);
        var start = view.StartAsync(); view.Dispose(); pending.SetResult(); await start;
        browser.Navigations.ShouldBe(0); browser.Disposals.ShouldBe(1);
    });
    [Fact]
    public Task FailureCanRetryAndDoesNotLeakBrowserOrPrivateError() => OnSta(async () =>
    {
        var failed = new Browser { Initialization = Task.FromException(new Exception("secret")) }; var healthy = new Browser(); int attempt = 0;
        using var view = new WidgetView("id", "profile", Valid(), () => { }, () => ++attempt == 1 ? failed : healthy, () => false);
        await view.StartAsync(); failed.Disposals.ShouldBe(1); view.HasBrowser.ShouldBeFalse(); view.Status.ShouldNotContain("secret");
        await view.StartAsync(); healthy.Navigations.ShouldBe(1); view.HasBrowser.ShouldBeTrue();
        healthy.FailNavigation = true; view.Apply(Valid()); healthy.Disposals.ShouldBe(1); view.HasBrowser.ShouldBeFalse();
    });
    [Fact]
    public Task MissingRuntimeExplainsRecoveryAndDoesNotRetainBrowser() => OnSta(async () =>
    {
        var browser = new Browser { Initialization = Task.FromException(new Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException()) };
        using var view = new WidgetView("id", "profile", Valid(), () => { }, () => browser, () => false);
        await view.StartAsync(); view.Status.ShouldContain("WebView2 Runtime is required"); view.HasBrowser.ShouldBeFalse(); browser.Disposals.ShouldBe(1);
    });
    [Fact]
    public Task UnloadAndReloadCreatesFreshBrowserAndRejectsInvalidChanges() => OnSta(async () =>
    {
        var first = new Browser(); var second = new Browser(); int attempt = 0;
        using var view = new WidgetView("id", "profile", Valid(), () => { }, () => ++attempt == 1 ? first : second, () => false);
        await view.StartAsync(); Should.Throw<ArgumentException>(() => view.Apply(new())); first.Navigations.ShouldBe(1);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent)); first.Disposals.ShouldBe(1);
        await view.StartAsync(); second.Navigations.ShouldBe(1);
    });
    [Fact]
    public Task EditorValidatesDraftAndPreservesFrameUntilSave() => OnSta(async () =>
    {
        var frame = new JObject { ["Title"] = "Original", ["Widget"] = JObject.FromObject(Valid()) }; string before = frame.ToString();
        int saves = 0; WidgetSettings? saved = null; string? title = null;
        var browser = new FakeOptionsBrowser();
        using var editor = new WidgetEditor(frame, (name, settings) => { saves++; title = name; saved = settings; }, () => { }, WidgetLibrary.BuiltIns(), () => browser);
        await editor.Ready;
        editor.WidgetName.Text = " New name "; editor.Zoom.Text = "24"; await editor.SaveAsync(); saves.ShouldBe(0); editor.Error.Text.ShouldContain("25");
        editor.Zoom.Text = "abc"; await editor.SaveAsync(); saves.ShouldBe(0); editor.Error.Text.ShouldContain("whole number");
        editor.Zoom.Text = "125"; editor.Refresh.Text = "oops"; await editor.SaveAsync(); saves.ShouldBe(0);
        editor.Refresh.Text = "5"; await editor.SaveAsync(); saves.ShouldBe(0);
        editor.Refresh.Text = "20"; await editor.SaveAsync();
        saves.ShouldBe(1); title.ShouldBe("New name"); saved!.Source.ShouldBe(WidgetSource.Library); saved.ZoomPercent.ShouldBe(125); saved.RefreshSeconds.ShouldBe(20); saved.ShowToolbar.ShouldBeFalse();
        frame.ToString().ShouldBe(before); editor.Error.Text.ShouldBeEmpty();
    });
    [Fact]
    public Task EditorHandlesCorruptSettingsAndSaveFailure() => OnSta(async () =>
    {
        using var editor = new WidgetEditor(JObject.Parse("""{"Widget":"bad"}"""), (_, _) => throw new System.IO.IOException("secret"), () => { }, WidgetLibrary.BuiltIns(), () => new FakeOptionsBrowser());
        await editor.Ready; await editor.SaveAsync(); editor.Error.Text.ShouldContain("could not be saved"); editor.Error.Text.ShouldNotContain("secret");
    });
    internal sealed class FakeOptionsBrowser : IWidgetOptionsBrowser
    {
        public FrameworkElement View { get; } = new Border();
        public JObject Values = new();
        public Task Loading = Task.CompletedTask;
        public Task<JObject>? Reading;
        public int Disposals;
        public Task LoadAsync(WidgetDefinition definition, JObject options) { Values = options; return Loading; }
        public Task<JObject> ReadAsync() => Reading ?? Task.FromResult(Values);
        public void Dispose() => Disposals++;
    }
    internal static Task OnSta(Func<Task> action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(async () => { try { await action(); completion.SetResult(); } catch (Exception ex) { completion.SetException(ex); } finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); } });
            Dispatcher.Run();
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
    }
}

[Collection("Plugin options")]
public class WidgetOptionsTests
{
    [Fact]
    public Task OptionsListHandlesEmptyConfiguredAndCorruptFrames() => WidgetViewTests.OnSta(() =>
    {
        var original = FrameDataManager.FrameData;
        try
        {
            FrameDataManager.FrameData = new List<dynamic>();
            var feature = new WidgetsPlugin(); feature.Start();
            var options = (WidgetOptionsControl)feature.CreateOptionsPage(); options.Refresh();
            var contentPanel = (StackPanel)options.Content;
            var list = contentPanel.Children.OfType<ListView>().Single(); list.Items.Count.ShouldBe(0);
            var status = contentPanel.Children.OfType<TextBlock>().First(t => t.Text.StartsWith("No widgets"));
            contentPanel.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().Single(b => (string)b.Content == "Reload").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            status.Text.ShouldBe("Choose a widget first.");
            FrameDataManager.FrameData.Add(new JObject { ["Id"] = "web", ["Title"] = "Web", ["ItemsType"] = "WebWidget", ["Widget"] = JObject.FromObject(new WidgetSettings { Address = "https://example.com" }) });
            FrameDataManager.FrameData.Add(new JObject { ["Id"] = "html", ["ItemsType"] = "WebWidget", ["Widget"] = JObject.FromObject(WidgetTemplates.Create("Calendar")) });
            FrameDataManager.FrameData.Add(new JObject { ["Id"] = "bad", ["ItemsType"] = "WebWidget", ["Widget"] = "broken" });
            FrameDataManager.FrameData.Add(new JObject { ["Id"] = "text", ["ItemsType"] = "Text" });
            options.Refresh(); list.Items.Count.ShouldBe(3); WidgetFrameManager.Frames().Length.ShouldBe(3);
            list.SelectedIndex = 1; options.Refresh(); list.SelectedIndex.ShouldBe(1);
            feature.NavigateOptions(options, null); feature.RunCommand(new[] { "anything" }).ShouldBe(1);
            Should.Throw<ArgumentException>(() => feature.CreateFrame("Other"));
            var panel = new DockPanel(); feature.CreateFrameContent(FrameDataManager.FrameData[2], panel);
            ((TextBlock)panel.Children[0]).Text.ShouldContain("repair"); feature.Stop();
        }
        finally { FrameDataManager.FrameData = original; }
        return Task.CompletedTask;
    });
    [Fact]
    public Task PluginStopDisposesRegisteredViewsAndReloadTargetsOnlyOneFrame() => WidgetViewTests.OnSta(async () =>
    {
        var first = NSubstitute.Substitute.For<IWidgetBrowser>(); var second = NSubstitute.Substitute.For<IWidgetBrowser>();
        first.View.Returns(new Border()); second.View.Returns(new Border());
        first.InitializeAsync(NSubstitute.Arg.Any<string>()).Returns(Task.CompletedTask); second.InitializeAsync(NSubstitute.Arg.Any<string>()).Returns(Task.CompletedTask);
        using var one = new WidgetView("first", "profile", new() { Address = "https://example.com" }, () => { }, () => first, () => false);
        using var two = new WidgetView("second", "profile", new() { Address = "https://example.com" }, () => { }, () => second, () => false);
        one.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); two.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        await one.StartAsync(); await two.StartAsync(); WidgetFrameManager.Reload("first");
        first.Received(1).Reload(); second.DidNotReceive().Reload();
        new WidgetsPlugin().Stop(); first.Received(1).Dispose(); second.Received(1).Dispose();
    });
}
