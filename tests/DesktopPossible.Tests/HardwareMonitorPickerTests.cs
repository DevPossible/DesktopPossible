using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Desktop_Frames;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class HardwareMonitorPickerTests
{
    private static HardwareSensor Sensor(string key, string device, string kind, string metric, string reading) =>
        new(key, device + " · " + reading, "°C", "Hardware")
        { DeviceId = device, DeviceName = device, DeviceKind = kind, Metric = metric, ReadingName = reading };

    private static Window Create(IReadOnlyList<HardwareSensor> sensors)
    {
        var type = typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.HardwareMonitorPicker")!;
        var window = (Window)Activator.CreateInstance(type,
            new Func<CancellationToken, Task<IReadOnlyList<HardwareSensor>>>(_ => Task.FromResult(sensors)),
            new Func<HashSet<string>>(() => new() { "windows/cpu/total" }),
            new Action<HardwareSensor, string, int>((_, _, _) => throw new Exception("This interaction test must not save settings")))!;
        // Exercise real controls and event handlers, without displaying a window or touching user settings.
        window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        return window;
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var matchChild in Find<T>(child)) yield return matchChild;
    }

    private static Button Button(Window window, string name) => Find<Button>(window)
        .Single(b => AutomationProperties.GetName(b) == name || b.Content as string == name);
    private static void Click(Window window, string name) => Button(window, name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    private static ListBox Readings(Window window) => Find<ListBox>(window).Single(b => AutomationProperties.GetName(b) == "Available readings");

    private static async Task OnSta(Action test)
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { test(); result.SetResult(); }
            catch (Exception ex) { result.SetException(ex); }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        await result.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public Task ChangingMetricOrDetailFilterClearsSelectionAndDuplicateReadingOffersEdit() => OnSta(() =>
    {
        var sensors = new[]
        {
            Sensor("cpu/package", "Test CPU", "Cpu", "Temperature", "CPU Package"),
            Sensor("cpu/core0", "Test CPU", "Cpu", "Temperature", "P-Core #0"),
            Sensor("cpu/core1", "Test CPU", "Cpu", "Temperature", "E-Core #1"),
            new HardwareSensor("windows/cpu/total", "CPU · Total usage", "%", "Windows")
        };
        var window = Create(sensors);
        try
        {
            Click(window, "Test CPU"); Click(window, "Temperature");
            Readings(window).Items.Count.ShouldBe(1);
            Button(window, "Add monitor").IsEnabled.ShouldBeFalse();
            Readings(window).SelectedIndex = 0;
            Button(window, "Add monitor").IsEnabled.ShouldBeTrue();
            var expand = Find<CheckBox>(window).ShouldHaveSingleItem();
            expand.IsChecked = true;
            Readings(window).Items.Count.ShouldBe(3);
            Readings(window).SelectedItem.ShouldBeNull();
            Button(window, "Add monitor").IsEnabled.ShouldBeFalse();
            Readings(window).SelectedIndex = 1;
            expand.IsChecked = false;
            Readings(window).Items.Count.ShouldBe(1);
            Button(window, "Add monitor").IsEnabled.ShouldBeFalse();
            Click(window, "Back"); Click(window, "Usage");
            Readings(window).SelectedItem.ShouldBeNull();
            Readings(window).SelectedIndex = 0;
            Button(window, "Edit existing monitor").IsEnabled.ShouldBeTrue();
            var name = Find<TextBox>(window).Single(b => AutomationProperties.GetName(b) == "Monitor name");
            ((FrameworkElement)name.Parent).Visibility.ShouldBe(Visibility.Collapsed);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task NetworkSystemInterfacesAreAccessibleOnlyWhenExpanded() => OnSta(() =>
    {
        const string filter = "Wi-Fi-QoS Packet Scheduler-0000";
        var window = Create(new[]
        {
            Sensor("network/wifi", "Wi-Fi", "Network", "Throughput", "Download speed"),
            Sensor("network/filter", filter, "Network", "Throughput", "Download speed")
        });
        try
        {
            Button(window, "Wi-Fi").ShouldNotBeNull();
            Find<Button>(window).Any(b => AutomationProperties.GetName(b) == filter).ShouldBeFalse();
            var expand = Find<CheckBox>(window).ShouldHaveSingleItem();
            expand.IsChecked = true;
            Click(window, filter); Click(window, "Transfer speed");
            Readings(window).Items.Count.ShouldBe(1);
            Click(window, "Back"); Click(window, "Back");
            Find<Button>(window).Any(b => AutomationProperties.GetName(b) == filter).ShouldBeFalse();
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task EmptyDiscoveryShowsGuidanceAndCannotAdd() => OnSta(() =>
    {
        var window = Create(Array.Empty<HardwareSensor>());
        try
        {
            Find<TextBlock>(window).Any(t => t.Text == "No devices found").ShouldBeTrue();
            Button(window, "Add monitor").IsEnabled.ShouldBeFalse();
        }
        finally { window.Close(); }
    });
}
