using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Widgets;

public sealed class WidgetOptionsControl : FeatureOptionsPage
{
    private sealed record Row(string Id, string Name, string Content);
    private readonly ListView _list = new() { Height = 300, Margin = new Thickness(0, 12, 0, 12), SelectionMode = SelectionMode.Single };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    public WidgetOptionsControl()
    {
        var panel = new StackPanel { Margin = new Thickness(20) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = "Desktop Widgets", FontSize = 26, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Choose a widget from the library, then configure it using its own settings. The frames below belong to this profile; the library is shared across profiles.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray });
        var grid = new GridView(); grid.Columns.Add(new GridViewColumn { Header = "Widget", Width = 240, DisplayMemberBinding = new System.Windows.Data.Binding("Name") });
        grid.Columns.Add(new GridViewColumn { Header = "Content", Width = 320, DisplayMemberBinding = new System.Windows.Data.Binding("Content") }); _list.View = grid;
        panel.Children.Add(_list);
        var actions = new WrapPanel(); panel.Children.Add(actions);
        WidgetEditor.Button(actions, "Add widget…", () => Run(() => { WidgetFrameManager.Edit(new JObject()); Refresh(); }));
        WidgetEditor.Button(actions, "Add to library…", () => Run(() => WidgetLibraryAuthor.Show(new WidgetLibrary())));
        WidgetEditor.Button(actions, "Edit…", () => Selected(frame => { WidgetFrameManager.Edit(frame); Refresh(); }));
        WidgetEditor.Button(actions, "Reload", () => Selected(frame => WidgetFrameManager.Reload((string)frame["Id"]!)));
        WidgetEditor.Button(actions, "Delete", () => Selected(frame =>
        {
            if (MessageBox.Show("Delete this widget frame? Its browser data remains on this computer.", "Delete widget", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            BackupManager.BackupDeletedFrame(frame); Framemanager.DetachFrame((string)frame["Id"]!); Refresh();
        }));
        WidgetEditor.Button(actions, "Refresh list", Refresh);
        _list.MouseDoubleClick += (_, _) => Selected(frame => { WidgetFrameManager.Edit(frame); Refresh(); });
        panel.Children.Add(_status);
        panel.Children.Add(new TextBlock { Text = "Each widget has a separate browser session. Sign-ins stay on this computer and are not included in frame exports. Some sites require a full browser for popups, downloads or device permissions.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 20, 0, 0) });
        Loaded += (_, _) => Refresh();
    }
    public void Refresh() => Run(() =>
    {
        string? selected = (_list.SelectedItem as Row)?.Id;
        _list.ItemsSource = WidgetFrameManager.Frames().Select(f => new Row((string?)f["Id"] ?? "", (string?)f["Title"] ?? "Web Widget", Describe(f))).ToArray();
        _list.SelectedItem = _list.Items.Cast<Row>().FirstOrDefault(r => r.Id == selected);
        _status.Text = _list.Items.Count == 0 ? "No widgets yet. Choose Add widget to get started." : "";
    });
    private static string Describe(JObject frame)
    {
        try
        {
            var settings = WidgetSettings.Read(frame);
            if (settings.Source == WidgetSource.Library) return settings.Definition?.Name ?? "Missing widget";
            return settings.Source == WidgetSource.Html ? "HTML / JavaScript" : string.IsNullOrWhiteSpace(settings.Address) ? "Not configured" : settings.Address;
        }
        catch { return "Settings need repair"; }
    }
    private void Selected(Action<JObject> action) => Run(() =>
    {
        if (_list.SelectedItem is not Row row) { _status.Text = "Choose a widget first."; return; }
        var frame = WidgetFrameManager.Frames().SingleOrDefault(f => (string?)f["Id"] == row.Id);
        if (frame == null) { Refresh(); return; }
        action(frame);
    });
    private void Run(Action action)
    {
        try { action(); }
        catch { _status.Text = "The widget action could not be completed. Refresh the list and try again."; }
    }
}
