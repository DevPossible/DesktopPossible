using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Desktop_Frames;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class SensorAccessTests
{
    [Theory]
    [InlineData(false, false, true)] [InlineData(false, true, false)] [InlineData(true, false, false)]
    public Task PermissionStateExplainsUacAndOnlyOffersApplicableActions(bool admin, bool elevated, bool canEnable) => OnSta(() =>
    {
        var control = Create(() => admin, () => elevated, () => null);
        Button(control, "Enable elevated helper for this run…").IsEnabled.ShouldBe(canEnable);
        Button(control, "Use normal permissions").IsEnabled.ShouldBe(!admin && elevated);
        Button(control, "Install PawnIO…").Visibility.ShouldBe(Visibility.Visible);
        Text(control).ShouldContain(admin ? "already running as administrator" : elevated ? "elevated helper enabled" : "requests UAC");
        Text(control).ShouldContain("PawnIO driver: not installed");
    });

    [Fact]
    public Task InstallationIsExplicitAndRefreshesDriverDetectionAndHelper() => OnSta(() =>
    {
        Version? version = null; int installs = 0, resets = 0;
        var control = Create(() => false, () => false, () => version,
            (_, _) => { resets++; return Task.CompletedTask; },
            (_, _) => { installs++; version = new Version(2, 2); return Task.CompletedTask; });
        installs.ShouldBe(0);
        Click(control, "Install PawnIO…");
        installs.ShouldBe(1); resets.ShouldBe(1);
        Button(control, "Install PawnIO…").Visibility.ShouldBe(Visibility.Collapsed);
        Text(control).ShouldContain("installed (2.2)");
    });

    [Fact]
    public Task PendingElevationShowsProgressAndReenablesControlsAfterCompletion() => OnSta(() =>
    {
        bool elevated = false;
        var pending = new TaskCompletionSource();
        var control = Create(() => false, () => elevated, () => new Version(2, 2), (_, _) => pending.Task);
        Click(control, "Enable elevated helper for this run…");
        Button(control, "Enable elevated helper for this run…").IsEnabled.ShouldBeFalse();
        Button(control, "Use normal permissions").IsEnabled.ShouldBeFalse();
        Text(control).ShouldContain("Check for a Windows permission prompt");
        elevated = true; pending.SetResult(); Drain();
        Text(control).ShouldContain("Elevated sensor helper enabled for this run.");
        Button(control, "Use normal permissions").IsEnabled.ShouldBeTrue();
    });

    [Theory]
    [InlineData("uac", "Windows permission was canceled")]
    [InlineData("timeout", "timed out or was canceled")]
    [InlineData("io", "Sensor access failed: IOException")]
    [InlineData("validation", "Install unavailable")]
    public Task ErrorsAreVisibleAndDoNotLeaveButtonStuck(string error, string message) => OnSta(() =>
    {
        Exception exception = error switch
        {
            "uac" => new Win32Exception(1223), "timeout" => new OperationCanceledException(),
            "io" => new IOException("sensitive details"), _ => new InvalidOperationException("Install unavailable")
        };
        var control = Create(() => false, () => false, () => null, (_, _) => Task.FromException(exception));
        Click(control, "Enable elevated helper for this run…");
        Text(control).ShouldContain(message); Text(control).ShouldNotContain("sensitive details");
        Button(control, "Enable elevated helper for this run…").IsEnabled.ShouldBeTrue();
    });

    [Theory]
    [InlineData("size")] [InlineData("hash")] [InlineData("missing-hash")]
    [InlineData("signature")] [InlineData("publisher")] [InlineData("missing-subject")]
    [InlineData("lookalike")]
    public void UntrustedInstallerCannotPassVerification(string failure)
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "test installer bytes");
            var asset = new UpdateChecker.ReleaseAsset("fixture", "https://example.invalid", new FileInfo(path).Length, UpdateInstaller.ComputeSha256(path));
            if (failure == "size") asset = asset with { Size = asset.Size + 1 };
            if (failure == "hash") asset = asset with { Sha256 = "bad" };
            if (failure == "missing-hash") asset = asset with { Sha256 = null };
            string? signer = failure switch { "publisher" => "CN=Other", "missing-subject" => null, "lookalike" => "CN=namazso.eu.attacker", _ => "CN=namazso.eu" };
            Should.Throw<InvalidDataException>(() => PawnIoInstaller.VerifyPackage(path, asset, _ => (failure != "signature", signer)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MatchingInstallerRequiresTrustedPublisherSignature()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "test installer bytes");
            var asset = new UpdateChecker.ReleaseAsset("fixture", "https://example.invalid", new FileInfo(path).Length, UpdateInstaller.ComputeSha256(path));
            bool verified = false;
            PawnIoInstaller.VerifyPackage(path, asset, _ => { verified = true; return (true, "E=admin@namazso.eu, CN=namazso.eu, O=namazso"); });
            verified.ShouldBeTrue();
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public Task SavedElevationIsExplicitAndCheckboxRollsBackWhenUacIsCanceled() => OnSta(() =>
    {
        int saves = 0;
        var control = CreateSaved(() => new(false), (_, _) => { saves++; throw new Win32Exception(1223); });
        var checkbox = Find<CheckBox>(control).Single();
        checkbox.IsChecked.ShouldBe(false); saves.ShouldBe(0);
        checkbox.IsChecked = true;
        checkbox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        checkbox.IsChecked.ShouldBe(false); checkbox.IsEnabled.ShouldBeTrue(); saves.ShouldBe(1);
        Text(control).ShouldContain("Windows permission was canceled");
        Text(control).ShouldContain("Start with Windows");
    });

    [Fact]
    public Task SavedElevationCanBeEnabledUpdatedAndRemovedWithoutTogglingDuringRefresh() => OnSta(() =>
    {
        var saved = new SensorElevationState(false);
        int saves = 0;
        var control = CreateSaved(() => saved, (enable, _) => { saves++; saved = new(enable); return Task.CompletedTask; });
        var checkbox = Find<CheckBox>(control).Single();
        checkbox.IsChecked = true;
        checkbox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        saved.Enabled.ShouldBeTrue(); checkbox.IsChecked.ShouldBe(true); saves.ShouldBe(1);
        Text(control).ShouldContain("Monitors refreshed");
        saved = new(true, true);
        Click(control, "Check again"); saves.ShouldBe(1);
        Button(control, "Update saved sensor helper…").Visibility.ShouldBe(Visibility.Visible);
        Click(control, "Update saved sensor helper…"); saves.ShouldBe(2);
        Button(control, "Update saved sensor helper…").Visibility.ShouldBe(Visibility.Collapsed);
        checkbox.IsChecked = false;
        checkbox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        saved.Enabled.ShouldBeFalse(); saves.ShouldBe(3);
    });

    [Fact]
    public Task SavedSetupDisablesControlsUntilCompletionAndShowsBrokenTaskStatus() => OnSta(() =>
    {
        var pending = new TaskCompletionSource();
        var saved = new SensorElevationState(false, false, "Task Scheduler unavailable");
        var control = CreateSaved(() => saved, (_, _) => pending.Task);
        Text(control).ShouldContain("Task Scheduler unavailable");
        var checkbox = Find<CheckBox>(control).Single();
        checkbox.IsChecked = true;
        checkbox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        checkbox.IsEnabled.ShouldBeFalse();
        Button(control, "Enable elevated helper for this run…").IsEnabled.ShouldBeFalse();
        saved = new(true); pending.SetResult(); Drain();
        checkbox.IsEnabled.ShouldBeTrue(); checkbox.IsChecked.ShouldBe(true);
        Text(control).ShouldContain("Always start elevated remains enabled");
    });

    private static FrameworkElement CreateSaved(Func<SensorElevationState> saved, Func<bool, CancellationToken, Task> save) =>
        (FrameworkElement)Activator.CreateInstance(typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.SensorAccessControl")!,
            (Func<bool>)(() => false), (Func<bool>)(() => false), (Func<Version?>)(() => new Version(2, 2)),
            (Func<bool, CancellationToken, Task>)((_, _) => Task.CompletedTask),
            (Func<IProgress<string>, CancellationToken, Task>)((_, _) => Task.CompletedTask), saved, save)!;

    private static FrameworkElement Create(Func<bool> admin, Func<bool> elevated, Func<Version?> driver,
        Func<bool, CancellationToken, Task>? access = null, Func<IProgress<string>, CancellationToken, Task>? install = null) =>
        (FrameworkElement)Activator.CreateInstance(typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.SensorAccessControl")!,
            admin, elevated, driver, access ?? ((_, _) => Task.CompletedTask), install ?? ((_, _) => Task.CompletedTask))!;
    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T item) yield return item;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var match in Find<T>(child)) yield return match;
    }
    private static string Text(DependencyObject root) => string.Join("\n", Find<TextBlock>(root).Select(t => t.Text));
    private static Button Button(DependencyObject root, string text) => Find<Button>(root).Single(b => b.Content as string == text);
    private static void Click(DependencyObject root, string text) => Button(root, text).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    private static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    private static async Task OnSta(Action test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try { test(); completion.SetResult(); } catch (Exception ex) { completion.SetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); await completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
