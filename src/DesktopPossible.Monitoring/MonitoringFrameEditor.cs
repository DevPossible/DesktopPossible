using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using static Desktop_Frames.HardwareMonitoringFormManager;

namespace Desktop_Frames
{
    internal sealed class MonitoringFrameEditor : StackPanel
    {
        public MonitoringFrameEditor(MonitoringFrameDraft draft, IReadOnlyList<HardwareMonitorDefinition> monitors, Action<MonitoringFrameDraft> save)
        {
            Children.Add(Help("Choose how this frame presents your shared monitors. Changes take effect when you save the frame."));
            var title = TextField(this, "Frame name", draft.Title);
            var layout = Choice(this, "Layout", Enum.GetValues<MonitoringLayout>(), draft.Layout);
            var layoutHelp = Help(""); Children.Add(layoutHelp);
            void DescribeLayout() => layoutHelp.Text = layout.SelectedItem switch
            {
                MonitoringLayout.Horizontal => "Displays form one horizontal row. Scroll sideways when they do not fit.",
                MonitoringLayout.Grid => "Displays form a grid with two equal-width columns.",
                _ => "Cards wrap onto the next row as the frame gets narrower."
            };
            layout.SelectionChanged += (_, _) => DescribeLayout(); DescribeLayout();
            Children.Add(Heading("Displays"));
            Children.Add(Help("Choose a monitor and visualization in each row. Double-click a cell to edit it. Scale limits apply to bars and gauges, in the monitor's units."));
            var choices = monitors.Select(m => new DisplayChoice(m.Id, m.Name + " (" + m.Sensor.Unit + ")")).ToList();
            choices.AddRange(draft.Placements.Select(p => p.MonitorId).Except(monitors.Select(m => m.Id)).Distinct()
                .Select(id => new DisplayChoice(id, "Missing monitor — choose a replacement")));
            var rows = new ObservableCollection<MonitorPlacement>(draft.Placements);
            var grid = new DataGrid
            {
                ItemsSource = rows, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
                HeadersVisibility = DataGridHeadersVisibility.Column, RowHeaderWidth = 0, Height = 245,
                CanUserSortColumns = false, CanUserReorderColumns = false, CanUserResizeRows = false,
                MinRowHeight = 30, Background = Brushes.White
            };
            grid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = "Shared monitor", ItemsSource = choices, DisplayMemberPath = "Name", SelectedValuePath = "Id",
                SelectedValueBinding = new Binding("MonitorId"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 180
            });
            grid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = "Display", ItemsSource = Enum.GetValues<MonitorVisualization>(), SelectedItemBinding = new Binding("Visualization"), Width = 95
            });
            foreach (string property in new[] { "Minimum", "Maximum" })
                grid.Columns.Add(new DataGridTextColumn
                {
                    Header = property == "Minimum" ? "Min" : "Max", Width = 60,
                    Binding = new Binding(property) { ValidatesOnExceptions = true, NotifyOnValidationError = true }
                });
            grid.Columns.Add(new DataGridCheckBoxColumn
            {
                Header = new TextBlock { Text = "Show health\nstatus and ranges", ToolTip = "Optional color, status and range guidance for this display only. Off by default." },
                ElementStyle = new Style(typeof(CheckBox)) { Setters = {
                    new Setter(UIElement.IsHitTestVisibleProperty, true), new Setter(UIElement.FocusableProperty, true),
                    new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center),
                    new Setter(System.Windows.Automation.AutomationProperties.NameProperty, "Show health status and ranges") } },
                Binding = new Binding(nameof(MonitorPlacement.ShowHealth)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 125
            });
            Children.Add(grid);
            bool Commit() => grid.CommitEdit(DataGridEditingUnit.Cell, true) && grid.CommitEdit(DataGridEditingUnit.Row, true);
            var buttons = new WrapPanel(); Children.Add(buttons);
            AddButton(buttons, "Add display", () =>
            {
                if (!Commit()) return;
                if (monitors.Count == 0) throw new ArgumentException("Add a shared monitor on the Monitors tab first.");
                var placement = new MonitorPlacement { MonitorId = monitors[0].Id };
                rows.Add(placement); grid.SelectedItem = placement; grid.ScrollIntoView(placement);
            });
            AddButton(buttons, "Remove display", () =>
            {
                var selected = grid.SelectedItem as MonitorPlacement;
                grid.CancelEdit(DataGridEditingUnit.Cell); grid.CancelEdit(DataGridEditingUnit.Row);
                if (selected != null) rows.Remove(selected);
            });
            void Move(int offset)
            {
                if (!Commit() || grid.SelectedItem is not MonitorPlacement selected) return;
                int index = rows.IndexOf(selected), target = index + offset;
                if (target < 0 || target >= rows.Count) return;
                rows.Move(index, target); grid.SelectedItem = selected; grid.ScrollIntoView(selected);
            }
            AddButton(buttons, "Move up", () => Move(-1)); AddButton(buttons, "Move down", () => Move(1));
            AddButton(buttons, "Edit shared ranges…", () =>
            {
                if (Commit() && grid.SelectedItem is MonitorPlacement selected) HardwareMonitoringFormManager.EditMonitor(selected.MonitorId);
            });
            Children.Add(Help("Show health status and ranges is off by default and affects only that display. Range settings are shared by the monitor; edit them under Ranges & status. Alert rules and notifications are separate."));
            Children.Add(Help(monitors.Count == 0 ? "No shared monitors yet. Add one on the Monitors tab, then reopen this editor." : "You can show the same monitor more than once with different visualizations. Removing a display keeps its shared monitor and alerts."));
            var error = Help(""); error.Foreground = Brushes.Firebrick; Children.Add(error);
            AddButton(this, "Save frame", () =>
            {
                try
                {
                    if (!Commit()) throw new ArgumentException("Correct the highlighted scale value before saving.");
                    draft.Title = title.Text; draft.Layout = (MonitoringLayout)layout.SelectedItem;
                    draft.Placements.Clear(); draft.Placements.AddRange(rows);
                    // Validate without touching live data. The callback checks that the frame still exists.
                    draft.ApplyTo(new Newtonsoft.Json.Linq.JObject { ["Id"] = draft.Id, ["ItemsType"] = MonitoringFrameManager.Type });
                    save(draft); error.Text = "";
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { error.Text = ex.Message; }
            });
        }

        private sealed record DisplayChoice(string Id, string Name);
    }
}
