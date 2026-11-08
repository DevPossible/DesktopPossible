using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.WPF;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    public static class MonitoringFrameManager
    {
        public const string Type = "Monitoring";
        public static bool IsMonitoring(dynamic frame)
        { try { return frame?.ItemsType?.ToString() == Type; } catch { return false; } }

        public static dynamic CreateNew()
        {
            dynamic frame = FrameDataManager.CreateNewFrame("Hardware Monitoring", Type, 80, 80);
            var values = (IDictionary<string, object>)frame;
            values["Title"] = "Hardware Monitoring";
            values["Width"] = 520; values["Height"] = 340; values["UnrolledHeight"] = 340;
            values["MonitoringLayout"] = MonitoringLayout.Cards.ToString();
            values["MonitorPlacements"] = new JArray();
            var record = JObject.FromObject(frame);
            int index = FrameDataManager.FrameData.IndexOf(frame);
            FrameDataManager.FrameData[index] = record;
            FrameDataManager.SaveFrameData();
            Framemanager.CreateFrame(record, Framemanager.GetOrCreateTargetChecker());
            return record;
        }

        private static List<MonitorPlacement> Placements(JObject frame)
        {
            try { return frame["MonitorPlacements"]?.ToObject<List<MonitorPlacement>>()?.Where(p => p != null).ToList() ?? new(); }
            catch { return new(); }
        }

        public static void CreateContent(dynamic frame, DockPanel parent)
        {
            JObject record = frame as JObject ?? JObject.FromObject(frame);
            var host = new ContentControl { Tag = "MonitoringContent" };
            parent.Children.Add(host);
            Render(record, host);
        }

        private static void Render(JObject frame, ContentControl host)
        {
            Enum.TryParse((string?)frame["MonitoringLayout"], out MonitoringLayout layout);
            Panel panel = layout switch
            {
                MonitoringLayout.Horizontal => new StackPanel { Orientation = Orientation.Horizontal },
                MonitoringLayout.Grid => new UniformGrid { Columns = 2 },
                _ => new WrapPanel()
            };
            var placements = Placements(frame);
            if (placements.Count == 0)
                panel.Children.Add(new TextBlock { Text = "Right-click → Configure monitors… to add readings.", Foreground = Brushes.White, Margin = new Thickness(14), TextWrapping = TextWrapping.Wrap });
            foreach (var placement in placements)
                panel.Children.Add(new MonitorDisplayControl(placement) { Width = layout == MonitoringLayout.Grid ? double.NaN : 230, MinWidth = 140, Margin = new Thickness(5) });
            host.Content = new ScrollViewer
            {
                Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = layout == MonitoringLayout.Horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled
            };
        }

        public static void Refresh(dynamic frame)
        {
            string id = frame.Id?.ToString() ?? "";
            foreach (Window window in Application.Current.Windows)
            {
                if (window.Tag?.ToString() != id) continue;
                var host = FindHost(window);
                if (host != null) Render(frame as JObject ?? JObject.FromObject(frame), host);
            }
        }

        private static ContentControl? FindHost(DependencyObject parent)
        {
            if (parent is ContentControl content && content.Tag?.ToString() == "MonitoringContent") return content;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var found = FindHost(VisualTreeHelper.GetChild(parent, i));
                if (found != null) return found;
            }
            return null;
        }

        public static void Edit(dynamic frame)
        {
            JObject record = frame as JObject ?? JObject.FromObject(frame);
            var draft = new MonitoringFrameDraft(record);
            string profile = ProfileManager.CurrentProfileName;
            var panel = new StackPanel();
            var dialog = HardwareMonitoringFormManager.Dialog("Edit monitoring frame", panel);
            dialog.Width = Math.Min(800, SystemParameters.WorkArea.Width - 60);
            var editor = new MonitoringFrameEditor(draft, HardwareMonitoringManager.Configuration().Monitors, edited =>
            {
                if (ProfileManager.CurrentProfileName != profile)
                    throw new InvalidOperationException("The current profile changed. Reopen this frame from its profile before saving.");
                dynamic? live = FrameDataManager.FrameData.FirstOrDefault(f => f.Id?.ToString() == edited.Id);
                if (live is not JObject target) throw new InvalidOperationException("This frame no longer exists in the current profile.");
                edited.ApplyTo(target);
                FrameDataManager.SaveFrameData();
                Framemanager.RefreshFrameTitle(edited.Id);
                Refresh(target);
                dialog.Close();
            });
            panel.Children.Add(editor);
            HardwareMonitoringFormManager.AddButton(panel, "Cancel", () => dialog.Close());
            dialog.ShowDialog();
        }
    }

    internal sealed class MonitorDisplayControl : Border
    {
        private readonly MonitorPlacement _placement;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
        private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _value = new() { FontSize = 23, Margin = new Thickness(0, 7, 0, 7), TextWrapping = TextWrapping.Wrap };
        private readonly ContentControl _visual = new();
        private readonly StackPanel _healthPanel = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        private readonly TextBlock _healthLabel = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _rangeCaption = new() { Foreground = Brushes.DimGray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        private readonly MonitorHealthScale _healthScale = new();
        private MonitorHealthStatus? _lastHealth;
        private readonly Button _accessHelp = new() { Content = "Open Advanced…", Padding = new Thickness(6, 3, 6, 3),
            HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed,
            ToolTip = "Check sensor permissions and install PawnIO if CPU temperatures are unavailable." };
        private DateTimeOffset? _lastRendered;
        private MonitorReading? _lastReading;
        private DateTimeOffset _lastHistoryRefresh;
        private bool _rendered;
        private CartesianChart? _historyChart;
        private PieChart? _gaugeChart;
        private ProgressBar? _bar;

        public MonitorDisplayControl(MonitorPlacement placement)
        {
            _placement = placement;
            Background = new SolidColorBrush(Color.FromArgb(235, 245, 247, 250)); ForegroundFallback();
            CornerRadius = new CornerRadius(7); Padding = new Thickness(10); BorderThickness = new Thickness(2);
            _healthPanel.Children.Add(_healthLabel); _healthPanel.Children.Add(_rangeCaption);
            var panel = new StackPanel(); panel.Children.Add(_title); panel.Children.Add(_value); panel.Children.Add(_accessHelp); panel.Children.Add(_visual); panel.Children.Add(_healthPanel); Child = panel;
            _accessHelp.Click += (_, e) => { e.Handled = true; OptionsFormManager.ShowMonitoringAdvanced(); };
            _timer.Tick += (_, _) => Update();
            Loaded += (_, _) => { Update(); _timer.Start(); };
            Unloaded += (_, _) => _timer.Stop();
        }

        private void ForegroundFallback() { _title.Foreground = Brushes.Black; _value.Foreground = Brushes.Black; }

        private void Update()
        {
            if (!IsVisible) return;
            RenderSnapshot(HardwareMonitoringManager.SnapshotMonitor(_placement.MonitorId, false),
                () => HardwareMonitoringManager.SnapshotMonitor(_placement.MonitorId, true));
        }

        public void RenderSnapshot(HardwareMonitorSnapshot? current, Func<HardwareMonitorSnapshot?>? history = null)
        {
            if (current == null)
            {
                _title.Text = "Missing monitor"; _value.Text = "Configure this display"; _visual.Content = null;
                _accessHelp.Visibility = Visibility.Collapsed; _healthPanel.Visibility = Visibility.Collapsed;
                BorderBrush = Brushes.Transparent; ForegroundFallback(); ToolTip = null; _rendered = false; return;
            }
            _accessHelp.Visibility = !current.Reading.IsValid && current.Definition.Enabled && current.LastRead.HasValue ? Visibility.Visible : Visibility.Collapsed;
            _title.Text = current.Definition.Name;
            _value.Text = current.Reading.IsValid ? $"{current.Reading.Value:G5} {current.Definition.Sensor.Unit}" : current.Reading.Status;
            ToolTip = current.LastRead.HasValue ? "Last sample: " + current.LastRead.Value.ToLocalTime().ToString("G") : "No readings yet";
            BorderBrush = current.Alarm ? Brushes.OrangeRed : Brushes.Transparent;
            var health = _placement.ShowHealth ? current.Health ?? new MonitorHealthEvaluator().Evaluate(current.Definition, current.Reading) : null;
            _healthPanel.Visibility = health == null ? Visibility.Collapsed : Visibility.Visible;
            if (health != null)
            {
                var color = new SolidColorBrush(MonitorHealthPresentation.Color(health.Level));
                _healthLabel.Text = health.Label; _healthLabel.Foreground = color; _value.Foreground = color;
                _rangeCaption.Text = health.Range.Caption(current.Definition.Sensor.Unit);
                ToolTip += "\n" + health.Detail;
                if (!current.Alarm) BorderBrush = color;
            }
            else ForegroundFallback();
            if (_rendered && _lastRendered == current.LastRead && _lastReading == current.Reading &&
                _lastHealth == health &&
                (_placement.Visualization != MonitorVisualization.History || DateTimeOffset.UtcNow - _lastHistoryRefresh < TimeSpan.FromMinutes(1))) return;
            _rendered = true; _lastRendered = current.LastRead;
            _lastHealth = health;
            _lastReading = current.Reading;
            double span = _placement.Maximum - _placement.Minimum;
            double fraction = current.Reading.IsValid && double.IsFinite(span) && span > 0 ? Math.Clamp((current.Reading.Value!.Value - _placement.Minimum) / span, 0, 1) : 0;
            switch (_placement.Visualization)
            {
                case MonitorVisualization.Bar:
                    if (health != null) { _healthScale.Set(_placement, health, current.Reading.Value); _visual.Content = _healthScale; break; }
                    _bar ??= new ProgressBar { Minimum = 0, Maximum = 1, Height = 18 };
                    _bar.Value = fraction; _bar.IsEnabled = current.Reading.IsValid; _visual.Content = _bar;
                    break;
                case MonitorVisualization.Gauge:
                    if (health != null) { _healthScale.Set(_placement, health, current.Reading.Value); _visual.Content = _healthScale; break; }
                    _gaugeChart ??= new PieChart { Height = 130, AnimationsSpeed = TimeSpan.Zero };
                    _gaugeChart.Series = new ISeries[]
                    {
                        new PieSeries<double> { Values = new[] { fraction }, InnerRadius = 20 },
                        new PieSeries<double> { Values = new[] { 1 - fraction }, InnerRadius = 20 }
                    };
                    _visual.Content = current.Reading.IsValid ? _gaugeChart : null;
                    break;
                case MonitorVisualization.History:
                    _lastHistoryRefresh = DateTimeOffset.UtcNow;
                    current = history == null ? current : history();
                    if (current == null) return;
                    var raw = MonitorChartProjection.Project(current.Samples, Math.Clamp((int)ActualWidth, 100, 1000));
                    var points = MonitorChartProjection.ProjectHours(current.Hours, h => h.Average).Select(p => new ObservablePoint(p.Timestamp.ToUnixTimeMilliseconds(), p.Value)).Concat(
                        raw.Select(p => new ObservablePoint(p.Timestamp.ToUnixTimeMilliseconds(), p.Value))).ToArray();
                    _historyChart ??= new CartesianChart
                    {
                        Height = 150, AnimationsSpeed = TimeSpan.Zero,
                        XAxes = new[] { new Axis { Labeler = value => DateTimeOffset.FromUnixTimeMilliseconds((long)value).ToLocalTime().ToString("MM-dd HH:mm"), TextSize = 10 } },
                        YAxes = new[] { new Axis { Name = current.Definition.Sensor.Unit, TextSize = 10 } }
                    };
                    _historyChart.Series = new ISeries[]
                    {
                        Line(points, "Average / samples"),
                        Line(MonitorChartProjection.ProjectHours(current.Hours, h => h.Minimum).Select(p => new ObservablePoint(p.Timestamp.ToUnixTimeMilliseconds(), p.Value)).ToArray(), "Hourly minimum"),
                        Line(MonitorChartProjection.ProjectHours(current.Hours, h => h.Maximum).Select(p => new ObservablePoint(p.Timestamp.ToUnixTimeMilliseconds(), p.Value)).ToArray(), "Hourly maximum")
                    };
                    _historyChart.Sections = HealthSections(health, points);
                    _visual.Content = _historyChart;
                    break;
                default:
                    _visual.Content = null;
                    break;
            }
        }

        private static RectangularSection[] HealthSections(MonitorHealthStatus? health, ObservablePoint[] points)
        {
            if (health?.Range.HasBands != true) return Array.Empty<RectangularSection>();
            var range = health.Range;
            double warning = range.Warning!.Value, critical = range.Critical!.Value;
            bool high = range.Direction == MonitorRangeDirection.HighIsBad;
            double padding = Math.Max(Math.Abs(critical - warning), 1);
            var values = points.Where(p => p.Y.HasValue && double.IsFinite(p.Y.Value)).Select(p => p.Y!.Value).ToArray();
            double outer = high ? Math.Max(critical + padding, values.DefaultIfEmpty(critical).Max()) : Math.Min(critical - padding, values.DefaultIfEmpty(critical).Min());
            if (!double.IsFinite(outer)) outer = critical;
            return new[]
            {
                new RectangularSection { Yi = Math.Min(warning, critical), Yj = Math.Max(warning, critical), Fill = new SolidColorPaint(new SKColor(220, 150, 30, 28)) },
                new RectangularSection { Yi = Math.Min(critical, outer), Yj = Math.Max(critical, outer), Fill = new SolidColorPaint(new SKColor(200, 50, 60, 28)) },
                new RectangularSection { Yi = warning, Yj = warning, Stroke = new SolidColorPaint(new SKColor(153, 94, 0), 1.5f) },
                new RectangularSection { Yi = critical, Yj = critical, Stroke = new SolidColorPaint(new SKColor(180, 35, 45), 1.5f) }
            };
        }

        private static LineSeries<ObservablePoint> Line(ObservablePoint[] values, string name) => new()
        { Values = values, Name = name, GeometrySize = 2, LineSmoothness = 0, Fill = null };
    }
}
