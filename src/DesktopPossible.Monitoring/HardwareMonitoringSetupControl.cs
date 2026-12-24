using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using Newtonsoft.Json.Linq;
using static Desktop_Frames.HardwareMonitoringFormManager;

namespace Desktop_Frames
{
    /// <summary>Separate shared collection, profile displays, alerts, and sensor access.</summary>
    internal sealed class HardwareMonitoringSetupControl : DockPanel
    {
        private readonly TabControl _tabs = new();
        private readonly DataGrid _monitors = Table();
        private readonly DataGrid _frames = Table();
        private readonly DataGrid _alerts = Table();
        private readonly ComboBox _alertMonitor = new() { DisplayMemberPath = "Name", SelectedValuePath = "Id", MinHeight = 30 };
        private readonly TextBlock _status = Help("");
        private readonly TextBlock _scope = Help("");
        private readonly TextBlock _monitorHint = Help("");
        private readonly TextBlock _frameHint = Help("");
        private readonly TextBlock _alertHint = Help("");
        private readonly SensorAccessControl _access = new();
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

        public HardwareMonitoringSetupControl()
        {
            OptionsAppearance.Apply(this);
            Margin = new Thickness(28);
            var heading = Heading("Hardware Monitoring"); heading.FontSize = 30; heading.Margin = new Thickness(0, 0, 0, 16); SetDock(heading, Dock.Top); Children.Add(heading);
            AddTab("Monitors", Monitors());
            AddTab("Frames", Frames());
            AddTab("Alerts", Alerts());
            AddTab("Advanced", Advanced());
            Children.Add(_tabs);
            _tabs.SelectionChanged += (_, e) => { if (e.Source == _tabs) Reload(); };
            _timer.Tick += (_, _) => { if (_tabs.SelectedIndex == 0) ReloadMonitors(); UpdateStatus(); };
            Loaded += (_, _) => { Reload(); _timer.Start(); };
            Unloaded += (_, _) => _timer.Stop();
        }

        private void AddTab(string title, StackPanel panel) => _tabs.Items.Add(new TabItem
        {
            Header = title,
            Padding = new Thickness(14, 8, 14, 8),
            Content = new ScrollViewer { Content = panel, Padding = new Thickness(10), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        });

        private static DataGrid Table() => new()
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            Height = 240,
            Margin = new Thickness(0, 8, 0, 4),
            CanUserResizeRows = false,
            RowHeaderWidth = 0,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            MinRowHeight = 30,
            Background = System.Windows.Media.Brushes.White
        };

