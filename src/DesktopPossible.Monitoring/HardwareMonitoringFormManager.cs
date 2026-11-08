using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace Desktop_Frames
{
    /// <summary>Configuration UI for global monitors. Frame placements never own alert settings.</summary>
    public static class HardwareMonitoringFormManager
    {
        public static FrameworkElement CreateSetupContent() => new HardwareMonitoringSetupControl();
        public static Task AddMonitorAsync()
        {
            string? openExisting = null;
            var dialog = new HardwareMonitorPicker(HardwareMonitoringManager.DiscoverAsync,
                () => HardwareMonitoringManager.Configuration().Monitors.Select(m => m.Sensor.Key).ToHashSet(StringComparer.Ordinal),
                (sensor, name, interval) =>
            {
                var configuration = HardwareMonitoringManager.Configuration();
                var existing = configuration.Monitors.FirstOrDefault(m => m.Sensor.Key == sensor.Key);
                if (existing != null) { openExisting = existing.Id; return; }
                configuration.Monitors.Add(new HardwareMonitorDefinition
                {
                    Sensor = sensor,
                    Name = string.IsNullOrWhiteSpace(name) ? sensor.Name : name,
                    IntervalSeconds = interval
                });
                HardwareMonitoringManager.Save(configuration);
            });
            dialog.ShowDialog();
            if (openExisting != null) EditMonitor(openExisting);
            return Task.CompletedTask;
        }

        public static void EditMonitor(string id)
        {
            var configuration = HardwareMonitoringManager.Configuration();
            var monitor = configuration.Monitors.FirstOrDefault(m => m.Id == id);
            if (monitor == null) return;
            var panel = new StackPanel(); var dialog = Dialog("Edit shared monitor", panel);
            panel.Children.Add(Help(monitor.Sensor.Name + " (" + monitor.Sensor.Unit + ")\nChanges affect every display of this monitor."));
            var name = TextField(panel, "Name", monitor.Name);
            var interval = TextField(panel, "Update interval (seconds)", monitor.IntervalSeconds.ToString(CultureInfo.InvariantCulture));
            var enabled = Check(panel, "Enabled", monitor.Enabled);
            var health = new MonitorHealthEditor(monitor, HardwareMonitoringManager.SnapshotMonitor(monitor.Id, false)?.Reading ?? new MonitorReading(null));
            panel.Children.Add(new Expander { Header = "Ranges & status", Content = health, Margin = new Thickness(0, 12, 0, 8) });
            panel.Children.Add(Help("Manage alert rules for this monitor on the Alerts tab."));
            AddButton(panel, "Save", () =>
            {
                monitor.Name = name.Text.Trim(); monitor.IntervalSeconds = Integer(interval.Text); monitor.Enabled = enabled.IsChecked == true;
                // Merge only this definition; another dialog may have added a different monitor.
                var current = HardwareMonitoringManager.Configuration();
                int index = current.Monitors.FindIndex(m => m.Id == id);
                if (index < 0) throw new InvalidOperationException("This monitor was deleted.");
                current.Monitors[index].Name = monitor.Name;
                current.Monitors[index].IntervalSeconds = monitor.IntervalSeconds;
                current.Monitors[index].Enabled = monitor.Enabled;
                current.Monitors[index].Health = health.Read();
                HardwareMonitoringManager.Save(current); dialog.Close();
            });
            dialog.ShowDialog();
        }

        internal static bool EditRule(MonitorRule rule, string monitorName)
        {
            var panel = new StackPanel(); var dialog = Dialog("Monitor alert rule", panel);
            panel.Children.Add(Heading(monitorName));
            var name = TextField(panel, "Name", rule.Name);
            var enabled = Check(panel, "Enabled", rule.Enabled);
            var condition = Choice(panel, "Condition", Enum.GetValues<MonitorCondition>(), rule.Condition);
            var threshold = TextField(panel, "Trigger threshold (sensor units)", rule.Threshold.ToString(CultureInfo.InvariantCulture));
            var recovery = TextField(panel, "Recovery threshold (sensor units)", rule.RecoveryThreshold.ToString(CultureInfo.InvariantCulture));
            var duration = TextField(panel, "Breach duration / no-data timeout (seconds)", rule.DurationSeconds.ToString(CultureInfo.InvariantCulture));
            var repeat = TextField(panel, "Repeat interval (seconds, 0 = once)", rule.RepeatSeconds.ToString(CultureInfo.InvariantCulture));
            var notifyRecovery = Check(panel, "Notify when recovered", rule.NotifyRecovery);
            panel.Children.Add(Heading("Actions"));
            var visual = Check(panel, "Visual warning", rule.Actions.Visual);
            var desktop = Check(panel, "Desktop notification", rule.Actions.DesktopNotification);
            var sound = Check(panel, "Sound", rule.Actions.Sound);
            var push = Check(panel, "Pushbullet notification", rule.Actions.Pushbullet);
            var all = Check(panel, "Pushbullet: all devices", rule.Actions.AllDevices);
            var devices = new ListBox { Height = 90, SelectionMode = SelectionMode.Multiple, DisplayMemberPath = "Name" };
            panel.Children.Add(devices);
            foreach (string id in rule.Actions.DeviceIds) { var item = new PushbulletDevice(id, id); devices.Items.Add(item); devices.SelectedItems.Add(item); }
            AddButton(panel, "Load Pushbullet devices", async () =>
            {
                var selected = devices.SelectedItems.Cast<PushbulletDevice>().Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
                var available = await HardwareMonitoringManager.PushbulletDevicesAsync("", CancellationToken.None);
                devices.Items.Clear();
                foreach (var device in available.Concat(selected.Except(available.Select(d => d.Id)).Select(id => new PushbulletDevice(id, id + " (unavailable)"))))
                { devices.Items.Add(device); if (selected.Contains(device.Id)) devices.SelectedItems.Add(device); }
            });
            var launch = Check(panel, "Launch a process (normal user permissions)", rule.Actions.LaunchProcess);
            var executable = TextField(panel, "Executable (absolute path)", rule.Actions.Executable);
            AddButton(panel, "Browse executable…", () =>
            {
                var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Programs (*.exe)|*.exe" };
                if (picker.ShowDialog(dialog) == true) executable.Text = picker.FileName;
            });
            var directory = TextField(panel, "Working directory (optional)", rule.Actions.WorkingDirectory);
            var arguments = TextField(panel, "Arguments: one per line; {sensor}, {value}, {unit}, {threshold}", string.Join("\n", rule.Actions.Arguments));
            arguments.AcceptsReturn = true; arguments.Height = 85; arguments.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            panel.Children.Add(Help("A running process is not launched again. Recovery notifications do not launch processes."));
            AddButton(panel, "Save rule", () =>
            {
                rule.Name = name.Text.Trim(); rule.Enabled = enabled.IsChecked == true; rule.Condition = (MonitorCondition)condition.SelectedItem;
                rule.Threshold = Number(threshold.Text); rule.RecoveryThreshold = Number(recovery.Text);
                rule.DurationSeconds = Integer(duration.Text); rule.RepeatSeconds = Integer(repeat.Text); rule.NotifyRecovery = notifyRecovery.IsChecked == true;
                rule.Actions = new MonitorActions
                {
                    Visual = visual.IsChecked == true,
                    DesktopNotification = desktop.IsChecked == true,
                    Sound = sound.IsChecked == true,
                    Pushbullet = push.IsChecked == true,
                    AllDevices = all.IsChecked == true,
                    DeviceIds = devices.SelectedItems.Cast<PushbulletDevice>().Select(d => d.Id).ToList(),
                    LaunchProcess = launch.IsChecked == true,
                    Executable = executable.Text.Trim(),
                    WorkingDirectory = directory.Text.Trim(),
                    Arguments = string.IsNullOrEmpty(arguments.Text) ? new() : arguments.Text.Replace("\r", "").Split('\n').ToList()
                };
                rule.Validate(); dialog.DialogResult = true;
            });
            return dialog.ShowDialog() == true;
        }

        internal static Window Dialog(string title, StackPanel content) => new()
        {
            Title = title,
            Width = 580,
            Height = Math.Min(800, SystemParameters.WorkArea.Height - 60),
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = Brushes.White,
            Content = new ScrollViewer { Content = content, Margin = new Thickness(20), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        internal static TextBlock Heading(string text) => new() { Text = text, FontSize = 19, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 8) };
        internal static TextBlock Help(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 4, 0, 8) };
        internal static TextBox TextField(Panel panel, string label, string value)
        {
            panel.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 3) });
            var field = new TextBox { Text = value, Padding = new Thickness(5), MinHeight = 28 }; panel.Children.Add(field); return field;
        }
        internal static CheckBox Check(Panel panel, string label, bool value)
        {
            var field = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 5, 0, 5) }; panel.Children.Add(field); return field;
        }
        internal static ComboBox Choice<T>(Panel panel, string label, IEnumerable<T> values, T selected)
        {
            panel.Children.Add(Help(label));
            var field = new ComboBox { ItemsSource = values, SelectedItem = selected, MinHeight = 28 }; panel.Children.Add(field); return field;
        }
        internal static void AddButton(Panel panel, string text, Action action) => AddButton(panel, text, () => { action(); return Task.CompletedTask; });
        internal static void AddButton(Panel panel, string text, Func<Task> action)
        {
            var button = new Button { Content = text, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 5, 7, 5), HorizontalAlignment = HorizontalAlignment.Left };
            button.Click += async (_, _) =>
            {
                button.IsEnabled = false;
                try { await action(); }
                catch (Exception ex) { MessageBox.Show(ex is ArgumentException or InvalidOperationException ? ex.Message : "Operation failed: " + ex.GetType().Name, "Hardware Monitoring"); }
                finally { button.IsEnabled = true; }
            };
            panel.Children.Add(button);
        }
        internal static int Integer(string value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : throw new ArgumentException("Enter a whole number of seconds.");
        internal static double Number(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? number : throw new ArgumentException("Enter a finite numeric threshold or scale.");
    }
}
