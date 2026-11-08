using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Widgets;

public sealed class WidgetEditor : StackPanel
{
    public TextBox WidgetName { get; } = new() { MaxLength = 200 };
    public ComboBox Source { get; } = new() { ItemsSource = new[] { "Web address", "HTML / JavaScript" } };
    public TextBox Address { get; } = new() { MaxLength = 8192 };
    public TextBox Html { get; } = new() { AcceptsReturn = true, AcceptsTab = true, Height = 230,
        FontFamily = new FontFamily("Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = WidgetSettings.MaximumHtmlLength };
    public TextBox Zoom { get; } = new() { Width = 64, HorizontalAlignment = HorizontalAlignment.Left };
    public TextBox Refresh { get; } = new() { Width = 64, HorizontalAlignment = HorizontalAlignment.Left };
    public CheckBox Toolbar { get; } = new() { Content = "Show browser toolbar (back, forward, reload and configure)" };
    public TextBlock Error { get; } = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };
    private readonly WidgetSettings _original;
    private readonly Action<string, WidgetSettings> _save;
    private readonly StackPanel _website = new();
    private readonly StackPanel _html = new();

    public WidgetEditor(JObject frame, Action<string, WidgetSettings> save, Action cancel)
    {
        Margin = new Thickness(20); Background = Brushes.White; _save = save;
        try { _original = WidgetSettings.Read(frame); }
        catch { _original = new(); Error.Text = "The saved settings could not be read. Choose new content to repair this widget."; }
        Label(this, "Widget name"); Children.Add(WidgetName); WidgetName.Text = (string?)frame["Title"] ?? "Web Widget";
        Label(this, "Start with an example (optional)");
        var starters = new WrapPanel(); var templates = new ComboBox { ItemsSource = WidgetTemplates.Names, SelectedIndex = 0, MinWidth = 180 };
        starters.Children.Add(templates);
        Button(starters, "Use starter", () =>
        {
            try { var example = WidgetTemplates.Create((string)templates.SelectedItem); SetContent(example); }
            catch { Error.Text = "The starter could not be loaded. You can still enter an address or HTML below."; }
        }); Children.Add(starters);
        Label(this, "Content source"); Children.Add(Source);
        Label(_website, "Web address — include https:// or http://"); _website.Children.Add(Address); Children.Add(_website);
        Label(_html, "HTML, CSS and JavaScript — use inline code or full URLs for assets"); _html.Children.Add(Html);
        Button(_html, "Import HTML file…", ImportHtml);
        _html.Children.Add(new TextBlock { Text = "Imported HTML is copied into the frame. Only use code you trust; scripts run when the widget opens.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray });
        Children.Add(_html);
        Source.SelectionChanged += (_, _) => { _website.Visibility = Source.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed; _html.Visibility = Source.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed; };
        SetContent(_original);
        Label(this, "Zoom (%) — 25 to 300"); Zoom.Text = _original.ZoomPercent.ToString(); Children.Add(Zoom);
        Label(this, "Reload page every (seconds) — 0 for off, or 10 to 3600"); Refresh.Text = _original.RefreshSeconds.ToString(); Children.Add(Refresh);
        Toolbar.Margin = new Thickness(0, 14, 0, 10); Toolbar.IsChecked = _original.ShowToolbar; Children.Add(Toolbar);
        Children.Add(Error);
        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        Button(actions, "Save", Save); Button(actions, "Cancel", cancel); Children.Add(actions);
    }
    private void SetContent(WidgetSettings settings)
    {
        Address.Text = settings.Address; Html.Text = settings.Html; Source.SelectedIndex = (int)settings.Source;
    }
    private void ImportHtml()
    {
        var dialog = new OpenFileDialog { Filter = "HTML files|*.html;*.htm", CheckFileExists = true };
        if (dialog.ShowDialog() != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > WidgetSettings.MaximumHtmlLength * 4L) throw new ArgumentException("The HTML file is too large.");
            string html = File.ReadAllText(dialog.FileName);
            if (html.Length > WidgetSettings.MaximumHtmlLength) throw new ArgumentException("HTML must be no more than 512,000 characters.");
            Html.Text = html;
        }
        catch (Exception ex) { Error.Text = ex is ArgumentException ? ex.Message : "The HTML file could not be read."; }
    }
    public void Save()
    {
        try
        {
            if (!int.TryParse(Zoom.Text, out int zoom)) throw new ArgumentException("Enter a whole number for zoom.");
            if (!int.TryParse(Refresh.Text, out int refresh)) throw new ArgumentException("Enter a whole number for refresh seconds.");
            var settings = _original.Copy(); settings.Source = (WidgetSource)Source.SelectedIndex;
            settings.Address = Address.Text.Trim(); settings.Html = Html.Text; settings.ZoomPercent = zoom;
            settings.RefreshSeconds = refresh; settings.ShowToolbar = Toolbar.IsChecked == true;
            // Validate against a draft first; Cancel and failed validation never mutate the frame.
            settings.Apply(new JObject(), WidgetName.Text);
            _save(WidgetName.Text.Trim(), settings); Error.Text = "";
        }
        catch (Exception ex) { Error.Text = ex is ArgumentException || ex is InvalidOperationException ? ex.Message : "The widget could not be saved. Please try again."; }
    }
    internal static void Label(Panel panel, string text) => panel.Children.Add(new TextBlock { Text = text, Margin = new Thickness(0, 12, 0, 5), TextWrapping = TextWrapping.Wrap });
    internal static void Button(Panel panel, string label, Action action)
    {
        var button = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 3, 8, 3), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => action(); panel.Children.Add(button);
    }
}
