using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Desktop_Frames.Themes;

public sealed class ThemesPage : FeatureOptionsPage
{
    private readonly ThemeEngine _engine;
    private readonly ThemeLibrary _library;
    private readonly WrapPanel _gallery = new();
    private readonly TextBlock _status = FeatureUi.Text("", 13, FeatureUi.Muted);
    private readonly TextBox _search;
    private readonly ComboBox _filter;
    private bool _busy;
    public ThemesPage(ThemeEngine engine, ThemeLibrary library, string? error = null)
    {
        _engine = engine; _library = library;
        var page = FeatureUi.Page("Themes & Backgrounds", "Shape your desktop, from a single background to a complete Windows appearance."); Content = page;
        var header = new StackPanel(); var actions = new WrapPanel(); header.Children.Add(actions);
        FeatureUi.Button(actions, "+ Create theme", () => Edit(new ThemeDefinition()), true);
        FeatureUi.Button(actions, "Import…", () => FeatureUi.Run(_status, () =>
        {
            var dialog = new OpenFileDialog { Filter = "Themes|*.theme.json;*.theme|DesktopPossible theme|*.theme.json|Windows theme|*.theme" };
            if (dialog.ShowDialog() == true) { var theme = _library.Import(dialog.FileName); Refresh(); Edit(theme); }
        }));
        FeatureUi.Button(actions, "Stop live background", () => FeatureUi.Run(_status, _engine.StopBackground));
        FeatureUi.Button(actions, "Restore Windows appearance", () => FeatureUi.Run(_status, () =>
        {
            if (MessageBox.Show("Restore the saved background, fonts, sounds, cursors and colors from before your first theme change?", "Restore Windows appearance", MessageBoxButton.YesNo) == MessageBoxResult.Yes) _engine.Restore();
        }));
        var advanced = new StackPanel();
        var resume = FeatureUi.Toggle(advanced, "Resume my live background when DesktopPossible starts", false);
        try { resume.IsChecked = engine.Preferences().ResumeBackground; } catch { _status.Text = "Saved preferences could not be read. Existing data is preserved."; }
        resume.Click += (_, _) => FeatureUi.Run(_status, () => engine.SetResume(resume.IsChecked == true));
        advanced.Children.Add(FeatureUi.Text("Windows keeps static appearance changes after exit. Video and web backgrounds can resume automatically; Windows app backgrounds always require launch confirmation.", 12, FeatureUi.Muted));
        header.Children.Add(new Expander { Header = "Startup & background behavior", Content = advanced, Margin = new Thickness(0, 8, 0, 0) });
        page.Children.Add(FeatureUi.Card("Your desktop", "Apply a whole theme or use just its background. Restore is available after your first change.", header));
        page.Children.Add(_status); if (error != null) _status.Text = error;
        var filters = new Grid(); filters.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) }); filters.ColumnDefinitions.Add(new ColumnDefinition());
        var searchPanel = new StackPanel { Margin = new Thickness(0, 0, 16, 0) }; var filterPanel = new StackPanel(); Grid.SetColumn(filterPanel, 1); filters.Children.Add(searchPanel); filters.Children.Add(filterPanel); page.Children.Add(filters);
        _search = FeatureUi.Field(searchPanel, "Search your library", ""); _filter = FeatureUi.Choice(filterPanel, "Show", new[] { "All themes", "Background only", "Full themes" }, "All themes");
        _search.TextChanged += (_, _) => Refresh(); _filter.SelectionChanged += (_, _) => Refresh(); page.Children.Add(_gallery);
        Loaded += (_, _) => { _engine.Changed -= EngineChanged; _engine.Changed += EngineChanged; Refresh(); }; Unloaded += (_, _) => _engine.Changed -= EngineChanged;
    }
    private void EngineChanged() => _status.Text = _engine.Status;
    private void Edit(ThemeDefinition theme) => FeatureUi.Run(_status, () =>
    {
        var editor = new ThemeEditor(theme, _engine.Monitors(), value => { _library.Save(value); Refresh(); });
        var window = FeatureUi.Dialog("Theme studio", editor, 1050, 820); editor.Close = window.Close; window.Closed += (_, _) => editor.Dispose(); window.ShowDialog();
    });
    public void Refresh() => FeatureUi.Run(_status, () =>
    {
        _gallery.Children.Clear(); var errors = new System.Collections.Generic.List<string>(); var themes = _library.Read(errors);
        if (errors.Count > 0) _status.Text = string.Join("\n", errors);
        foreach (var theme in themes.Where(t => (t.Name + t.Description).Contains(_search.Text, StringComparison.OrdinalIgnoreCase) && (_filter.SelectedIndex == 0 || t.BackgroundOnly == (_filter.SelectedIndex == 1)))) AddCard(theme, false);
        if (themes.Count == 0)
        {
            _gallery.Children.Add(FeatureUi.Text("Start with a sample, or create your own theme. Samples are saved only when you choose Save theme.", 14, FeatureUi.Muted));
            foreach (var theme in ThemeLibrary.Samples()) AddCard(theme, true);
        }
    });
    private void AddCard(ThemeDefinition theme, bool sample)
    {
        var body = new StackPanel(); body.Children.Add(new ThemePreview(theme));
        body.Children.Add(FeatureUi.Text(theme.Description, 13, FeatureUi.Muted));
        body.Children.Add(FeatureUi.Text(theme.BackgroundOnly ? "BACKGROUND ONLY" : "BACKGROUND + " + string.Join(" · ", new[] { theme.ApplyColors ? "COLORS" : null, theme.ApplySounds ? "SOUNDS" : null, theme.ApplyCursors ? "CURSORS" : null, theme.ApplyFonts ? "FONTS" : null }.Where(x => x != null)), 11, FeatureUi.Muted));
        var buttons = new WrapPanel(); body.Children.Add(buttons);
        FeatureUi.Button(buttons, sample ? "Customize sample" : "Edit", () => Edit(theme));
        if (!sample)
        {
            FeatureUi.Button(buttons, "Apply theme", () => Apply(theme, false), true); FeatureUi.Button(buttons, "Background only", () => Apply(theme, true));
            FeatureUi.Button(buttons, "Duplicate", () => { var copy = theme.Copy(); copy.Id = Guid.NewGuid().ToString("N"); copy.Name += " copy"; Edit(copy); });
            FeatureUi.Button(buttons, "Export…", () => FeatureUi.Run(_status, () =>
            {
                var dialog = new SaveFileDialog { Filter = "DesktopPossible theme|*.theme.json", FileName = "My theme.theme.json" }; if (dialog.ShowDialog() == true) ThemeLibrary.Export(theme, dialog.FileName);
            }));
            FeatureUi.Button(buttons, "Delete", () => FeatureUi.Run(_status, () =>
            {
                if (MessageBox.Show("Remove this theme from the library? Its source files and current Windows appearance are kept.", "Delete theme", MessageBoxButton.YesNo) == MessageBoxResult.Yes) { _library.Delete(theme); Refresh(); }
            }));
        }
        var card = FeatureUi.Card(theme.Name, sample ? "STARTER THEME" : "", body); card.Width = 340; card.Margin = new Thickness(0, 8, 14, 8); _gallery.Children.Add(card);
    }
    private async void Apply(ThemeDefinition theme, bool backgroundOnly)
    {
        if (_busy) return; _busy = true; IsEnabled = false; _status.Text = "Applying theme…";
        try
        {
            await _engine.Apply(theme, backgroundOnly, background => MessageBox.Show("Run this app as your desktop background?\n\n" + background.Source + "\n" + background.Arguments + "\n\nIt runs with your Windows account permissions and will close when you stop the background.", "Launch background app", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
            _status.Text = _engine.Status;
        }
        catch (Exception ex) { _status.Text = ex is ArgumentException or InvalidOperationException ? ex.Message : "The theme could not be applied. Check that its files are available; use Restore Windows appearance if needed."; }
        finally { _busy = false; IsEnabled = true; }
    }
}
