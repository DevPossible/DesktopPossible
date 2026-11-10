using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Desktop_Frames.Tweaks;

/// <summary>One live setting, with native selection semantics and durable per-setting undo.</summary>
internal sealed class TweakSettingRow : Grid
{
    private readonly TweakDefinition _tweak;
    private readonly IUserSettings _settings;
    private readonly UserSettingsJournal _journal;
    private readonly Action<string> _saved;
    private readonly Func<TweakDefinition, bool> _confirmExperimental;
    private readonly bool _supported;
    private readonly ComboBox _choice = new() { MinHeight = 36, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly WrapPanel _actions = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock _message = FeatureUi.Text("", 12, FeatureUi.Muted);
    private bool _refreshing;

    public TweakSettingRow(TweakDefinition tweak, IUserSettings settings, UserSettingsJournal journal, int build, Action<string> saved, Func<TweakDefinition, bool> confirmExperimental)
    {
        _tweak = tweak; _settings = settings; _journal = journal; _saved = saved; _confirmExperimental = confirmExperimental; _supported = TweakCatalog.Supported(tweak, build);
        Margin = new Thickness(16, 12, 16, 0);
        ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(206) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var description = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
        var name = FeatureUi.Text(tweak.Name, 14); name.FontWeight = FontWeights.SemiBold; name.Margin = new Thickness(0, 0, 0, 4); description.Children.Add(name);
        description.Children.Add(FeatureUi.Text(tweak.Description, 12, FeatureUi.Muted));
        _message.Visibility = Visibility.Collapsed; AutomationProperties.SetLiveSetting(_message, AutomationLiveSetting.Polite); description.Children.Add(_message); Children.Add(description);
        var controls = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; controls.Children.Add(_choice); controls.Children.Add(_actions); SetColumn(controls, 1); Children.Add(controls);
        _choice.Tag = tweak.Id; AutomationProperties.SetName(_choice, tweak.Name); AutomationProperties.SetHelpText(_choice, tweak.Description);
        AutomationProperties.SetAutomationId(_choice, "Tweak_" + tweak.Id);
        var undo = FeatureUi.Button(_actions, "Undo", Undo); undo.Padding = new Thickness(10, 4, 10, 4); undo.MinHeight = 28; undo.ToolTip = "Restore the value from before your first change";
        AutomationProperties.SetName(undo, "Undo " + tweak.Name);
        var more = FeatureUi.Button(_actions, "⋯", () => { }); more.MinHeight = 28; more.Padding = new Thickness(10, 4, 10, 4); more.ToolTip = "More options";
        AutomationProperties.SetName(more, "More options for " + tweak.Name);
        var menu = new ContextMenu(); var forget = new MenuItem { Header = "Forget undo history" }; menu.Items.Add(forget); more.ContextMenu = menu;
        more.Click += (_, _) => { menu.PlacementTarget = more; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.IsOpen = true; };
        forget.Click += (_, _) =>
        {
            if (MessageBox.Show("Keep the current Windows value and discard this setting's undo record?", "Forget undo", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            Run(() => { _journal.Forget(tweak.Setting); _message.Text = "Undo history cleared. Your Windows setting is unchanged."; });
        };
        var divider = new Border { Height = 1, Background = OptionsAppearance.Brush("OptionsLine"), Margin = new Thickness(0, 12, 0, 0) }; SetRow(divider, 2); SetColumnSpan(divider, 2); Children.Add(divider);
        SizeChanged += (_, _) =>
        {
            bool narrow = ActualWidth < 530;
            SetColumnSpan(description, narrow ? 2 : 1); description.Margin = new Thickness(0, 0, narrow ? 0 : 24, 0);
            SetRow(controls, narrow ? 1 : 0); SetColumn(controls, narrow ? 0 : 1); SetColumnSpan(controls, narrow ? 2 : 1);
            controls.Width = narrow ? 206 : double.NaN; controls.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        };
        Reload();
        _choice.SelectionChanged += (_, _) =>
        {
            if (_refreshing || !_supported || _choice.SelectedItem is not ComboBoxItem { Tag: UserSettingValue value, IsEnabled: true }) return;
            Run(() =>
            {
                if (_settings.Read(tweak.Setting) == value) return;
                if (tweak.Experimental && value.Exists && !_confirmExperimental(tweak)) return;
                _journal.Apply(tweak.Setting, value); _saved(tweak.Name + " saved. Use Undo to restore its previous value.");
            });
        };
    }

    private void Undo() => Run(() => { if (_journal.Undo(_tweak.Setting)) _saved(_tweak.Name + " restored."); });

    private void Run(Action action)
    {
        _message.Text = "";
        FeatureUi.Run(_message, action);
        Reload();
    }

    private void Reload()
    {
        _refreshing = true;
        try
        {
            _choice.Items.Clear();
            var current = _settings.Read(_tweak.Setting);
            var fallback = new ComboBoxItem { Content = "Windows default", Tag = current.Exists ? new UserSettingValue(false, Microsoft.Win32.RegistryValueKind.String, "") : current };
            _choice.Items.Add(fallback);
            if (!current.Exists) _choice.SelectedItem = fallback;
            foreach (var option in _tweak.Choices)
            {
                var item = new ComboBoxItem { Content = option.Label, Tag = option.Value }; _choice.Items.Add(item);
                if (option.Value == current) _choice.SelectedItem = item;
            }
            if (_choice.SelectedItem == null)
            {
                var custom = new ComboBoxItem { Content = "Custom Windows value", Tag = current, IsEnabled = false }; _choice.Items.Insert(0, custom); _choice.SelectedItem = custom;
            }
            _choice.IsEnabled = _supported;
            _actions.Visibility = _journal.Changes().Any(c => c.Setting == _tweak.Setting) ? Visibility.Visible : Visibility.Collapsed;
            _actions.IsEnabled = _supported;
            if (!_supported) _message.Text = "Not available on this Windows version.";
        }
        catch
        {
            _choice.IsEnabled = false; _actions.Visibility = Visibility.Collapsed;
            _message.Text = "This setting could not be read. Reopen this page to try again.";
        }
        finally { _refreshing = false; _message.Visibility = _message.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible; }
    }
}
