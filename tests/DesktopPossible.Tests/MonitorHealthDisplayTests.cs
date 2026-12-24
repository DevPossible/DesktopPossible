using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Desktop_Frames;
using LiveChartsCore.SkiaSharpView.WPF;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class MonitorHealthDisplayTests
{
    private static HardwareMonitorDefinition Monitor() => new()
    {
        Id = "cpu", Name = "CPU", Sensor = new("cpu", "CPU", "°C", "Hardware"),
        Health = new() { Mode = MonitorHealthMode.Custom }
    };
    private static HardwareMonitorSnapshot Snapshot(double? value = 96, bool alarm = false)
    {
        var monitor = Monitor(); var reading = new MonitorReading(value, value == null ? "Reading overdue" : "");
        return new(monitor, reading, DateTimeOffset.UnixEpoch, alarm, Array.Empty<MonitorSample>(), Array.Empty<MonitorHour>())
        { Health = new MonitorHealthEvaluator().Evaluate(monitor, reading) };
    }
    private static Border Display(MonitorPlacement placement) => (Border)Activator.CreateInstance(
        typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.MonitorDisplayControl")!, placement)!;
    private static void Render(Border display, HardwareMonitorSnapshot? snapshot) => display.GetType().GetMethod("RenderSnapshot")!.Invoke(display, new object?[] { snapshot, null });
    private static T Field<T>(object control, string name) => (T)control.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(control)!;

    [Theory]
    [InlineData(MonitorVisualization.Number)] [InlineData(MonitorVisualization.Bar)]
    [InlineData(MonitorVisualization.Gauge)] [InlineData(MonitorVisualization.History)]
    public Task EachVisualizationKeepsLegacyAppearanceUntilThatDisplayOptsIn(MonitorVisualization visualization) => OnSta(() =>
    {
        var plain = Display(new() { MonitorId = "cpu", Visualization = visualization });
        var guided = Display(new() { MonitorId = "cpu", Visualization = visualization, ShowHealth = true });
        var snapshot = Snapshot();
        Render(plain, snapshot); Render(guided, snapshot);
        plain.BorderBrush.ShouldBeSameAs(Brushes.Transparent);
        Field<TextBlock>(plain, "_value").Foreground.ShouldBeSameAs(Brushes.Black);
        Field<StackPanel>(plain, "_healthPanel").Visibility.ShouldBe(Visibility.Collapsed);
        Field<StackPanel>(guided, "_healthPanel").Visibility.ShouldBe(Visibility.Visible);
        Field<TextBlock>(guided, "_healthLabel").Text.ShouldContain("Critical");
        Field<TextBlock>(guided, "_rangeCaption").Text.ShouldContain("Custom ranges");
        ((SolidColorBrush)guided.BorderBrush).Color.ShouldBe(MonitorHealthPresentation.Color(MonitorHealthLevel.Critical));
        if (visualization == MonitorVisualization.Bar) Field<ContentControl>(plain, "_visual").Content.ShouldBeOfType<ProgressBar>();
        if (visualization == MonitorVisualization.Gauge) Field<ContentControl>(plain, "_visual").Content.ShouldBeOfType<PieChart>();
        if (visualization == MonitorVisualization.History)
        {
            ((CartesianChart)Field<ContentControl>(plain, "_visual").Content).Sections.ShouldBeEmpty();
            ((CartesianChart)Field<ContentControl>(guided, "_visual").Content).Sections.Count().ShouldBe(4);
        }
        Render(plain, Snapshot(alarm: true));
        plain.BorderBrush.ShouldBeSameAs(Brushes.OrangeRed); // existing visual alerts still work while guidance is off
        Render(guided, Snapshot(null));
        Field<TextBlock>(guided, "_healthLabel").Text.ShouldContain("Unavailable");
        ((SolidColorBrush)guided.BorderBrush).Color.ShouldBe(MonitorHealthPresentation.Color(MonitorHealthLevel.Unknown));
        Render(guided, null);
        guided.BorderBrush.ShouldBeSameAs(Brushes.Transparent);
        Field<StackPanel>(guided, "_healthPanel").Visibility.ShouldBe(Visibility.Collapsed);
    });

    [Fact]
    public Task RangeChangesRedrawEvenWithoutAnotherSampleAndDisablingRestoresPlainDisplay() => OnSta(() =>
    {
        var placement = new MonitorPlacement { ShowHealth = true, Visualization = MonitorVisualization.Bar };
        var display = Display(placement); var snapshot = Snapshot();
        Render(display, snapshot);
        snapshot.Definition.Health.Warning = 100; snapshot.Definition.Health.Critical = 110;
        snapshot = snapshot with { Health = new MonitorHealthEvaluator().Evaluate(snapshot.Definition, snapshot.Reading) };
        Render(display, snapshot);
        Field<TextBlock>(display, "_healthLabel").Text.ShouldBe("✓ Normal");
        Field<TextBlock>(display, "_rangeCaption").Text.ShouldContain("100");
        placement.ShowHealth = false; Render(display, snapshot);
        Field<ContentControl>(display, "_visual").Content.ShouldBeOfType<ProgressBar>();
        Field<StackPanel>(display, "_healthPanel").Visibility.ShouldBe(Visibility.Collapsed);
    });

    [Fact]
    public Task CheckboxIsPerRowAndSavedOnlyWithTheFrame() => OnSta(() =>
    {
        var target = new JObject { ["Id"] = "frame", ["ItemsType"] = "Monitoring", ["Title"] = "CPU", ["MonitorPlacements"] = JArray.FromObject(new[]
        { new MonitorPlacement { MonitorId = "cpu" }, new MonitorPlacement { MonitorId = "cpu" } }) };
        var draft = new MonitoringFrameDraft(target);
        var editor = (FrameworkElement)Activator.CreateInstance(typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.MonitoringFrameEditor")!,
            draft, new[] { Monitor() }, (Action<MonitoringFrameDraft>)(edited => edited.ApplyTo(target)))!;
        var grid = Find<DataGrid>(editor).Single();
        var checkbox = grid.Columns.OfType<DataGridCheckBoxColumn>().Single();
        ((System.Windows.Data.Binding)checkbox.Binding).Path.Path.ShouldBe(nameof(MonitorPlacement.ShowHealth));
        ((MonitorPlacement)grid.Items[0]).ShowHealth = true;
        target["MonitorPlacements"]![0]!["ShowHealth"]!.Value<bool>().ShouldBeFalse();
        Find<Button>(editor).Single(b => b.Content as string == "Save frame").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        new MonitoringFrameDraft(target).Placements.Select(p => p.ShowHealth).ShouldBe(new[] { true, false });
    });

    [Fact]
    public Task AutomaticRangeEditorShowsSuggestedValuesAndSeedsAnEditableOverride() => OnSta(() =>
    {
        var monitor = Monitor(); monitor.Health.Mode = MonitorHealthMode.Automatic;
        monitor.Sensor = monitor.Sensor with { DeviceKind = "GpuNvidia", ReadingName = "GPU Core" };
        var editor = (FrameworkElement)Activator.CreateInstance(typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.MonitorHealthEditor")!, monitor)!;
        var inputs = Find<TextBox>(editor).ToArray();
        inputs[0].Text.ShouldBe("80"); inputs[1].Text.ShouldBe("90"); inputs[0].IsEnabled.ShouldBeFalse();
        Find<TextBlock>(editor).Any(t => t.Text.Contains("Suggested fallback")).ShouldBeTrue();
        Find<ComboBox>(editor).First().SelectedItem = MonitorHealthMode.Custom;
        inputs[0].IsEnabled.ShouldBeTrue(); inputs[0].Text = "82";
        var saved = (MonitorHealthSettings)editor.GetType().GetMethod("Read")!.Invoke(editor, null)!;
        saved.Warning.ShouldBe(82); saved.Critical.ShouldBe(90); monitor.Health.Mode.ShouldBe(MonitorHealthMode.Automatic);
        Find<ComboBox>(editor).First().SelectedItem = MonitorHealthMode.Automatic;
        Find<ComboBox>(editor).First().SelectedItem = MonitorHealthMode.Custom;
        inputs[0].Text.ShouldBe("82");
    });

    [Fact]
    public Task EditorSeedsActualProviderRangeWithoutReplacingExistingCustomValues() => OnSta(() =>
    {
        var monitor = Monitor(); monitor.Health.Mode = MonitorHealthMode.Automatic;
        var type = typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.MonitorHealthEditor")!;
        var reading = new MonitorReading(80) { ProviderTemperatureLimit = 110 };
        var editor = (FrameworkElement)Activator.CreateInstance(type, monitor, reading)!;
        Find<TextBox>(editor).First().Text.ShouldBe("95");
        Find<TextBlock>(editor).Any(t => t.Text.Contains("Suggested from provider")).ShouldBeTrue();
        monitor.Health = new() { Mode = MonitorHealthMode.Custom, Warning = 81, Critical = 91 };
        var custom = (FrameworkElement)Activator.CreateInstance(type, monitor, reading)!;
        Find<TextBox>(custom).First().Text.ShouldBe("81");
    });

    [Theory]
    [InlineData(MonitorVisualization.Number)] [InlineData(MonitorVisualization.Bar)]
    [InlineData(MonitorVisualization.Gauge)] [InlineData(MonitorVisualization.History)]
    public Task FallbackProvenanceIsVisibleInEveryOptedInDisplay(MonitorVisualization visualization) => OnSta(() =>
    {
        var monitor = Monitor(); monitor.Health.Mode = MonitorHealthMode.Automatic;
        monitor.Sensor = monitor.Sensor with { DeviceKind = "GpuNvidia" };
        var reading = new MonitorReading(81);
        var snapshot = new HardwareMonitorSnapshot(monitor, reading, DateTimeOffset.UnixEpoch, false, Array.Empty<MonitorSample>(), Array.Empty<MonitorHour>())
            { Health = new MonitorHealthEvaluator().Evaluate(monitor, reading) };
        var display = Display(new() { Visualization = visualization, ShowHealth = true });
        Render(display, snapshot);
        Field<TextBlock>(display, "_healthLabel").Text.ShouldContain("Warning");
        Field<TextBlock>(display, "_rangeCaption").Text.ShouldContain("Suggested fallback");
        Field<TextBlock>(display, "_rangeCaption").Text.ShouldContain("80");
        ((string)display.ToolTip).ShouldContain("Custom");
    });

    [Fact]
    public Task SharedRangeEditorValidatesCustomInputAndDoesNotMutateUntilSaved() => OnSta(() =>
    {
        var monitor = Monitor();
        var editor = (FrameworkElement)Activator.CreateInstance(typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.MonitorHealthEditor")!, monitor)!;
        var read = editor.GetType().GetMethod("Read")!;
        var inputs = Find<TextBox>(editor).ToArray();
        inputs[0].Text = "80"; inputs[1].Text = "90";
        monitor.Health.Warning.ShouldBe(85);
        var saved = (MonitorHealthSettings)read.Invoke(editor, null)!;
        saved.Warning.ShouldBe(80); saved.Critical.ShouldBe(90);
        inputs[1].Text = "70";
        Should.Throw<TargetInvocationException>(() => read.Invoke(editor, null)).InnerException.ShouldBeOfType<ArgumentException>();
        Find<ComboBox>(editor).First().SelectedItem = MonitorHealthMode.Automatic;
        ((MonitorHealthSettings)read.Invoke(editor, null)!).Mode.ShouldBe(MonitorHealthMode.Automatic);
        inputs[0].IsEnabled.ShouldBeFalse();
    });

    [Theory]
    [InlineData(MonitorVisualization.Bar, false)] [InlineData(MonitorVisualization.Gauge, false)]
    [InlineData(MonitorVisualization.Bar, true)] [InlineData(MonitorVisualization.Gauge, true)]
    public Task RangeScaleDrawsBandsAndUsesNeutralColorWhenUnavailable(MonitorVisualization visualization, bool unavailable) => OnSta(() =>
    {
        var type = typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.MonitorHealthScale")!;
        var scale = (FrameworkElement)Activator.CreateInstance(type)!;
        var snapshot = Snapshot(unavailable ? null : 88);
        type.GetMethod("Set")!.Invoke(scale, new object?[] { new MonitorPlacement { Visualization = visualization }, snapshot.Health, snapshot.Reading.Value });
        scale.Measure(new Size(240, 130)); scale.Arrange(new Rect(0, 0, 240, 130)); scale.UpdateLayout();
        var bitmap = new RenderTargetBitmap(240, 130, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(scale);
        byte[] pixels = new byte[240 * 130 * 4]; bitmap.CopyPixels(pixels, 240 * 4, 0);
        bool Contains(Color color) => Enumerable.Range(0, 240 * 130).Any(i =>
            pixels[i * 4] == color.B && pixels[i * 4 + 1] == color.G && pixels[i * 4 + 2] == color.R && pixels[i * 4 + 3] == 255);
        if (unavailable)
        {
            Contains(MonitorHealthPresentation.Color(MonitorHealthLevel.Unknown)).ShouldBeTrue();
            Contains(MonitorHealthPresentation.Color(MonitorHealthLevel.Normal)).ShouldBeFalse();
        }
        else
            foreach (var level in new[] { MonitorHealthLevel.Normal, MonitorHealthLevel.Warning, MonitorHealthLevel.Critical })
                Contains(MonitorHealthPresentation.Color(level)).ShouldBeTrue();
        MonitorHealthPresentation.Color(MonitorHealthLevel.Busy).ShouldNotBe(MonitorHealthPresentation.Color(MonitorHealthLevel.Critical));
    });

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T item) yield return item;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var match in Find<T>(child)) yield return match;
    }
    private static async Task OnSta(Action test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { test(); completion.SetResult(); } catch (Exception ex) { completion.SetException(ex); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
