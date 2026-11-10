using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames.Tweaks;

public sealed class TweaksPlugin : OptionsFeature
{
    public override FrameworkElement CreateOptionsPage() => new TweaksPage(new WindowsUserSettings(), Path.Combine(AppPaths.DataRoot, "WindowsTweaksUndo.json"), Environment.OSVersion.Version.Build);
}
public sealed class TweaksPage : FeatureOptionsPage
{
    private readonly IUserSettings _settings;
    private readonly UserSettingsJournal _journal;
    private readonly int _build;
    private readonly Action _notify;
    private readonly StackPanel _groups = new();
    private readonly TextBlock _status = FeatureUi.Text("Changes save automatically to your Windows account. Some changes need Explorer reopened or a sign-out.", 13, FeatureUi.Muted);
    private readonly TextBox _search;
    private readonly ComboBox _category;
    private readonly Func<TweakDefinition, bool> _confirmExperimental;
    public TweaksPage(IUserSettings settings, string journalPath, int build, Action? notify = null, Func<TweakDefinition, bool>? confirmExperimental = null)
    {
        _settings = settings; _journal = new(settings, journalPath, TweakCatalog.Allowed); _build = build; _notify = notify ?? Notify;
        _confirmExperimental = confirmExperimental ?? (tweak => MessageBox.Show(tweak.Description + "\n\nEnable this compatibility override?", "Classic context menu", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        var page = FeatureUi.Page("Windows Tweaks", "Make Start, File Explorer and context menus work the way you prefer."); Content = page;
        var filters = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        filters.ColumnDefinitions.Add(new ColumnDefinition()); filters.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        var searchPanel = new StackPanel { Margin = new Thickness(0, 0, 16, 0) }; var categoryPanel = new StackPanel();
        _search = FeatureUi.Field(searchPanel, "Find a setting", "");
        _category = FeatureUi.Choice(categoryPanel, "Category", new[] { "All settings", "Start & taskbar", "File Explorer", "Context menus" }, "All settings");
        System.Windows.Automation.AutomationProperties.SetName(_search, "Find a setting");
        System.Windows.Automation.AutomationProperties.SetName(_category, "Category");
        filters.Children.Add(searchPanel); Grid.SetColumn(categoryPanel, 1); filters.Children.Add(categoryPanel); page.Children.Add(filters);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_status, System.Windows.Automation.AutomationLiveSetting.Polite);
        page.Children.Add(_status); page.Children.Add(_groups);
        page.Children.Add(FeatureUi.Text("Windows default leaves the choice to Windows. Undo restores the value from before your first change here.", 12, FeatureUi.Muted));
        _category.SelectionChanged += (_, _) => Refresh(); _search.TextChanged += (_, _) => Refresh();
        Loaded += (_, _) => Refresh();
    }
    public void Refresh() => FeatureUi.Run(_status, () =>
    {
        _journal.Changes(); // Validate recovery data before offering editable controls.
        _groups.Children.Clear();
        var matches = TweakCatalog.All.Where(t => (_category.SelectedIndex == 0 || t.Category == (string)_category.SelectedItem) && (t.Name + " " + t.Description).Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase)).GroupBy(t => t.Category).ToArray();
        foreach (var group in matches)
        {
            var heading = FeatureUi.Text(group.Key, 17); heading.FontWeight = FontWeights.SemiBold; heading.Margin = new Thickness(0, 16, 0, 10); _groups.Children.Add(heading);
            var rows = new StackPanel();
            foreach (var tweak in group) rows.Children.Add(new TweakSettingRow(tweak, _settings, _journal, _build, Saved, _confirmExperimental));
            _groups.Children.Add(new Border { Child = rows, Background = OptionsAppearance.Brush("OptionsSurface"), BorderBrush = OptionsAppearance.Brush("OptionsLine"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 14) });
        }
        if (matches.Length == 0) _groups.Children.Add(FeatureUi.Text("No matching settings. Try another search or category.", 14, FeatureUi.Muted));
    });
    private void Saved(string message)
    {
        _status.Text = message;
        try { _notify(); }
        catch { _status.Text += " Windows could not refresh automatically. Reopen Explorer or sign out."; }
    }
    private static void Notify() => SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", 2, 1000, out _);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wparam, string lparam, uint flags, uint timeout, out IntPtr result);
}
