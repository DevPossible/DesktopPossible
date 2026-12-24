using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Desktop_Frames;

/// <summary>Scoped presentation resources: never changes desktop frame styling.</summary>
public static class OptionsAppearance
{
    [ThreadStatic] private static ResourceDictionary? _resources;
    public static ResourceDictionary Resources => _resources ??= new ResourceDictionary
    { Source = new Uri("/DesktopPossible;component/OptionsTheme.xaml", UriKind.Relative) };
    public static Brush Brush(string name) => (Brush)Resources[name];
    public static void Apply(FrameworkElement element)
    {
        if (!element.Resources.MergedDictionaries.Contains(Resources)) element.Resources.MergedDictionaries.Add(Resources);
        System.Windows.Documents.TextElement.SetFontFamily(element, new FontFamily("Segoe UI Variable Text, Segoe UI"));
        System.Windows.Documents.TextElement.SetForeground(element, Brush("OptionsInk"));
        System.Windows.Documents.TextElement.SetFontSize(element, 13);
        element.UseLayoutRounding = true;
    }
    public static void Switch(CheckBox control)
    {
        control.Style = (Style)Resources["OptionsSwitch"];
        if (control.Content is string text)
        {
            System.Windows.Automation.AutomationProperties.SetName(control, text);
            control.Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        }
    }
    public static void Primary(Button control)
    {
        control.Style = (Style)Resources["OptionsPrimaryButton"];
    }

    public static Window CreateOptionsWindow(FrameworkElement? updateLink = null)
    {
        var work = SystemParameters.WorkArea;
        var window = new Window
        {
            Title = "DesktopPossible Options",
            Width = Math.Min(1080, work.Width - 40),
            Height = Math.Min(820, work.Height - 40),
            MinWidth = Math.Min(760, work.Width - 40),
            MinHeight = Math.Min(520, work.Height - 40),
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.CanResize,
            WindowStyle = WindowStyle.None,
            Background = Brush("OptionsCanvas"),
            Icon = DialogIconCache.AppIcon
        };
        Apply(window);
        System.Windows.Shell.WindowChrome.SetWindowChrome(window, new System.Windows.Shell.WindowChrome
        { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(8) });
        var root = new Grid(); root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) }); root.RowDefinitions.Add(new RowDefinition());
        var header = new Grid { Background = Brushes.White };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) });
        header.ColumnDefinitions.Add(new ColumnDefinition()); header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        var identity = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0) };
        if (DialogIconCache.AppIcon != null) identity.Children.Add(new Image { Source = DialogIconCache.AppIcon, Width = 25, Height = 25, Margin = new Thickness(0, 0, 10, 0) });
        identity.Children.Add(new TextBlock { Text = "DesktopPossible", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White });
        header.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(33, 59, 68)), Child = identity });
        var title = new TextBlock { Text = "Options", FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(28, 0, 0, 0) };
        Grid.SetColumn(title, 1); header.Children.Add(title);
        if (updateLink != null) { Grid.SetColumn(updateLink, 2); header.Children.Add(updateLink); }
        var close = new Button { Content = "\uE8BB", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Width = 32, Height = 32, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, ToolTip = "Close Options" };
        System.Windows.Automation.AutomationProperties.SetName(close, "Close Options");
        close.Click += (_, _) => window.Close(); Grid.SetColumn(close, 3); header.Children.Add(close);
        header.MouseLeftButtonDown += (_, e) =>
        {
            DependencyObject? source = e.OriginalSource as DependencyObject;
            while (source != null && source != header)
            {
                if (source is System.Windows.Controls.Primitives.ButtonBase) return;
                source = source is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
            }
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) window.DragMove();
        };
        root.Children.Add(header); window.Content = root; return window;
    }
}
