using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Widgets;

/// <summary>Authoring is separate from the library chooser and per-frame settings.</summary>
public static class WidgetLibraryAuthor
{
    public static bool Show(WidgetLibrary library, WidgetDefinition? initial = null)
    {
        bool added = false;
        var window = new Window { Title = "Add a widget to the library", Width = 800, Height = 760, MinWidth = 600, MinHeight = 500, WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = Brushes.White };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Create once, reuse on your desktop", FontSize = 24 });
        panel.Children.Add(new TextBlock { Text = "Import a widget package or create one from a sample. The widget and its settings page are self-contained HTML apps. Only add code you trust.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 8) });
        var id = new TextBox { Text = "my-widget" }; var name = new TextBox { Text = "My widget" }; var category = new TextBox { Text = "Custom" }; var description = new TextBox();
        var html = Code(); var options = Code(); var defaults = Code(); defaults.Height = 100;
        html.Text = "<!doctype html><h1 id='message'></h1><script>window.desktopWidget = { mount(options) { document.getElementById('message').textContent = options.message; } };</script>";
        options.Text = "<!doctype html><style>body{font:16px system-ui;margin:20px}input{display:block;padding:8px;margin-top:8px}</style><label>Message<input id='message'></label><script>window.desktopWidgetOptions = { load(options) { document.getElementById('message').value = options.message || ''; }, save() { const message = document.getElementById('message').value.trim(); if (!message) throw Error('Enter a message.'); return { message }; } };</script>";
        defaults.Text = "{\"message\":\"Hello!\"}";
        var error = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };
        void Fill(WidgetDefinition definition)
        {
            id.Text = definition.Id.StartsWith("builtin-") ? "my-" + definition.Id[8..] : definition.Id;
            name.Text = definition.Name; category.Text = definition.Category; description.Text = definition.Description;
            html.Text = definition.Html; options.Text = definition.OptionsHtml; defaults.Text = definition.Defaults.ToString();
        }
        if (initial != null && !initial.Website) Fill(initial);
        var samples = new ComboBox { ItemsSource = library.Load().Where(w => !w.Website).ToArray(), DisplayMemberPath = "Name", MinWidth = 180 };
        var source = new WrapPanel(); source.Children.Add(samples);
        WidgetEditor.Button(source, "Copy sample", () => { if (samples.SelectedItem is WidgetDefinition sample) Fill(sample); });
        WidgetEditor.Button(source, "Import package…", () =>
        {
            var dialog = new OpenFileDialog { Filter = "Widget packages|*.widget.json", CheckFileExists = true };
            if (dialog.ShowDialog(window) != true) return;
            try
            {
                var definition = WidgetLibrary.ReadPackage(dialog.FileName);
                if (definition.Website) throw new ArgumentException("Use the Web page widget in the library to display websites.");
                Fill(definition); error.Text = "Review the imported package, then choose Add to library.";
            }
            catch (Exception ex) { error.Text = ex is ArgumentException ? ex.Message : "The widget package could not be read."; }
        }); panel.Children.Add(source);
        void Field(string label, UIElement control) { WidgetEditor.Label(panel, label); panel.Children.Add(control); }
        Field("Unique widget ID", id); Field("Name", name); Field("Category", category); Field("Description", description);
        var tabs = new TabControl { Margin = new Thickness(0, 12, 0, 8) };
        tabs.Items.Add(new TabItem { Header = "Widget HTML", Content = html }); tabs.Items.Add(new TabItem { Header = "Options page HTML", Content = options }); tabs.Items.Add(new TabItem { Header = "Default settings (JSON)", Content = defaults }); panel.Children.Add(tabs);
        panel.Children.Add(new TextBlock { Text = "Contract: desktopWidget.mount(options); desktopWidgetOptions.load(options); desktopWidgetOptions.save() returns a JSON object or throws a validation error. Use synchronous entry functions. Keep assets inline or use full web URLs.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray });
        panel.Children.Add(error); var actions = new WrapPanel(); panel.Children.Add(actions);
        WidgetEditor.Button(actions, "Add to library", () =>
        {
            try
            {
                library.Add(new WidgetDefinition { Id = id.Text.Trim(), Name = name.Text.Trim(), Category = category.Text.Trim(), Description = description.Text.Trim(), Html = html.Text, OptionsHtml = options.Text, Defaults = JObject.Parse(defaults.Text) });
                added = true; window.Close();
            }
            catch (Exception ex) { error.Text = ex is ArgumentException ? ex.Message : "The package could not be saved. Check the default settings JSON and try again."; }
        });
        WidgetEditor.Button(actions, "Cancel", () => window.Close());
        window.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; window.ShowDialog(); return added;
    }
    private static TextBox Code() => new() { AcceptsReturn = true, AcceptsTab = true, Height = 230, MaxLength = WidgetSettings.MaximumHtmlLength,
        FontFamily = new FontFamily("Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
}
