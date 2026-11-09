using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Widgets;

public sealed class WidgetEditor : Grid, IDisposable
{
    public TextBox WidgetName { get; } = new() { MaxLength = 200 };
    public ListBox Library { get; } = new() { BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
    public TextBox Zoom { get; } = new() { Width = 64, HorizontalAlignment = HorizontalAlignment.Left };
    public TextBox Refresh { get; } = new() { Width = 64, HorizontalAlignment = HorizontalAlignment.Left };
    public TextBlock Error { get; } = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };
    public Task Ready { get; private set; } = Task.CompletedTask;
    private readonly WidgetSettings _original;
    private readonly Action<string, WidgetSettings> _save;
    private readonly Func<IWidgetOptionsBrowser> _createOptions;
    private readonly ContentControl _options = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly Button _saveButton = new() { Content = "Save", Padding = new Thickness(18, 7, 18, 7), IsEnabled = false };
    private readonly TextBox _search = new() { Margin = new Thickness(0, 4, 8, 8) };
    private readonly ComboBox _category = new() { Margin = new Thickness(0, 0, 8, 8) };
    private readonly TextBlock _description = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 12) };
    private List<WidgetDefinition> _definitions;
    private WidgetDefinition? _selected;
    private IWidgetOptionsBrowser? _browser;
    private bool _ready, _disposed, _saving;
    private int _generation;

    public WidgetEditor(JObject frame, Action<string, WidgetSettings> save, Action cancel,
        IReadOnlyList<WidgetDefinition>? library = null, Func<IWidgetOptionsBrowser>? createOptions = null)
    {
        OptionsAppearance.Apply(this);
        Margin = new Thickness(20); Background = Brushes.White; _save = save; _createOptions = createOptions ?? (() => new WidgetOptionsBrowser());
        System.Windows.Documents.TextElement.SetFontSize(this, 14);
        ScrollViewer.SetHorizontalScrollBarVisibility(Library, ScrollBarVisibility.Disabled);
        System.Windows.Automation.AutomationProperties.SetName(_search, "Search widgets");
        System.Windows.Automation.AutomationProperties.SetName(_category, "Widget category");
        try { _original = WidgetSettings.Read(frame); }
        catch { _original = new(); Error.Text = "The saved settings could not be read. Choose a widget to replace them."; }
        _definitions = (library ?? new WidgetLibrary().Load()).Select(w => w.Copy()).ToList();
        WidgetDefinition? existing = frame["Widget"] != null && (_original.Definition != null || !string.IsNullOrWhiteSpace(_original.Html) || !string.IsNullOrWhiteSpace(_original.Address)) ? WidgetLibrary.FromLegacy(_original) : null;
        if (existing != null) { _definitions.RemoveAll(w => w.Id == existing.Id); _definitions.Insert(0, existing); }
        RowDefinitions.Add(new() { Height = GridLength.Auto }); RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); RowDefinitions.Add(new() { Height = GridLength.Auto });
        var heading = new StackPanel(); heading.Children.Add(new TextBlock { Text = "Choose a widget", FontSize = 24 });
        Label(heading, "Frame name"); WidgetName.Text = (string?)frame["Title"] ?? ""; heading.Children.Add(WidgetName); Children.Add(heading);
        var body = new Grid { Margin = new Thickness(0, 16, 0, 10) };
        body.ColumnDefinitions.Add(new() { Width = new GridLength(230) }); body.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); SetRow(body, 1); Children.Add(body);
        var chooser = new DockPanel(); var search = new StackPanel(); Label(search, "Widget library"); search.Children.Add(_search); search.Children.Add(_category);
        DockPanel.SetDock(search, Dock.Top); chooser.Children.Add(search);
        var add = new StackPanel(); Button(add, "Add to library…", () => { if (WidgetLibraryAuthor.Show(new WidgetLibrary(), _selected)) ReloadLibrary(); });
        DockPanel.SetDock(add, Dock.Bottom); chooser.Children.Add(add); chooser.Children.Add(Library); body.Children.Add(chooser);
        var details = new DockPanel { Margin = new Thickness(14, 0, 0, 0) }; SetColumn(details, 1); body.Children.Add(details);
        DockPanel.SetDock(_description, Dock.Top); details.Children.Add(_description);
        var advanced = new StackPanel(); Label(advanced, "Zoom (%) — 25 to 300"); Zoom.Text = _original.ZoomPercent.ToString(); advanced.Children.Add(Zoom);
        Label(advanced, "Reload interval (seconds) — 0 for off, or 10 to 3600"); Refresh.Text = _original.RefreshSeconds.ToString(); advanced.Children.Add(Refresh);
        var display = new Expander { Header = "Frame display settings", Content = advanced, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(display, Dock.Bottom); details.Children.Add(display); details.Children.Add(_options);
        var footer = new StackPanel(); footer.Children.Add(Error); var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        actions.Children.Add(_saveButton); Button(actions, "Cancel", cancel); footer.Children.Add(actions); SetRow(footer, 2); Children.Add(footer);
        _saveButton.Click += async (_, _) => await SaveAsync();
        _search.TextChanged += (_, _) => Filter(); _category.SelectionChanged += (_, _) => Filter();
        Library.SelectionChanged += (_, _) =>
        {
            if (Library.SelectedItem is ListBoxItem { Tag: WidgetDefinition definition })
                Ready = SelectAsync(definition, existing?.Id == definition.Id ? (_original.Source == WidgetSource.Library ? _original.Options : existing.Defaults) : definition.Defaults);
        };
        SetCategories(); Filter();
        if (Library.Items.Count > 0) Library.SelectedIndex = 0;
        Unloaded += (_, _) => Dispose();
    }

    private void SetCategories()
    {
        _category.ItemsSource = new[] { "All categories" }.Concat(_definitions.Select(w => w.Category).Distinct().Order()).ToArray(); _category.SelectedIndex = 0;
    }
    private void Filter()
    {
        string? selected = _selected?.Id;
        Library.Items.Clear();
        foreach (var definition in _definitions.Where(w => (_category.SelectedIndex <= 0 || w.Category == (string?)_category.SelectedItem) &&
            (w.Name + " " + w.Description).Contains(_search.Text, StringComparison.OrdinalIgnoreCase)))
        {
            var card = new StackPanel { Margin = new Thickness(8, 10, 8, 10) };
            card.Children.Add(new TextBlock { Text = definition.Name, FontWeight = FontWeights.SemiBold, FontSize = 16 });
            card.Children.Add(new TextBlock { Text = definition.Description, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 5, 0, 0) });
            var item = new ListBoxItem { Content = card, Tag = definition }; Library.Items.Add(item);
            if (definition.Id == selected) Library.SelectedItem = item;
        }
    }
    private void ReloadLibrary()
    {
        var selected = _selected; _definitions = new WidgetLibrary().Load().ToList();
        if (selected != null && _definitions.All(w => w.Id != selected.Id)) _definitions.Insert(0, selected);
        SetCategories(); Filter();
    }
    public async Task SelectAsync(WidgetDefinition definition, JObject values)
    {
        if (_disposed || _selected?.Id == definition.Id && _browser != null) return;
        int generation = ++_generation; _ready = false; _saveButton.IsEnabled = false;
        string? previousName = _selected?.Name;
        _browser?.Dispose(); _browser = null; _options.Content = null; _selected = definition.Copy(); _description.Text = definition.Description;
        if (string.IsNullOrWhiteSpace(WidgetName.Text) || WidgetName.Text == "Web Widget" || WidgetName.Text == previousName) WidgetName.Text = definition.Name;
        Error.Text = "Loading widget settings…";
        try
        {
            definition.Validate(); var browser = _createOptions(); _browser = browser; _options.Content = browser.View;
            await browser.LoadAsync(definition.Copy(), (JObject)values.DeepClone());
            if (_disposed || generation != _generation) return;
            _ready = true; _saveButton.IsEnabled = true; Error.Text = "";
        }
        catch (Exception ex)
        {
            if (_disposed || generation != _generation) return;
            _browser?.Dispose(); _browser = null; _options.Content = null;
            Error.Text = ex is ArgumentException or InvalidOperationException ? ex.Message : "The widget settings page could not load. Check that WebView2 Runtime is installed, then reopen this window.";
        }
    }
    public async Task SaveAsync()
    {
        if (_disposed || _saving || !_ready || _browser == null || _selected == null) return;
        _saving = true; _saveButton.IsEnabled = false; int generation = _generation;
        try
        {
            if (!int.TryParse(Zoom.Text, out int zoom)) throw new ArgumentException("Enter a whole number for zoom.");
            if (!int.TryParse(Refresh.Text, out int refresh)) throw new ArgumentException("Enter a whole number for refresh seconds.");
            var options = await _browser.ReadAsync();
            if (_disposed || generation != _generation) return;
            var settings = _original.Copy(); settings.Source = WidgetSource.Library; settings.Definition = _selected.Copy(); settings.Options = (JObject)options.DeepClone();
            settings.Address = ""; settings.Html = ""; settings.ZoomPercent = zoom; settings.RefreshSeconds = refresh; settings.ShowToolbar = false;
            settings.Apply(new JObject(), WidgetName.Text); _save(WidgetName.Text.Trim(), settings); Error.Text = "";
        }
        catch (Exception ex) { if (!_disposed && generation == _generation) Error.Text = ex is ArgumentException or InvalidOperationException ? ex.Message : "The widget could not be saved. Please try again."; }
        finally { _saving = false; if (!_disposed) _saveButton.IsEnabled = _ready; }
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _generation++; _browser?.Dispose(); _browser = null; _options.Content = null;
    }
    internal static void Label(Panel panel, string text) => panel.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0, 12, 0, 5), TextWrapping = TextWrapping.Wrap });
    internal static void Button(Panel panel, string label, Action action)
    {
        var button = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(6, 3, 8, 3), HorizontalAlignment = HorizontalAlignment.Left };
        if (label == "Add widget…") OptionsAppearance.Primary(button);
        button.Click += (_, _) => action(); panel.Children.Add(button);
    }
}
