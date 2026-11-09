using System;
using System.Diagnostics;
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
    private readonly StackPanel _cards = new();
    private readonly TextBlock _status = FeatureUi.Text("Changes apply to your Windows account. Each change has its own restore action.", 13, FeatureUi.Muted);
    private readonly TextBox _search;
    private readonly ComboBox _category;
    public TweaksPage(IUserSettings settings, string journalPath, int build, Action? notify = null)
    {
        _settings = settings; _journal = new(settings, journalPath, TweakCatalog.Allowed); _build = build; _notify = notify ?? Notify;
        var page = FeatureUi.Page("Windows Tweaks", "A guided view of useful Windows settings, with current values and a way back."); Content = page;
        var controls = new StackPanel();
        _category = FeatureUi.Choice(controls, "Category", new[] { "All settings", "Start & taskbar", "File Explorer", "Context menus" }, "All settings");
        _search = FeatureUi.Field(controls, "Find a setting", ""); page.Children.Add(FeatureUi.Card("Explore settings", $"Windows build {build} · Some changes appear after reopening Explorer or signing out.", controls));
        page.Children.Add(_status); page.Children.Add(_cards);
        _category.SelectionChanged += (_, _) => Refresh(); _search.TextChanged += (_, _) => Refresh();
        Loaded += (_, _) => Refresh();
    }
    public void Refresh() => FeatureUi.Run(_status, () =>
    {
        var changes = _journal.Changes(); _cards.Children.Clear();
        foreach (var tweak in TweakCatalog.All.Where(t => (_category.SelectedIndex == 0 || t.Category == (string)_category.SelectedItem) && (t.Name + t.Description).Contains(_search.Text, StringComparison.OrdinalIgnoreCase)))
        {
            var body = new StackPanel(); bool supported = TweakCatalog.Supported(tweak, _build);
            body.Children.Add(FeatureUi.Text("Current: " + TweakCatalog.Describe(tweak, _settings.Read(tweak.Setting)), 14));
            var choice = FeatureUi.Choice(body, "Change to", tweak.Choices, tweak.Choices[0]); choice.IsEnabled = supported;
            var actions = new WrapPanel(); body.Children.Add(actions);
            var apply = FeatureUi.Button(actions, "Apply", () => FeatureUi.Run(_status, () =>
            {
                if (tweak.Experimental && MessageBox.Show(tweak.Description + "\n\nApply this compatibility override?", "Classic context menu", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                _journal.Apply(tweak.Setting, ((TweakChoice)choice.SelectedItem).Value); _notify(); _status.Text = "Applied. Reopen Explorer or sign out if Windows has not refreshed yet."; Refresh();
            }), true); apply.IsEnabled = supported;
            if (changes.Any(c => c.Setting == tweak.Setting))
            {
                FeatureUi.Button(actions, "Restore previous", () => FeatureUi.Run(_status, () => { _journal.Undo(tweak.Setting); _notify(); _status.Text = "Previous value restored."; Refresh(); }));
                FeatureUi.Button(actions, "Forget undo", () => FeatureUi.Run(_status, () =>
                {
                    if (MessageBox.Show("Keep the current Windows value and discard this setting's undo record?", "Forget undo", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    _journal.Forget(tweak.Setting); Refresh();
                }));
            }
            if (!supported) body.Children.Add(FeatureUi.Text("Not available on this Windows version.", 13, FeatureUi.Muted));
            _cards.Children.Add(FeatureUi.Card(tweak.Name + (tweak.Experimental ? " · Experimental" : ""), tweak.Description, body));
        }
    });
    private static void Notify() => SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", 2, 1000, out _);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wparam, string lparam, uint flags, uint timeout, out IntPtr result);
}
