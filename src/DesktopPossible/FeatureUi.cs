using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Newtonsoft.Json;

namespace Desktop_Frames;

/// <summary>Small shared visual vocabulary for independently loaded feature pages.</summary>
public static class FeatureUi
{
    private static Brush Frozen(byte r, byte g, byte b) { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
    public static readonly Brush Ink = Frozen(36, 52, 60);
    public static readonly Brush Muted = Frozen(97, 117, 124);
    public static readonly Brush Accent = Frozen(19, 111, 105);
    public static TextBlock Text(string text, double size = 14, Brush? color = null) => new()
    { Text = text, FontSize = size, Foreground = color ?? Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    public static StackPanel Page(string title, string description)
    {
        var panel = new StackPanel { Margin = new Thickness(28), MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Stretch };
        OptionsAppearance.Apply(panel);
        var heading = Text(title, 30); heading.FontWeight = FontWeights.SemiBold; panel.Children.Add(heading);
        var help = Text(description, 14, Muted); help.Margin = new Thickness(0, 0, 0, 20); help.LineHeight = 21; panel.Children.Add(help); return panel;
    }
    public static Border Card(string title, string description, UIElement body)
    {
        var panel = new StackPanel(); var heading = Text(title, 17); heading.FontWeight = FontWeights.SemiBold; panel.Children.Add(heading);
        if (description.Length > 0) panel.Children.Add(Text(description, 13, Muted));
        panel.Children.Add(body);
        return new Border
        {
            Child = panel,
            Padding = new Thickness(18),
            Margin = new Thickness(0, 8, 0, 10),
            CornerRadius = new CornerRadius(9),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(216, 226, 227)),
            BorderThickness = new Thickness(1)
        };
    }
    public static Button Button(Panel panel, string label, Action action, bool primary = false)
    {
        var button = new Button
        {
            Content = label,
            Style = (Style)OptionsAppearance.Resources[primary ? "OptionsPrimaryButton" : typeof(Button)],
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(14, 8, 14, 8),
            Margin = new Thickness(0, 4, 8, 4),
            MinHeight = 36,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        button.Click += (_, _) => action(); panel.Children.Add(button); return button;
    }
    public static TextBox Field(Panel panel, string label, string value, string help = "", bool multiline = false)
    {
        panel.Children.Add(Text(label, 13));
        var box = new TextBox
        {
            Text = value,
            Padding = new Thickness(9),
            Margin = new Thickness(0, 0, 0, 12),
            MinHeight = multiline ? 100 : 36,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        panel.Children.Add(box); if (help.Length > 0) panel.Children.Add(Text(help, 12, Muted)); return box;
    }
    public static ComboBox Choice(Panel panel, string label, Array values, object selected)
    {
        panel.Children.Add(Text(label, 13)); var choice = new ComboBox { ItemsSource = values, SelectedItem = selected, Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 12), MinHeight = 36 };
        panel.Children.Add(choice); return choice;
    }
    public static CheckBox Toggle(Panel panel, string label, bool value)
    {
        var box = new CheckBox { Content = Text(label, 14), IsChecked = value, Margin = new Thickness(0, 8, 0, 8) }; panel.Children.Add(box); return box;
    }
    public static void Tab(TabControl tabs, string title, UIElement content) => tabs.Items.Add(new TabItem
    {
        Header = title,
        Padding = new Thickness(16, 10, 16, 10),
        Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }
    });
    public static Window Dialog(string title, UIElement content, double width = 820, double height = 700)
    {
        var window = new Window
        {
            Title = title,
            Content = content,
            Width = Math.Min(width, SystemParameters.WorkArea.Width * .94),
            Height = Math.Min(height, SystemParameters.WorkArea.Height * .9),
            MinWidth = 500,
            MinHeight = 400,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = OptionsAppearance.Brush("OptionsCanvas"),
            FontFamily = new FontFamily("Segoe UI"),
            Icon = DialogIconCache.AppIcon
        };
        OptionsAppearance.Apply(window);
        return window;
    }
    public static void Run(TextBlock status, Action action)
    {
        try { action(); }
        catch (ArgumentException ex) { status.Text = ex.Message; }
        catch (InvalidOperationException ex) { status.Text = ex.Message; }
        catch (Exception) { status.Text = "The action could not be completed. Check file access and try again. Existing data has been preserved."; }
    }
}

public static class FeatureJson
{
    public static T Read<T>(string path, Func<T> missing) where T : class
    {
        if (!File.Exists(path)) return missing();
        if (new FileInfo(path).Length > 4_000_000) throw new InvalidDataException("Feature settings are too large.");
        return JsonConvert.DeserializeObject<T>(File.ReadAllText(path), new JsonSerializerSettings { MaxDepth = 32, TypeNameHandling = TypeNameHandling.None })
            ?? throw new InvalidDataException("Feature settings are empty.");
    }
    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        AtomicFile.WriteAllText(path, JsonConvert.SerializeObject(value, Formatting.Indented));
    }
}

/// <summary>Options hosts provide a bounded viewport; long plugin pages own their scrolling.</summary>
public class FeatureOptionsPage : ScrollViewer
{
    public FeatureOptionsPage()
    {
        OptionsAppearance.Apply(this);
        Background = OptionsAppearance.Brush("OptionsCanvas");
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
    }
}

public abstract class OptionsFeature : IAppFeature
{
    public virtual void Start() { }
    public virtual void Stop() { }
    public abstract FrameworkElement CreateOptionsPage();
    public virtual void NavigateOptions(FrameworkElement page, string? section) { }
    public virtual object CreateFrame(string frameType) => throw new ArgumentException("This feature does not create frames.");
    public virtual void EditFrame(object frame) => throw new ArgumentException("This feature does not edit frames.");
    public virtual void CreateFrameContent(object frame, DockPanel parent) => throw new ArgumentException("This feature does not render frames.");
    public virtual int RunCommand(string[] arguments) => 1;
}
