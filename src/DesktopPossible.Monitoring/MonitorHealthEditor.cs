using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using static Desktop_Frames.HardwareMonitoringFormManager;

namespace Desktop_Frames;

internal sealed class MonitorHealthEditor : StackPanel
{
    private readonly ComboBox _mode;
    private readonly ComboBox _direction;
    private readonly TextBox _warning;
    private readonly TextBox _critical;
    private readonly TextBox _margin;

    public MonitorHealthEditor(HardwareMonitorDefinition monitor) : this(monitor, new MonitorReading(null)) { }

    public MonitorHealthEditor(HardwareMonitorDefinition monitor, MonitorReading reading)
    {
        Children.Add(Help("Shared range guidance is independent of alerts. Each frame display opts in with Show health status and ranges; it is off by default."));
        _mode = Choice(this, "Range mode", Enum.GetValues<MonitorHealthMode>(), monitor.Health.Mode);
        Children.Add(Help("Automatic prefers provider TjMax and otherwise uses suggested temperature defaults for the device type. Fallbacks are labeled on the frame. Choose Custom to override them. Distance-to-TjMax uses headroom ranges; CPU usage uses activity labels. Other units need custom ranges."));
        var automatic = MonitorHealthEvaluator.Resolve(new HardwareMonitorDefinition { Sensor = monitor.Sensor }, reading);
        var preview = Help("Automatic: " + automatic.Caption(monitor.Sensor.Unit)); Children.Add(preview);
        var initial = monitor.Health.Mode == MonitorHealthMode.Automatic && automatic.HasBands
            ? new MonitorHealthSettings { Direction = automatic.Direction, Warning = automatic.Warning!.Value, Critical = automatic.Critical!.Value, RecoveryMargin = automatic.RecoveryMargin }
            : monitor.Health;
        var custom = new StackPanel(); Children.Add(custom);
        _direction = Choice(custom, "Severity direction (HighIsBad / LowIsBad)", Enum.GetValues<MonitorRangeDirection>(), initial.Direction);
        _warning = TextField(custom, "Warning threshold (" + monitor.Sensor.Unit + ")", initial.Warning.ToString(CultureInfo.InvariantCulture));
        _critical = TextField(custom, "Critical threshold (" + monitor.Sensor.Unit + ")", initial.Critical.ToString(CultureInfo.InvariantCulture));
        _margin = TextField(custom, "Recovery margin (prevents status flicker)", initial.RecoveryMargin.ToString(CultureInfo.InvariantCulture));
        void UpdateMode()
        {
            custom.IsEnabled = _mode.SelectedItem is MonitorHealthMode.Custom;
            preview.Visibility = custom.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
        }
        _mode.SelectionChanged += (_, _) => UpdateMode(); UpdateMode();
    }

    public MonitorHealthSettings Read()
    {
        var settings = new MonitorHealthSettings { Mode = (MonitorHealthMode)_mode.SelectedItem };
        if (settings.Mode == MonitorHealthMode.Custom)
        {
            settings.Direction = (MonitorRangeDirection)_direction.SelectedItem;
            settings.Warning = Number(_warning.Text); settings.Critical = Number(_critical.Text);
            settings.RecoveryMargin = Number(_margin.Text);
        }
        settings.Validate(); return settings;
    }
}