        private static void Column(DataGrid table, string title, string path, double width = 1)
        {
            var style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(4)));
            table.Columns.Add(new DataGridTextColumn
            {
                Header = title,
                Binding = new Binding(path),
                ElementStyle = style,
                MinWidth = 65,
                Width = new DataGridLength(width, DataGridLengthUnitType.Star)
            });
        }

        private StackPanel Monitors()
        {
            var panel = new StackPanel();
            panel.Children.Add(Help("Choose the readings to collect. Each monitor has its own update interval and is shared by all frames and profiles."));
            Column(_monitors, "Monitor", "Name", 2); Column(_monitors, "Current reading", "Reading", 2);
            Column(_monitors, "Interval", "Interval"); Column(_monitors, "State", "State");
            panel.Children.Add(_monitors); panel.Children.Add(_monitorHint);
            var buttons = new WrapPanel(); panel.Children.Add(buttons);
            AddButton(buttons, "Add monitor…", async () => { await AddMonitorAsync(); Reload(); });
            AddButton(buttons, "Edit monitor…", EditSelectedMonitor);
            AddButton(buttons, "Enable / disable", () =>
            {
                var config = HardwareMonitoringManager.Configuration();
                var monitor = config.Monitors.FirstOrDefault(m => m.Id == (_monitors.SelectedItem as MonitorRow)?.Id);
                if (monitor == null) return;
                monitor.Enabled = !monitor.Enabled; HardwareMonitoringManager.Save(config); Reload();
            });
            AddButton(buttons, "Delete monitor", () =>
            {
                if (_monitors.SelectedItem is not MonitorRow row) return;
                if (MessageBox.Show("Delete this shared monitor and its alerts? Existing displays will show Missing monitor.", "Delete monitor", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                var config = HardwareMonitoringManager.Configuration(); config.Monitors.RemoveAll(m => m.Id == row.Id);
                HardwareMonitoringManager.Save(config); Reload();
            });
            _monitors.MouseDoubleClick += (_, _) => EditSelectedMonitor();
            panel.Children.Add(Help("Removing a display does not stop collection. Disable or delete its shared monitor here. Configure notification rules on the Alerts tab."));
            panel.Children.Add(Help("A reading is unavailable? CPU temperatures may need the PawnIO driver and elevated sensor access. Check Advanced for installation and permissions."));
            AddButton(panel, "Open Advanced…", ShowAdvanced);
            return panel;
        }

        public void ShowAdvanced() => _tabs.SelectedIndex = 3;

        private void EditSelectedMonitor()
        {
            if (_monitors.SelectedItem is not MonitorRow row) return;
            EditMonitor(row.Id); Reload();
        }

        private StackPanel Frames()
        {
            var panel = new StackPanel(); panel.Children.Add(_scope);
            Column(_frames, "Frame", "Name", 2); Column(_frames, "Layout", "Layout"); Column(_frames, "Displays", "Count");
            panel.Children.Add(_frames); panel.Children.Add(_frameHint);
            var buttons = new WrapPanel(); panel.Children.Add(buttons);
            AddButton(buttons, "New frame…", () => { MonitoringFrameManager.Edit(MonitoringFrameManager.CreateNew()); Reload(); });
            AddButton(buttons, "Edit frame…", EditSelectedFrame);
            AddButton(buttons, "Delete frame", () =>
            {
                if (_frames.SelectedItem is not FrameRow row) return;
                var frame = CurrentFrame(row.Id); if (frame == null) { Reload(); return; }
                if (MessageBox.Show("Delete this monitoring frame? Shared monitors and alerts will continue running.", "Delete frame", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                BackupManager.BackupDeletedFrame(frame);
                Framemanager.DetachFrame(row.Id); Reload();
            });
            _frames.MouseDoubleClick += (_, _) => EditSelectedFrame();
            panel.Children.Add(Help("Edit a frame to rename it, choose Cards, Horizontal, or Grid, and arrange its displays. Each display can show a number, bar, gauge, or history chart."));
            return panel;
        }

        private static JObject? CurrentFrame(string id) => FrameDataManager.FrameData?
            .Where(f => MonitoringFrameManager.IsMonitoring(f)).Select(f => (JObject)(f as JObject ?? JObject.FromObject(f)))
            .FirstOrDefault(f => (string?)f["Id"] == id);

        private void EditSelectedFrame()
        {
            if (_frames.SelectedItem is not FrameRow row) return;
            var frame = CurrentFrame(row.Id); if (frame != null) MonitoringFrameManager.Edit(frame);
            Reload();
        }

        private StackPanel Alerts()
        {
            var panel = new StackPanel();
            panel.Children.Add(Help("Manage alert rules for every shared monitor. Rules keep running even when their frames are hidden."));
            Column(_alerts, "Monitor", "Monitor", 1.5); Column(_alerts, "Rule", "Name", 1.5);
            Column(_alerts, "Condition", "Condition", 1.5); Column(_alerts, "State", "State");
            panel.Children.Add(_alerts); panel.Children.Add(_alertHint);
            panel.Children.Add(Help("Monitor for a new rule")); panel.Children.Add(_alertMonitor);
            var buttons = new WrapPanel(); panel.Children.Add(buttons);
            AddButton(buttons, "Add rule…", () =>
            {
                if (_alertMonitor.SelectedItem is not HardwareMonitorDefinition monitor) return;
                var rule = new MonitorRule();
                if (EditRule(rule, monitor.Name + " (" + monitor.Sensor.Unit + ")")) SaveRule(monitor.Id, rule, false);
                Reload();
            });
            AddButton(buttons, "Edit rule…", EditSelectedRule);
            AddButton(buttons, "Enable / disable", () => ChangeSelectedRule(false));
            AddButton(buttons, "Delete rule", () => ChangeSelectedRule(true));
            _alerts.MouseDoubleClick += (_, _) => EditSelectedRule();
            var account = new StackPanel();
            account.Children.Add(Help("Your access token is protected for your Windows account and shared by all rules. A blank field uses the saved token when checking the account; saving a blank field removes it."));
            var token = new PasswordBox { Margin = new Thickness(0, 5, 0, 5) }; account.Children.Add(token);
            AddButton(account, "Save token", () => { HardwareMonitoringManager.SavePushbulletToken(token.Password); token.Clear(); });
            AddButton(account, "Check account / list devices", async () =>
            {
                var devices = await HardwareMonitoringManager.PushbulletDevicesAsync(token.Password, CancellationToken.None);
                MessageBox.Show(devices.Count == 0 ? "No active devices found." : string.Join("\n", devices.Select(d => d.Name)), "Pushbullet devices");
            });
            panel.Children.Add(new Expander { Header = "Pushbullet account", Content = account, Margin = new Thickness(0, 16, 0, 8) });
            return panel;
        }

        private static void SaveRule(string monitorId, MonitorRule rule, bool existing)
        {
            var config = HardwareMonitoringManager.Configuration();
            var monitor = config.Monitors.FirstOrDefault(m => m.Id == monitorId) ?? throw new InvalidOperationException("This monitor was deleted.");
            int index = monitor.Rules.FindIndex(r => r.Id == rule.Id);
            if (existing && index < 0) throw new InvalidOperationException("This rule was deleted.");
            if (index < 0) monitor.Rules.Add(rule); else monitor.Rules[index] = rule;
            HardwareMonitoringManager.Save(config);
        }

        private void EditSelectedRule()
        {
            if (_alerts.SelectedItem is not AlertRow row) return;
            var monitor = HardwareMonitoringManager.Configuration().Monitors.FirstOrDefault(m => m.Id == row.MonitorId);
            var rule = monitor?.Rules.FirstOrDefault(r => r.Id == row.Id);
            if (rule != null && EditRule(rule, monitor!.Name + " (" + monitor.Sensor.Unit + ")")) SaveRule(row.MonitorId, rule, true);
            Reload();
        }

        private void ChangeSelectedRule(bool delete)
        {
            if (_alerts.SelectedItem is not AlertRow row) return;
            var config = HardwareMonitoringManager.Configuration();
            var monitor = config.Monitors.FirstOrDefault(m => m.Id == row.MonitorId);
            var rule = monitor?.Rules.FirstOrDefault(r => r.Id == row.Id); if (rule == null) return;
            if (delete)
            {
                if (MessageBox.Show("Delete this alert rule?", "Delete rule", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                monitor!.Rules.Remove(rule);
            }
            else rule.Enabled = !rule.Enabled;
            HardwareMonitoringManager.Save(config); Reload();
        }

        private StackPanel Advanced()
        {
            var panel = new StackPanel(); panel.Children.Add(Heading("Sensor access")); panel.Children.Add(_status);
            panel.Children.Add(_access);
            panel.Children.Add(Help("History is kept in memory: eight hours at full frequency, then hourly summaries for seven more days. History clears when the app exits, even when sensor elevation is remembered."));
            return panel;
        }

        private void UpdateStatus()
        {
            _status.Text = HardwareMonitoringManager.Status +
                (string.IsNullOrEmpty(HardwareMonitoringManager.LastActionError) ? "" : "\n" + HardwareMonitoringManager.LastActionError);
            _access.Refresh();
        }

        private void ReloadMonitors()
        {
            string? selected = (_monitors.SelectedItem as MonitorRow)?.Id;
            var rows = HardwareMonitoringManager.Snapshot(false).Select(s => new MonitorRow(s.Definition.Id, s.Definition.Name,
                s.Reading.IsValid ? $"{s.Reading.Value:G5} {s.Definition.Sensor.Unit}" : s.Reading.Status,
                $"{s.Definition.IntervalSeconds}s", !s.Definition.Enabled ? "Disabled" : s.Alarm ? "Alert" : "Enabled")).ToArray();
            if (_monitors.ItemsSource is MonitorRow[] existing && existing.Select(r => r.Id).SequenceEqual(rows.Select(r => r.Id)))
            {
                for (int i = 0; i < rows.Length; i++) existing[i].Update(rows[i]);
            }
            else
            {
                _monitors.ItemsSource = rows; _monitors.SelectedItem = rows.FirstOrDefault(r => r.Id == selected);
            }
            _monitorHint.Text = rows.Length == 0 ? "No monitors yet. Add a monitor to choose a device and measurement." : "Select a monitor to edit its name and sampling interval.";
        }

        private void Reload()
        {
            ReloadMonitors(); UpdateStatus();
            string? frameId = (_frames.SelectedItem as FrameRow)?.Id;
            var frames = FrameDataManager.FrameData?.Where(f => MonitoringFrameManager.IsMonitoring(f))
                .Select(f => (JObject)(f as JObject ?? JObject.FromObject(f)))
                .Select(f => new FrameRow((string?)f["Id"] ?? "", (string?)f["Title"] ?? "", (string?)f["MonitoringLayout"] ?? "Cards", (f["MonitorPlacements"] as JArray)?.Count ?? 0)).ToArray() ?? Array.Empty<FrameRow>();
            _frames.ItemsSource = frames; _frames.SelectedItem = frames.FirstOrDefault(f => f.Id == frameId);
            _scope.Text = "Monitoring frames in the current profile: " + ProfileManager.CurrentProfileName;
            _frameHint.Text = frames.Length == 0 ? "No monitoring frames in this profile. Create one to arrange your readings." : "Select a frame to edit its name, layout, and displays.";
            var selected = _alerts.SelectedItem as AlertRow;
            var config = HardwareMonitoringManager.Configuration();
            var alerts = config.Monitors.SelectMany(m => m.Rules.Select(r => new AlertRow(m.Id, r.Id, m.Name, r.Name,
                r.Condition == MonitorCondition.NoData ? $"No data for {r.DurationSeconds}s" : $"{r.Condition} {r.Threshold:G5} {m.Sensor.Unit}",
                !r.Enabled ? "Disabled" : !m.Enabled ? "Monitor off" : "Enabled"))).ToArray();
            _alerts.ItemsSource = alerts; _alerts.SelectedItem = alerts.FirstOrDefault(r => r.Id == selected?.Id && r.MonitorId == selected?.MonitorId);
            string? monitorId = _alertMonitor.SelectedValue as string;
            _alertMonitor.ItemsSource = config.Monitors; _alertMonitor.SelectedValue = monitorId;
            if (_alertMonitor.SelectedIndex < 0 && config.Monitors.Count > 0) _alertMonitor.SelectedIndex = 0;
            _alertHint.Text = config.Monitors.Count == 0 ? "Add a monitor on the Monitors tab before creating an alert." : alerts.Length == 0 ? "No alert rules yet. Choose a monitor below and add a rule." : "Select a rule to edit its conditions and notification actions.";
        }

        private sealed class MonitorRow(string id, string name, string reading, string interval, string state) : INotifyPropertyChanged
        {
            public string Id { get; } = id;
            public string Name { get; private set; } = name;
            public string Reading { get; private set; } = reading;
            public string Interval { get; private set; } = interval;
            public string State { get; private set; } = state;
            public event PropertyChangedEventHandler? PropertyChanged;
            public void Update(MonitorRow value)
            {
                if (Name == value.Name && Reading == value.Reading && Interval == value.Interval && State == value.State) return;
                Name = value.Name; Reading = value.Reading; Interval = value.Interval; State = value.State;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
            }
        }
        private sealed record FrameRow(string Id, string Name, string Layout, int Count);
        private sealed record AlertRow(string MonitorId, string Id, string Monitor, string Name, string Condition, string State);
    }
}
