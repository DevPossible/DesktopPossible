using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames;

public sealed class PluginsSetupControl : StackPanel
{
    public PluginsSetupControl() : this(PluginManager.Features, PluginManager.SetEnabled, PluginManager.Error) { }
    public PluginsSetupControl(System.Collections.Generic.IReadOnlyList<FeatureState> features, Action<string, bool> change, string? error = null)
    {
        OptionsAppearance.Apply(this); Margin = new Thickness(28);
        Children.Add(new TextBlock { Text = "Plugins/Features", FontSize = 30, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        Children.Add(Help("Enable a feature to load it now and add its page to Options. Disabling takes effect after restarting DesktopPossible; the loaded feature keeps running until then. Its settings and frames are preserved."));
        if (error != null) Children.Add(Help(error));
        if (features.Count == 0 && error == null) Children.Add(Help("No plugins are installed. Feature packages belong in the Plugins folder beside DesktopPossible.exe."));
        foreach (var state in features)
        {
            var panel = new StackPanel();
            var enabled = new CheckBox { Content = state.Package.Manifest.Name, IsChecked = state.Enabled, FontWeight = FontWeights.SemiBold, FontSize = 15 };
            OptionsAppearance.Switch(enabled); enabled.Padding = new Thickness(0, 0, 0, 10);
            var status = Help(state.Status);
            panel.Children.Add(enabled); panel.Children.Add(Help(state.Package.Manifest.Description)); panel.Children.Add(status);
            enabled.Click += (_, _) =>
            {
                try { change(state.Package.Manifest.Id, enabled.IsChecked == true); status.Text = state.Status; }
                catch (Exception ex) { status.Text = "Unable to save feature preference: " + ex.GetType().Name; }
                finally { enabled.IsChecked = state.Enabled; }
            };
            Children.Add(new Border { Child = panel, Background = Brushes.White, BorderBrush = OptionsAppearance.Brush("OptionsLine"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(18), Margin = new Thickness(0, 12, 0, 0) });
        }
    }
    private static TextBlock Help(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 6) };
}
