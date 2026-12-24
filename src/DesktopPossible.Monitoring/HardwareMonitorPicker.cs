using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames
{
    /// <summary>A device-first picker. Each page narrows the next choice instead of exposing a global sensor list.</summary>
    internal sealed class HardwareMonitorPicker : Window
    {
        private readonly Func<CancellationToken, Task<IReadOnlyList<HardwareSensor>>> _discover;
        private readonly Func<HashSet<string>> _existing;
        private readonly Action<HardwareSensor, string, int> _add;
        private readonly CancellationTokenSource _cancellation = new();
        private readonly TextBlock _steps = new() { Margin = new Thickness(0, 8, 0, 12), Foreground = Brushes.DimGray };
        private readonly TextBlock _breadcrumb = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), FontWeight = FontWeights.SemiBold };
        private readonly ContentControl _page = new();
        private readonly Button _back = new() { Content = "Back", Padding = new Thickness(16, 7, 16, 7), Visibility = Visibility.Collapsed };
        private readonly Button _confirm = new() { Content = "Add monitor", Padding = new Thickness(16, 7, 16, 7), Visibility = Visibility.Collapsed, IsEnabled = false };
        private SensorCategoryGroup[] _categories = Array.Empty<SensorCategoryGroup>();
        private SensorCategoryGroup? _category;
        private SensorDeviceGroup? _device;
        private SensorMetricGroup? _metric;
        private HardwareSensor? _selected;
        private TextBox? _name;
        private TextBox? _interval;
        private int _step;

        public HardwareMonitorPicker(Func<CancellationToken, Task<IReadOnlyList<HardwareSensor>>> discover,
            Func<HashSet<string>> existing, Action<HardwareSensor, string, int> add)
        {
            _discover = discover; _existing = existing; _add = add;
            Title = "Add hardware monitor";
            Width = Math.Min(940, SystemParameters.WorkArea.Width - 40);
            Height = Math.Min(820, SystemParameters.WorkArea.Height - 60);
            MinWidth = 620; MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Brushes.White;
            var root = new DockPanel { Margin = new Thickness(22) };
            var footer = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
            footer.Children.Add(_back);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(actions, Dock.Right); footer.Children.Add(actions);
            var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(0, 0, 10, 0) };
            cancel.Click += (_, _) => Close(); actions.Children.Add(cancel); actions.Children.Add(_confirm);
            var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
            header.Children.Add(new TextBlock { Text = "What would you like to monitor?", FontSize = 25, FontWeight = FontWeights.SemiBold });
            header.Children.Add(_steps); header.Children.Add(_breadcrumb);
            root.Children.Add(new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            Content = root;
            _back.Click += (_, _) => { if (_step == 3) ShowMetrics(); else ShowDevices(); };
            _confirm.Click += (_, _) => Confirm();
            Loaded += async (_, _) => await LoadAsync();
            Closed += (_, _) => { _cancellation.Cancel(); _cancellation.Dispose(); };
        }

        private async Task LoadAsync()
        {
            _steps.Text = "1  Choose device    →    2  Choose metric    →    3  Reading & update";
            _page.Content = Note("Finding your hardware…", "We’ll organize the available readings by device and what they measure. This can take a few seconds.");
            try
            {
                _categories = HardwareSensorCatalog.Build(await _discover(_cancellation.Token));
                if (_cancellation.IsCancellationRequested) return;
                ShowDevices();
            }
            catch (OperationCanceledException) when (_cancellation.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_cancellation.IsCancellationRequested) return;
                var panel = Note("Couldn’t discover hardware", "Close this window and retry. " + (ex is InvalidOperationException ? ex.Message : ex.GetType().Name));
                _page.Content = panel;
            }
        }

        private void SetStep(int step, string breadcrumb)
        {
            _step = step; _selected = null;
            _steps.Text = $"Step {step} of 3 · " + (step == 1 ? "Choose a device" : step == 2 ? "Choose what to measure" : "Choose a reading and update interval");
            _breadcrumb.Text = breadcrumb;
            _back.Visibility = step == 1 ? Visibility.Collapsed : Visibility.Visible;
            _confirm.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
            _confirm.IsEnabled = false;
        }

        private void ShowDevices()
        {
            SetStep(1, "Start with a hardware category, then choose the device you care about.");
            if (_categories.Length == 0)
            {
                _page.Content = Note("No devices found", "Close this window and retry discovery. Check sensor access in Options → Monitoring if expected hardware is missing.");
                return;
            }
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(235) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
            var categories = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.White, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 18, 0) };
            AutomationProperties.SetName(categories, "Hardware categories");
            ScrollViewer.SetHorizontalScrollBarVisibility(categories, ScrollBarVisibility.Disabled);
            var devices = new StackPanel(); Grid.SetColumn(devices, 1);
            grid.Children.Add(categories); grid.Children.Add(devices);
            foreach (var category in _categories)
            {
                int system = category.Devices.Count(d => d.IsSystemInterface);
                string count = system == 0 ? $"{category.Devices.Length} device(s)" : $"{category.Devices.Length - system} devices + {system} system interfaces";
                var item = new ListBoxItem { Tag = category, Content = Note(category.Name, category.Description + "\n" + count), Padding = new Thickness(8), Margin = new Thickness(0, 0, 5, 5) };
                AutomationProperties.SetName(item, category.Name); categories.Items.Add(item);
            }
            categories.SelectionChanged += (_, _) =>
            {
                _category = (categories.SelectedItem as ListBoxItem)?.Tag as SensorCategoryGroup;
                _device = null; _metric = null; devices.Children.Clear();
                if (_category == null) return;
                devices.Children.Add(Note("Choose a device", "You’ll choose temperature, usage, or another metric next."));
                var cards = new StackPanel();
                void ShowCards(bool includeSystem)
                {
                    cards.Children.Clear();
                    foreach (var device in _category.Devices.Where(d => includeSystem || !d.IsSystemInterface))
                    {
                        string summary = string.Join(" · ", device.Metrics.Select(m => m.Name));
                        cards.Children.Add(Card(device.Name, summary, () => { _device = device; ShowMetrics(); }));
                    }
                }
                int system = _category.Devices.Count(d => d.IsSystemInterface);
                if (system > 0)
                {
                    var more = new CheckBox { Content = $"Show Windows filter and system interfaces ({system})", Margin = new Thickness(0, 8, 0, 10), IsChecked = system == _category.Devices.Length };
                    more.Checked += (_, _) => ShowCards(true); more.Unchecked += (_, _) => ShowCards(false);
                    devices.Children.Add(HardwareMonitoringFormManager.Help("Start with your Wi-Fi, Ethernet, or VPN adapter. Windows also exposes internal filter interfaces, which usually aren’t the connection you want."));
                    devices.Children.Add(more);
                }
                devices.Children.Add(cards); ShowCards(system == _category.Devices.Length);
                devices.Children.Add(HardwareMonitoringFormManager.Help("Missing a device or temperature sensor? Sensor access and the optional elevated helper are in Options → Monitoring."));
            };
            _page.Content = grid;
            categories.SelectedIndex = Math.Max(0, Array.FindIndex(_categories, c => c.Id == _category?.Id));
        }

        private void ShowMetrics()
        {
            if (_category == null || _device == null) { ShowDevices(); return; }
            SetStep(2, _category.Name + "  ›  " + _device.Name);
            var panel = Note("What do you want to measure?", "Choose a type of measurement. Only metrics exposed by this device are shown.");
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < _device.Metrics.Length; i++)
            {
                if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var metric = _device.Metrics[i];
                string availability = metric.Readings.All(r => r.Available == false) ? " · No values available during discovery" : "";
                var card = Card(metric.Name, metric.Description + $"\n{metric.Readings.Length} reading(s)" + availability,
                    () => { _metric = metric; ShowReadings(); });
                Grid.SetColumn(card, i % 2); Grid.SetRow(card, i / 2); grid.Children.Add(card);
            }
            panel.Children.Add(grid); _page.Content = panel;
        }

        private void ShowReadings()
        {
            if (_device == null || _metric == null) { ShowDevices(); return; }
            SetStep(3, _device.Name + "  ›  " + _metric.Name);
            var panel = Note("Which reading?", _metric.Description);
            var existing = _existing();
            var list = new ListBox { Height = 230, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 8, 0, 12) };
            AutomationProperties.SetName(list, "Available readings");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            void ShowReadingsList(bool includeDetails)
            {
                list.Items.Clear();
                foreach (var reading in _metric.Readings.Where(r => includeDetails || !HardwareSensorCatalog.IsDetailedReading(r)))
                {
                    string status = existing.Contains(reading.Key) ? "Already monitored · opens your existing monitor" :
                        reading.Available == false ? "No value during discovery · can still be added" : "";
                    var item = new ListBoxItem { Tag = reading, Content = Note(reading.ReadingName + (string.IsNullOrWhiteSpace(reading.Unit) ? "" : "  (" + reading.Unit + ")"), status), Padding = new Thickness(6) };
                    AutomationProperties.SetName(item, reading.ReadingName + " " + reading.Unit); list.Items.Add(item);
                }
            }
            int detailed = _metric.Readings.Count(HardwareSensorCatalog.IsDetailedReading);
            if (detailed > 0 && detailed < _metric.Readings.Length)
            {
                panel.Children.Add(HardwareMonitoringFormManager.Help("Start with an overall reading. Expand individual cores and threads when you want to inspect one part of the processor."));
                var more = new CheckBox { Content = $"Show individual cores and logical processors ({detailed})", Margin = new Thickness(0, 5, 0, 5) };
                more.Checked += (_, _) => ShowReadingsList(true); more.Unchecked += (_, _) => ShowReadingsList(false);
                panel.Children.Add(more);
            }
            else if (detailed > 0) panel.Children.Add(HardwareMonitoringFormManager.Help("This metric is reported per core. Choose the core you want to monitor."));
            ShowReadingsList(detailed == _metric.Readings.Length);
            panel.Children.Add(list);
            var explanation = HardwareMonitoringFormManager.Help("Select a reading above to see what it means and configure its update interval."); panel.Children.Add(explanation);
            var settings = new StackPanel { Visibility = Visibility.Collapsed };
            _name = HardwareMonitoringFormManager.TextField(settings, "Monitor name", "");
            _interval = HardwareMonitoringFormManager.TextField(settings, "Update every (seconds, 1–3600)", "5");
            AutomationProperties.SetName(_name, "Monitor name");
            AutomationProperties.SetName(_interval, "Update interval in seconds");
            var presets = new WrapPanel(); settings.Children.Add(presets);
            foreach (var preset in new[] { (1, "1s · fast"), (5, "5s · balanced"), (30, "30s · light"), (60, "1m · slow") })
                HardwareMonitoringFormManager.AddButton(presets, preset.Item2, () => _interval.Text = preset.Item1.ToString());
            settings.Children.Add(HardwareMonitoringFormManager.Help("Five seconds is a useful starting point. Shorter intervals detect changes sooner and do more work. You can add alerts after creating the monitor."));
            panel.Children.Add(settings);
            list.SelectionChanged += (_, _) =>
            {
                _selected = (list.SelectedItem as ListBoxItem)?.Tag as HardwareSensor;
                _confirm.IsEnabled = _selected != null;
                if (_selected == null) { settings.Visibility = Visibility.Collapsed; explanation.Text = "Select a reading above to see what it means and configure its update interval."; return; }
                bool added = existing.Contains(_selected.Key);
                _confirm.Content = added ? "Edit existing monitor" : "Add monitor";
                explanation.Text = HardwareSensorCatalog.ReadingGuidance(_selected) + (added ? "\nThis reading already has a shared monitor. Open it to change its name, interval, or alerts." : "");
                _name.Text = _selected.Name;
                settings.Visibility = added ? Visibility.Collapsed : Visibility.Visible;
            };
            _page.Content = panel;
        }

        private void Confirm()
        {
            if (_selected == null) return;
            try
            {
                bool existing = _existing().Contains(_selected.Key);
                int seconds = existing ? 5 : HardwareMonitoringFormManager.Integer(_interval!.Text);
                if (seconds < 1 || seconds > 3600) throw new ArgumentException("Choose an update interval from 1 to 3600 seconds.");
                _add(_selected, _name!.Text.Trim(), seconds);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex is ArgumentException or InvalidOperationException ? ex.Message : "Unable to save monitor: " + ex.GetType().Name, "Hardware Monitoring");
            }
        }

        private static StackPanel Note(string title, string description)
        {
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black });
            if (!string.IsNullOrWhiteSpace(description)) panel.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 5, 0, 8) });
            return panel;
        }

        private static Button Card(string title, string description, Action action)
        {
            var button = new Button
            {
                Content = Note(title, description),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 10, 10),
                Background = new SolidColorBrush(Color.FromRgb(245, 248, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(210, 220, 232))
            };
            AutomationProperties.SetName(button, title);
            button.Click += (_, _) => action();
            return button;
        }
    }
}
