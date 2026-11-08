using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using static Desktop_Frames.HardwareMonitoringFormManager;

namespace Desktop_Frames;

internal sealed class SensorAccessControl : StackPanel
{
    private readonly Func<bool> _administrator;
    private readonly Func<bool> _elevated;
    private readonly Func<Version?> _driver;
    private readonly TextBlock _access = Help("");
    private readonly TextBlock _driverStatus = Help("");
    private readonly TextBlock _operation = Help("");
    private readonly Button _install;
    private readonly Button _enable;
    private readonly Button _normal;
    private readonly CheckBox _always;
    private readonly Button _update;
    private readonly Func<SensorElevationState> _saved;
    private bool _busy;

    public SensorAccessControl() : this(() => HardwareMonitoringManager.DesktopIsElevated,
        () => HardwareMonitoringManager.HelperIsElevated, PawnIoInstaller.InstalledVersion,
        HardwareMonitoringManager.EnableElevatedHelperAsync, PawnIoInstaller.InstallAsync,
        () => HardwareMonitoringManager.SavedElevation, HardwareMonitoringManager.SaveElevationAsync) { }

    public SensorAccessControl(Func<bool> administrator, Func<bool> elevated, Func<Version?> driver,
        Func<bool, CancellationToken, Task> changeAccess, Func<IProgress<string>, CancellationToken, Task> install)
        : this(administrator, elevated, driver, changeAccess, install, () => new(false), (_, _) => Task.CompletedTask) { }

    public SensorAccessControl(Func<bool> administrator, Func<bool> elevated, Func<Version?> driver,
        Func<bool, CancellationToken, Task> changeAccess, Func<IProgress<string>, CancellationToken, Task> install,
        Func<SensorElevationState> saved, Func<bool, CancellationToken, Task> saveElevation)
    {
        _administrator = administrator; _elevated = elevated; _driver = driver;
        _saved = saved;
        Children.Add(_access); Children.Add(_driverStatus); Children.Add(_operation);
        Children.Add(Help("CPU temperatures may need both PawnIO and the elevated sensor helper. Installing PawnIO changes a system driver and may request Windows permission. It is never installed automatically."));
        _install = MakeButton("Install PawnIO…", () => RunAsync("Preparing PawnIO installation…", async token =>
        {
            await install(new Progress<string>(message => _operation.Text = message), token);
            // LHM caches driver detection in the helper. Restart it after installation.
            await changeAccess(_elevated(), token);
        }, "PawnIO installed. Sensor access refreshed; enable the elevated helper if CPU readings remain unavailable."));
        _enable = MakeButton("Enable elevated helper for this run…", () => RunAsync(
            "Requesting elevated sensor access. Check for a Windows permission prompt; sensor discovery may take up to 20 seconds…",
            token => changeAccess(true, token), "Elevated sensor helper enabled for this run."));
        _normal = MakeButton("Use normal permissions", () => RunAsync("Switching to normal sensor permissions…",
            token => changeAccess(false, token), "Normal sensor permissions restored."));
        _always = new CheckBox { Content = "Always start elevated (sensor helper only)", Margin = new Thickness(0, 12, 0, 5) };
        _always.Click += async (_, _) =>
        {
            bool enable = _always.IsChecked == true;
            await RunAsync(enable ? "Setting up saved sensor elevation. Approve the Windows permission prompt…" : "Removing saved sensor elevation. Approve the Windows permission prompt…",
                token => saveElevation(enable, token), enable ? "Saved sensor elevation enabled. Monitors refreshed." : "Saved sensor elevation removed. Monitors refreshed.");
        };
        Children.Add(_always);
        Children.Add(Help("One-time Windows approval creates a sensor-only scheduled task for this administrator account. Later launches, including Start with Windows, need no new UAC prompt. The desktop app and alert actions keep normal permissions. Uncheck to remove the task (Windows approval required)."));
        _update = MakeButton("Update saved sensor helper…", () => RunAsync("Updating the saved sensor helper. Approve the Windows permission prompt…",
            token => saveElevation(true, token), "Saved sensor helper updated. Monitors refreshed."));
        MakeButton("Check again", () => { Refresh(); return Task.CompletedTask; });
        Refresh();
    }

    private Button MakeButton(string text, Func<Task> action)
    {
        var button = new Button { Content = text, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 5, 7, 5), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += async (_, _) => await action(); Children.Add(button); return button;
    }

    private async Task RunAsync(string pending, Func<CancellationToken, Task> action, string success)
    {
        if (_busy) return;
        _busy = true; _operation.Text = pending; Refresh();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try { await action(timeout.Token); _operation.Text = success; }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { _operation.Text = "Windows permission was canceled. You can try again."; }
        catch (OperationCanceledException) { _operation.Text = "Sensor access timed out or was canceled. Check Windows permission prompts and try again."; }
        catch (Exception ex) { _operation.Text = ex is ArgumentException or InvalidOperationException or System.IO.InvalidDataException ? ex.Message : "Sensor access failed: " + ex.GetType().Name + ". You can try again."; }
        finally { _busy = false; Refresh(); }
    }

    public void Refresh()
    {
        bool administrator = _administrator(), elevated = _elevated();
        var saved = _saved();
        var driver = _driver();
        _access.Text = administrator
            ? "DesktopPossible is already running as administrator, so Windows will not show another UAC prompt. Restart the app normally to use elevation only for the sensor helper."
            : elevated ? "Sensor permissions: elevated helper enabled for this run. DesktopPossible uses normal permissions."
            : "Sensor permissions: normal. Enabling the helper requests UAC unless your Windows policy suppresses the prompt.";
        _driverStatus.Text = driver == null ? "PawnIO driver: not installed. Install it below to enable CPU thermal access." : "PawnIO driver: installed (" + driver + ").";
        _install.Visibility = driver == null ? Visibility.Visible : Visibility.Collapsed;
        _install.IsEnabled = !_busy;
        _enable.IsEnabled = !_busy && !administrator && !elevated;
        _normal.IsEnabled = !_busy && !administrator && elevated;
        _always.IsChecked = saved.Enabled;
        _always.IsEnabled = !_busy;
        _update.Visibility = saved.UpdateAvailable ? Visibility.Visible : Visibility.Collapsed;
        _update.IsEnabled = !_busy;
        if (saved.Enabled && !administrator)
            _access.Text = elevated ? "Sensor permissions: elevated helper. Always start elevated is enabled; DesktopPossible uses normal permissions."
                : "Sensor permissions: normal for this run. Always start elevated remains enabled for the next launch.";
        if (saved.Error != null) _access.Text += " " + saved.Error;
    }
}
