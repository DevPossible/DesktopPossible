using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Desktop_Frames;
using NSubstitute;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

[CollectionDefinition("Plugin options", DisableParallelization = true)]
public class PluginOptionsCollection { }

[Collection("Plugin options")]
public class PluginOptionsTests
{
    private static FeaturePackage Package(string id) => new(new FeatureManifest { Id = id, Name = id, Assembly = id + ".dll", EntryPoint = "Feature" }, "unused");
    private static FieldInfo Field(Type type, string name) => type.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!;
    private static void Call(string name, params object[] args) => typeof(OptionsFormManager).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, args);

    [Fact]
    public Task EveryLoadedFeatureGetsItsOwnLazyOptionsPageAndDisableKeepsItUntilExit() => OnSta(() =>
    {
        var first = Substitute.For<IAppFeature>(); var second = Substitute.For<IAppFeature>();
        var firstPage = new StackPanel(); var secondPage = new StackPanel();
        first.CreateOptionsPage().Returns(firstPage); second.CreateOptionsPage().Returns(secondPage);
        var runtime = new FeatureRuntime(new[] { Package("first"), Package("second") }, new Dictionary<string, bool>(), p => p.Manifest.Id == "first" ? first : second, (_, _) => { });
        var runtimeField = Field(typeof(PluginManager), "_runtime"); var originalRuntime = runtimeField.GetValue(null);
        var tabsField = Field(typeof(OptionsFormManager), "_tabControl"); var originalTabs = tabsField.GetValue(null);
        var navField = Field(typeof(OptionsFormManager), "_navigationPanel"); var originalNav = navField.GetValue(null);
        var pages = (IDictionary)Field(typeof(OptionsFormManager), "_featurePages").GetValue(null)!;
        var selected = Field(typeof(OptionsFormManager), "_lastSelectedTabIndex"); var originalSelected = selected.GetValue(null);
        pages.Count.ShouldBe(0);
        var tabs = new TabControl(); var nav = new StackPanel();
        for (int i = 0; i < 9; i++) { tabs.Items.Add(new TabItem()); nav.Children.Add(new Button { Content = "Core" }); }
        try
        {
            runtimeField.SetValue(null, runtime); tabsField.SetValue(null, tabs); navField.SetValue(null, nav);
            Call("AddFeaturePages"); pages.Count.ShouldBe(0);
            runtime.SetEnabled("first", true); Call("AddFeaturePages");
            runtime.SetEnabled("second", true); Call("AddFeaturePages"); Call("AddFeaturePages");
            pages.Count.ShouldBe(2); tabs.Items.Count.ShouldBe(11);
            ((Button)nav.Children[9]).Content.ShouldBe("first"); ((Button)nav.Children[10]).Content.ShouldBe("second");
            first.DidNotReceive().CreateOptionsPage(); second.DidNotReceive().CreateOptionsPage();
            Call("SelectTab", 9, nav.Children[9]); ((TabItem)tabs.Items[9]).Content.ShouldBeSameAs(firstPage);
            Call("SelectTab", 10, nav.Children[10]); ((TabItem)tabs.Items[10]).Content.ShouldBeSameAs(secondPage);
            Call("SelectTab", 9, nav.Children[9]); first.Received(1).CreateOptionsPage();
            runtime.SetEnabled("first", false); Call("AddFeaturePages");
            tabs.Items.Count.ShouldBe(11); ((TabItem)tabs.Items[9]).Content.ShouldBeSameAs(firstPage); first.DidNotReceive().Stop();
        }
        finally
        {
            runtime.Stop(); pages.Clear(); runtimeField.SetValue(null, originalRuntime); tabsField.SetValue(null, originalTabs);
            navField.SetValue(null, originalNav); selected.SetValue(null, originalSelected);
        }
    });

    [Fact]
    public Task FrameRoutingPreservesUnavailableFramesAndUsesLoadedPluginCommands() => OnSta(() =>
    {
        var feature = Substitute.For<IAppFeature>(); var package = Package("example");
        package.Manifest.FrameTypes.Add(new() { Type = "ExampleFrame", CreateLabel = "New example", EditLabel = "Edit example" });
        var runtime = new FeatureRuntime(new[] { package }, new Dictionary<string, bool>(), _ => feature, (_, _) => { });
        var runtimeField = Field(typeof(PluginManager), "_runtime"); var originalRuntime = runtimeField.GetValue(null);
        var packagesField = Field(typeof(PluginManager), "_packages"); var originalPackages = packagesField.GetValue(null);
        var frame = JObject.Parse("{\"ItemsType\":\"ExampleFrame\",\"Title\":\"Keep me\"}");
        var parent = new DockPanel(); var menu = new ContextMenu();
        try
        {
            runtimeField.SetValue(null, runtime); packagesField.SetValue(null, new[] { package });
            PluginManager.IsFeatureFrame(frame).ShouldBeTrue(); PluginManager.FrameEditLabel(frame).ShouldBe("Edit example");
            PluginManager.IsFeatureFrame(new JObject { ["ItemsType"] = "Text" }).ShouldBeFalse();
            PluginManager.CreateFrameContent(frame, parent);
            var placeholder = (DockPanel)((ContentControl)parent.Children[0]).Content;
            ((TextBlock)placeholder.Children[1]).Text.ShouldContain("preserved");
            frame["Title"]!.Value<string>().ShouldBe("Keep me");
            PluginManager.AddFrameMenuItems(menu.Items); menu.Items.Count.ShouldBe(0);
            runtime.SetEnabled("example", true);
            feature.CreateFrame("ExampleFrame").Returns(frame);
            PluginManager.AddFrameMenuItems(menu.Items);
            var item = (MenuItem)menu.Items[0]; item.Header.ShouldBe("New example");
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); feature.Received(1).EditFrame(frame);
            PluginManager.EditFrame(frame); feature.Received(2).EditFrame(frame);
            PluginManager.CreateFrameContent(frame, new DockPanel()); feature.Received(1).CreateFrameContent(frame, Arg.Any<DockPanel>());
            feature.When(f => f.CreateFrameContent(frame, Arg.Any<DockPanel>())).Do(_ => throw new InvalidOperationException("private"));
            var failed = new DockPanel(); PluginManager.CreateFrameContent(frame, failed);
            var message = (DockPanel)((ContentControl)failed.Children[0]).Content;
            ((TextBlock)message.Children[1]).Text.ShouldContain("Feature display failed");
            ((TextBlock)message.Children[1]).Text.ShouldNotContain("private");
        }
        finally { runtime.Stop(); runtimeField.SetValue(null, originalRuntime); packagesField.SetValue(null, originalPackages); }
    });

    [Fact]
    public Task LiveFeatureFrameSurvivesUnrelatedActivationAndPendingDisable() => OnSta(() =>
    {
        var feature = Substitute.For<IAppFeature>(); var package = Package("widgets");
        var runtime = new FeatureRuntime(new[] { package, Package("other") }, new Dictionary<string, bool>(), p => p.Manifest.Id == "widgets" ? feature : Substitute.For<IAppFeature>(), (_, _) => { });
        var runtimeField = Field(typeof(PluginManager), "_runtime"); var original = runtimeField.GetValue(null);
        var frame = new JObject { ["FeatureId"] = "widgets" }; var parent = new DockPanel();
        try
        {
            runtimeField.SetValue(null, runtime); PluginManager.CreateFrameContent(frame, parent);
            var host = (ContentControl)parent.Children[0]; object placeholder = host.Content;
            var render = typeof(PluginManager).GetMethod("RenderFrame", BindingFlags.Static | BindingFlags.NonPublic)!;
            runtime.SetEnabled("widgets", true); render.Invoke(null, new object[] { host, frame });
            host.Content.ShouldNotBeSameAs(placeholder); object liveContent = host.Content;
            runtime.SetEnabled("other", true); render.Invoke(null, new object[] { host, frame });
            host.Content.ShouldBeSameAs(liveContent);
            runtime.SetEnabled("widgets", false); render.Invoke(null, new object[] { host, frame });
            host.Content.ShouldBeSameAs(liveContent); feature.Received(1).CreateFrameContent(frame, Arg.Any<DockPanel>());
            host.HorizontalContentAlignment.ShouldBe(HorizontalAlignment.Stretch); host.VerticalContentAlignment.ShouldBe(VerticalAlignment.Stretch);
        }
        finally { runtime.Stop(); runtimeField.SetValue(null, original); }
    });

    [Fact]
    public void FailedRegisteredCommandCannotFallThroughToDesktopStartup()
    {
        var packagesField = Field(typeof(PluginManager), "_packages"); var original = packagesField.GetValue(null);
        var package = Package("absent"); package.Manifest.Commands.Add("--example-helper");
        try
        {
            packagesField.SetValue(null, new[] { package });
            PluginManager.TryRunCommand(new[] { "--example-helper" }, out int code).ShouldBeTrue(); code.ShouldBe(1);
            PluginManager.TryRunCommand(Array.Empty<string>(), out _).ShouldBeFalse();
            PluginManager.TryRunCommand(new[] { "--unregistered" }, out _).ShouldBeFalse();
            PluginManager.TryRunCommand(new[] { "--hardware-sensor-host" }, out code).ShouldBeTrue(); code.ShouldBe(1);
            PluginManager.TryRunCommand(new[] { "--configure-sensor-elevation" }, out code).ShouldBeTrue(); code.ShouldBe(1);
        }
        finally { packagesField.SetValue(null, original); }
    }

    [Fact]
    public Task FeatureCheckboxShowsPendingRestartAndRestoresCheckOnSaveFailure() => OnSta(() =>
    {
        var feature = Substitute.For<IAppFeature>(); bool fail = false;
        var runtime = new FeatureRuntime(new[] { Package("monitoring") }, new Dictionary<string, bool>(), _ => feature,
            (_, _) => { if (fail) throw new System.IO.IOException("sensitive path"); });
        var control = new PluginsSetupControl(runtime.Features, runtime.SetEnabled);
        var panel = (StackPanel)((Border)control.Children[control.Children.Count - 1]).Child;
        var checkbox = (CheckBox)panel.Children[0]; var status = (TextBlock)panel.Children[2];
        checkbox.IsChecked = true; checkbox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        status.Text.ShouldBe("Loaded"); feature.Received(1).Start();
        checkbox.IsChecked = false; checkbox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        status.Text.ShouldContain("until restart"); feature.DidNotReceive().Stop();
        fail = true; checkbox.IsChecked = true; checkbox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        checkbox.IsChecked.ShouldBe(false); status.Text.ShouldContain("Unable to save"); status.Text.ShouldNotContain("sensitive path");
        runtime.Stop();
    });

    private static Task OnSta(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { action(); completion.SetResult(); } catch (Exception ex) { completion.SetException(ex); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
    }
}
