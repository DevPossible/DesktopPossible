using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Desktop_Frames;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class MonitoringConfigurationTests
{
    private static JObject Frame() => new()
    {
        ["Id"] = "frame", ["ItemsType"] = "Monitoring", ["Title"] = "Original", ["Width"] = 520,
        ["MonitoringLayout"] = "Cards", ["MonitorPlacements"] = JArray.FromObject(new[]
        {
            new MonitorPlacement { Id = "first", MonitorId = "cpu" },
            new MonitorPlacement { Id = "second", MonitorId = "cpu", Visualization = MonitorVisualization.History }
        })
    };

    [Fact]
    public void DraftIsIsolatedAndApplyPreservesUnrelatedAndConcurrentFrameSettings()
    {
        var frame = Frame(); var draft = new MonitoringFrameDraft(frame);
        draft.Title = " CPU health "; draft.Layout = MonitoringLayout.Grid;
        draft.Placements[0].Maximum = 110;
        frame["Title"]!.Value<string>().ShouldBe("Original");
        frame["MonitorPlacements"]![0]!["Maximum"]!.Value<double>().ShouldBe(100);
        frame["Width"] = 800;
        draft.ApplyTo(frame);
        frame["Title"]!.Value<string>().ShouldBe("CPU health");
        frame["Width"]!.Value<int>().ShouldBe(800);
        frame["MonitoringLayout"]!.Value<string>().ShouldBe("Grid");
        draft.Placements[0].Maximum = 120;
        frame["MonitorPlacements"]![0]!["Maximum"]!.Value<double>().ShouldBe(110);
    }

    [Theory]
    [InlineData(-1, 1, false)] [InlineData(2, -1, false)]
    [InlineData(0, -1, false)] [InlineData(1, 1, false)]
    [InlineData(0, 1, true)] [InlineData(1, -1, true)]
    public void ReorderHandlesBoundariesAndPreservesDisplayIdentity(int index, int offset, bool moved)
    {
        var draft = new MonitoringFrameDraft(Frame());
        draft.Move(index, offset).ShouldBe(moved);
        draft.Placements.Select(p => p.Id).ShouldBe(moved ? new[] { "second", "first" } : new[] { "first", "second" });
    }

    [Theory]
    [InlineData("name")] [InlineData("layout")] [InlineData("monitor")]
    [InlineData("visualization")] [InlineData("nan")] [InlineData("infinity")]
    [InlineData("equal")] [InlineData("reversed")] [InlineData("overflow")]
    [InlineData("duplicate")] [InlineData("id")] [InlineData("null")]
    public void InvalidDraftCannotPartiallyMutateFrame(string failure)
    {
        var frame = Frame(); var original = frame.DeepClone(); var draft = new MonitoringFrameDraft(frame);
        draft.Title = "Changed";
        switch (failure)
        {
            case "name": draft.Title = " "; break;
            case "layout": draft.Layout = (MonitoringLayout)99; break;
            case "monitor": draft.Placements[0].MonitorId = ""; break;
            case "visualization": draft.Placements[0].Visualization = (MonitorVisualization)99; break;
            case "nan": draft.Placements[0].Minimum = double.NaN; break;
            case "infinity": draft.Placements[0].Maximum = double.PositiveInfinity; break;
            case "equal": draft.Placements[0].Maximum = 0; break;
            case "reversed": draft.Placements[0].Maximum = -1; break;
            case "overflow": draft.Placements[0].Minimum = -double.MaxValue; draft.Placements[0].Maximum = double.MaxValue; break;
            case "duplicate": draft.Placements[0].Id = "second"; break;
            case "id": draft.Placements[0].Id = " "; break;
            case "null": draft.Placements.Add(null!); break;
        }
        Should.Throw<ArgumentException>(() => draft.ApplyTo(frame));
        JToken.DeepEquals(frame, original).ShouldBeTrue();
    }

    [Theory]
    [InlineData("different", "Monitoring")] [InlineData("frame", "Text")] [InlineData("", "Monitoring")]
    public void StaleOrWrongFrameIsRejected(string id, string type)
    {
        var draft = new MonitoringFrameDraft(Frame());
        var target = new JObject { ["Id"] = id, ["ItemsType"] = type };
        var original = target.DeepClone();
        Should.Throw<InvalidOperationException>(() => draft.ApplyTo(target));
        JToken.DeepEquals(original, target).ShouldBeTrue();
    }

    [Fact]
    public void EmptyFrameAndMissingMonitorReferencesRemainEditable()
    {
        var frame = Frame(); var draft = new MonitoringFrameDraft(frame);
        draft.Placements[0].MonitorId = "deleted-monitor";
        draft.ApplyTo(frame);
        frame["MonitorPlacements"]![0]!["MonitorId"]!.Value<string>().ShouldBe("deleted-monitor");
        draft.Placements.Clear(); draft.ApplyTo(frame);
        ((JArray)frame["MonitorPlacements"]!).Count.ShouldBe(0);
        var empty = new MonitoringFrameDraft(new JObject { ["Id"] = "empty" });
        empty.Layout.ShouldBe(MonitoringLayout.Cards); empty.Placements.ShouldBeEmpty();
    }

    [Fact]
    public Task SetupHasFourTabsWithCorrectResponsibilities() => OnSta(() =>
    {
        var setup = HardwareMonitoringFormManager.CreateSetupContent();
        var tabs = Find<TabControl>(setup).Single().Items.Cast<TabItem>().ToArray();
        tabs.Select(t => t.Header as string).ShouldBe(new[] { "Monitors", "Frames", "Alerts", "Advanced" });
        Find<Button>(tabs[0]).Select(b => b.Content).ShouldContain("Add monitor…");
        Find<Button>(tabs[1]).Select(b => b.Content).ShouldContain("Edit frame…");
        Find<Expander>(tabs[2]).Single().Header.ShouldBe("Pushbullet account");
        Find<Button>(tabs[3]).Select(b => b.Content).ShouldContain("Enable elevated helper for this run…");
        Find<PasswordBox>(tabs[3]).ShouldBeEmpty();
    });

    [Fact]
    public Task UnavailableReadingHelpOpensAdvancedSettings() => OnSta(() =>
    {
        var setup = HardwareMonitoringFormManager.CreateSetupContent();
        Click(setup, "Open Advanced…");
        Find<TabControl>(setup).Single().SelectedIndex.ShouldBe(3);
    });

    [Fact]
    public Task FrameEditorSupportsNameLayoutOrderingRemovalAndExplicitSave() => OnSta(() =>
    {
        var target = Frame(); int saves = 0;
        var editor = Editor(new MonitoringFrameDraft(target), edited => { edited.ApplyTo(target); saves++; });
        Find<TextBox>(editor).Single().Text = "My CPU";
        Find<ComboBox>(editor).Single().SelectedItem = MonitoringLayout.Horizontal;
        var grid = Find<DataGrid>(editor).Single();
        Click(editor, "Add display"); grid.Items.Count.ShouldBe(3);
        Click(editor, "Move up"); Click(editor, "Move up");
        var added = (MonitorPlacement)grid.Items[0]; added.Id.ShouldNotBe("first");
        Click(editor, "Move down"); ((MonitorPlacement)grid.Items[1]).ShouldBeSameAs(added);
        grid.SelectedItem = grid.Items[2]; Click(editor, "Remove display"); grid.Items.Count.ShouldBe(2);
        target["Title"]!.Value<string>().ShouldBe("Original"); saves.ShouldBe(0);
        Click(editor, "Save frame"); saves.ShouldBe(1);
        target["Title"]!.Value<string>().ShouldBe("My CPU");
        target["MonitoringLayout"]!.Value<string>().ShouldBe("Horizontal");
        ((JArray)target["MonitorPlacements"]!).Count.ShouldBe(2);
    });

    [Fact]
    public Task FrameEditorShowsValidationAndRetainsDraftUntilCorrected() => OnSta(() =>
    {
        int saves = 0; var editor = Editor(new MonitoringFrameDraft(Frame()), _ => saves++);
        var name = Find<TextBox>(editor).Single(); name.Text = " ";
        Click(editor, "Save frame"); saves.ShouldBe(0);
        Find<TextBlock>(editor).Any(t => t.Text.Contains("Enter a frame name")).ShouldBeTrue();
        name.Text = "Fixed"; Click(editor, "Save frame"); saves.ShouldBe(1);
    });

    private static FrameworkElement Editor(MonitoringFrameDraft draft, Action<MonitoringFrameDraft> save) =>
        (FrameworkElement)Activator.CreateInstance(typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.MonitoringFrameEditor")!, draft,
            new List<HardwareMonitorDefinition> { new() { Id = "cpu", Name = "CPU", Sensor = new("cpu", "CPU", "%", "fake") } }, save)!;

    [Fact]
    public Task TextFrameCustomizeExposesNameWithoutChangingRecordUntilSaved() => OnSta(() =>
    {
        var frame = new JObject { ["Id"] = "rename-ui-test", ["ItemsType"] = "Text", ["Title"] = "System details" };
        var dialog = new CustomizeFrameFormManager(frame);
        try
        {
            var field = Find<TextBox>(dialog).Single(t => t.Name == "TextFrameName");
            field.Text.ShouldBe("System details"); field.Text = "Renamed details";
            frame["Title"]!.Value<string>().ShouldBe("System details");
            field.Text = " ";
            var method = typeof(CustomizeFrameFormManager).GetMethod("SaveTextFramePropertiesToJson", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var error = Should.Throw<System.Reflection.TargetInvocationException>(() => method.Invoke(dialog, null));
            error.InnerException.ShouldBeOfType<ArgumentException>();
            frame["Title"]!.Value<string>().ShouldBe("System details");
        }
        finally { dialog.Close(); }
    });

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T item) yield return item;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var match in Find<T>(child)) yield return match;
    }
    private static void Click(DependencyObject root, string text) => Find<Button>(root).Single(b => b.Content as string == text)
        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task OnSta(Action test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { test(); completion.SetResult(); } catch (Exception ex) { completion.SetException(ex); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
