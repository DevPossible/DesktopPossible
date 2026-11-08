using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Desktop_Frames.Themes;

public sealed class ThemeEditor : DockPanel, IDisposable
{
    private readonly ThemeDefinition _draft;
    private readonly MediaPlayer _sound = new();
    private Cursor? _cursor;
    public Action Close { get; set; } = () => { };
    public ThemeEditor(ThemeDefinition theme, WallpaperMonitor[] monitors, Action<ThemeDefinition> save)
    {
        _draft = theme.Copy(); Margin = new Thickness(22);
        var footer = new StackPanel(); SetDock(footer, Dock.Bottom); Children.Add(footer);
        var status = FeatureUi.Text("Save adds this design to your library. Windows changes only when you choose Apply.", 13, FeatureUi.Muted); footer.Children.Add(status);
        var actions = new WrapPanel(); footer.Children.Add(actions);
        var tabs = new TabControl { BorderThickness = new Thickness(0), Background = Brushes.Transparent }; Children.Add(tabs);
        var overview = FeatureUi.Page("Make it yours", "Build a full theme or keep it simple with only a background. Every component is optional.");
        var name = FeatureUi.Field(overview, "Theme name", _draft.Name); var description = FeatureUi.Field(overview, "Description", _draft.Description);
        var preview = new ContentControl { Content = new ThemePreview(_draft) }; overview.Children.Add(preview);
        overview.IsVisibleChanged += (_, _) => { if (overview.IsVisible) { try { preview.Content = new ThemePreview(_draft); } catch { /* Keep the last valid preview while a color is being edited. */ } } };
        var components = new WrapPanel();
        var colors = FeatureUi.Toggle(components, "Apply Windows colors and light/dark mode", _draft.ApplyColors);
        var sounds = FeatureUi.Toggle(components, "Apply configured system sounds", _draft.ApplySounds);
        var cursors = FeatureUi.Toggle(components, "Apply configured cursor roles", _draft.ApplyCursors);
        var fonts = FeatureUi.Toggle(components, "Apply Windows system fonts", _draft.ApplyFonts);
        foreach (var toggle in new[] { colors, sounds, cursors, fonts }) { toggle.Width = 340; toggle.Margin = new Thickness(0, 4, 12, 4); }
        overview.Children.Add(FeatureUi.Card("Components", "Unchecked components keep their current Windows settings. You can also apply only the background from the gallery.", components));
        FeatureUi.Tab(tabs, "Overview", overview);
        BackgroundTab(tabs, monitors);
        var appearance = FeatureUi.Page("Colors & appearance", "These settings affect Windows and applications that honor its personalization settings.");
        var mode = FeatureUi.Choice(appearance, "Appearance", Enum.GetValues<AppearanceMode>(), _draft.Mode);
        mode.SelectionChanged += (_, _) => _draft.Mode = (AppearanceMode)mode.SelectedItem;
        ColorField(appearance, "Accent color", _draft.Accent, value => _draft.Accent = value);
        var transparency = FeatureUi.Toggle(appearance, "Use transparency effects", _draft.Transparency);
        var borders = FeatureUi.Toggle(appearance, "Show accent color on window borders", _draft.AccentOnBorders);
        FeatureUi.Tab(tabs, "Colors", appearance);
        AssetTab(tabs, "Sounds", ThemeDefinition.SoundEvents, _draft.Sounds, "WAV audio|*.wav", true);
        AssetTab(tabs, "Cursors", ThemeDefinition.CursorRoles, _draft.Cursors, "Windows cursors|*.cur;*.ani", false);
        var typography = FeatureUi.Page("System typography", "Set the font used by classic Windows captions, menus, status text, dialogs and desktop icon labels. Apps that draw their own interface may keep their own fonts.");
        var font = FeatureUi.Choice(typography, "Installed typeface", Fonts.SystemFontFamilies.Select(f => f.Source).Where(s => s.Length <= 31).Distinct().Order().ToArray(), _draft.FontFamily);
        var size = FeatureUi.Choice(typography, "Size in points", Enumerable.Range(6, 19).ToArray(), _draft.FontSize);
        var sample = FeatureUi.Text("The quick brown fox jumps over the lazy dog.\n0123456789 · Aa Bb Cc", 24);
        void FontPreview() { sample.FontFamily = new FontFamily((string?)font.SelectedItem ?? "Segoe UI"); sample.FontSize = (int?)size.SelectedItem * 96.0 / 72.0 ?? 12; }
        font.SelectionChanged += (_, _) => FontPreview(); size.SelectionChanged += (_, _) => FontPreview(); FontPreview(); typography.Children.Add(FeatureUi.Card("Typeface preview", "Fonts are selected from those already installed. Font installation and replacement of Windows system files are not required.", sample));
        FeatureUi.Tab(tabs, "Fonts", typography);
        FeatureUi.Button(actions, "Save theme", () => FeatureUi.Run(status, () =>
        {
            _draft.Name = name.Text.Trim(); _draft.Description = description.Text; _draft.ApplyColors = colors.IsChecked == true; _draft.ApplySounds = sounds.IsChecked == true;
            _draft.ApplyCursors = cursors.IsChecked == true; _draft.ApplyFonts = fonts.IsChecked == true; _draft.Mode = (AppearanceMode)mode.SelectedItem;
            _draft.Transparency = transparency.IsChecked == true; _draft.AccentOnBorders = borders.IsChecked == true;
            _draft.FontFamily = (string?)font.SelectedItem ?? _draft.FontFamily; _draft.FontSize = (int)size.SelectedItem;
            _draft.Validate(); save(_draft.Copy()); Close();
        }), true);
        FeatureUi.Button(actions, "Cancel", () => Close());
    }
    private void BackgroundTab(TabControl tabs, WallpaperMonitor[] monitors)
    {
        var page = FeatureUi.Page("Background studio", "Choose the content, the display and how it fills your desktop.");
        var choices = new WrapPanel(); page.Children.Add(choices); var options = new StackPanel();
        var typeButtons = new Dictionary<BackgroundKind, RadioButton>();
        foreach (var kind in Enum.GetValues<BackgroundKind>())
        {
            string label = kind switch { BackgroundKind.Solid => "Solid color", BackgroundKind.Image => "Image", BackgroundKind.Slideshow => "Slideshow", BackgroundKind.Video => "Video / MP4", BackgroundKind.Web => "Web app", _ => "Windows app" };
            var button = new RadioButton { Content = label, GroupName = "BackgroundKind", IsChecked = kind == _draft.Background.Kind, Padding = new Thickness(8), Margin = new Thickness(0, 4, 16, 12) };
            button.Checked += (_, _) => { _draft.Background.Kind = kind; RenderSource(); }; choices.Children.Add(button); typeButtons[kind] = button;
        }
        page.Children.Add(options);
        void RenderSource()
        {
            options.Children.Clear(); var bg = _draft.Background;
            if (bg.Kind == BackgroundKind.Solid) { options.Children.Add(FeatureUi.Text("A simple color, with no image or background process.", 14, FeatureUi.Muted)); return; }
            if (bg.Kind == BackgroundKind.Slideshow)
            {
                var list = new ListBox { Height = 130, Margin = new Thickness(0, 6, 0, 10) }; void Refresh() => list.ItemsSource = bg.Slides.ToArray(); Refresh(); options.Children.Add(list);
                var actions = new WrapPanel(); options.Children.Add(actions);
                FeatureUi.Button(actions, "Add images…", () =>
                {
                    var dialog = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff", Multiselect = true };
                    if (dialog.ShowDialog() == true) { bg.Slides = bg.Slides.Concat(dialog.FileNames).Distinct(StringComparer.OrdinalIgnoreCase).Take(500).ToList(); Refresh(); }
                });
                FeatureUi.Button(actions, "Remove selected", () => { if (list.SelectedItem is string file) { bg.Slides.Remove(file); Refresh(); } });
                var interval = FeatureUi.Field(options, "Change every (seconds)", bg.IntervalSeconds.ToString(), "10 seconds to 24 hours. Slideshow applies across the desktop.");
                interval.TextChanged += (_, _) => bg.IntervalSeconds = int.TryParse(interval.Text, out int value) ? value : 0;
                var shuffle = FeatureUi.Toggle(options, "Shuffle images", bg.Shuffle); shuffle.Click += (_, _) => bg.Shuffle = shuffle.IsChecked == true; return;
            }
            string label = bg.Kind == BackgroundKind.Web ? "Web address or local HTML file" : bg.Kind == BackgroundKind.Application ? "Application executable" : "Source file";
            var source = FeatureUi.Field(options, label, bg.Source); source.TextChanged += (_, _) => bg.Source = source.Text;
            var browse = new WrapPanel(); options.Children.Add(browse); FeatureUi.Button(browse, "Browse…", () =>
            {
                var filter = bg.Kind switch { BackgroundKind.Image => "Images|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff", BackgroundKind.Video => "Video|*.mp4;*.m4v;*.wmv", BackgroundKind.Web => "HTML app|*.html;*.htm", _ => "Windows application|*.exe" };
                var dialog = new OpenFileDialog { Filter = filter }; if (dialog.ShowDialog() == true) source.Text = dialog.FileName;
            });
            if (bg.Kind == BackgroundKind.Application)
            {
                var args = FeatureUi.Field(options, "Application arguments (optional)", bg.Arguments, "Choose an app designed for display-only use. It runs with your account permissions, is closed when the background stops, and requires confirmation each launch. Existing app windows are never taken over.");
                args.TextChanged += (_, _) => bg.Arguments = args.Text;
            }
            if (bg.Kind == BackgroundKind.Web) options.Children.Add(FeatureUi.Text("Local HTML can load assets from its folder. Web pages use an isolated browser profile; downloads, popups and device access are blocked. Desktop icons stay interactive above the background.", 13, FeatureUi.Muted));
            if (bg.Kind is BackgroundKind.Web or BackgroundKind.Video)
            {
                var mute = FeatureUi.Toggle(options, "Mute background audio", bg.Muted); mute.Click += (_, _) => bg.Muted = mute.IsChecked == true;
                if (bg.Kind == BackgroundKind.Video)
                {
                    options.Children.Add(FeatureUi.Text("Volume", 13)); var volume = new Slider { Minimum = 0, Maximum = 100, Value = bg.Volume, TickFrequency = 10, Margin = new Thickness(0, 6, 0, 14) }; options.Children.Add(volume); volume.ValueChanged += (_, _) => bg.Volume = (int)volume.Value;
                    options.Children.Add(FeatureUi.Text("Video loops automatically using WebView2. H.264 MP4 is recommended.", 13, FeatureUi.Muted));
                }
                var battery = FeatureUi.Toggle(options, "Pause on battery power", bg.PauseOnBattery); battery.Click += (_, _) => bg.PauseOnBattery = battery.IsChecked == true;
                var fullscreen = FeatureUi.Toggle(options, "Pause behind a full-screen application", bg.PauseWhenFullScreen); fullscreen.Click += (_, _) => bg.PauseWhenFullScreen = fullscreen.IsChecked == true;
            }
        }
        RenderSource();
        var layout = new StackPanel(); var displayNames = new[] { "All displays" }.Concat(monitors.Select((m, i) => "Display " + (i + 1) + " · " + m)).ToArray();
        int selected = Array.FindIndex(monitors, m => m.Id == _draft.Background.Monitor) + 1;
        var display = FeatureUi.Choice(layout, "Display", displayNames, displayNames[selected]); display.SelectionChanged += (_, _) => _draft.Background.Monitor = display.SelectedIndex <= 0 ? "" : monitors[display.SelectedIndex - 1].Id;
        var fit = FeatureUi.Choice(layout, "Image / video positioning", Enum.GetValues<WallpaperFit>(), _draft.Background.Fit); fit.SelectionChanged += (_, _) => _draft.Background.Fit = (WallpaperFit)fit.SelectedItem;
        layout.Children.Add(FeatureUi.Text("Center, Tile, Stretch, Fit, Fill and Span apply to images. Video supports Center, Stretch, Fit, Fill and Span; Tile uses Fill. Web and native apps fill the chosen display area. Background color and image positioning are Windows-wide settings.", 12, FeatureUi.Muted));
        ColorField(layout, "Background / letterbox color", _draft.Background.Color, value => _draft.Background.Color = value);
        page.Children.Add(FeatureUi.Card("Display & layout", "Choose how content sits behind your frames and desktop icons.", layout));
        FeatureUi.Tab(tabs, "Background", page);
    }
    private void AssetTab(TabControl tabs, string title, string[] roles, Dictionary<string, string> assets, string filter, bool sound)
    {
        var page = FeatureUi.Page(title, sound ? "Assign a sound to individual Windows events. Unconfigured events keep their existing sound." : "Choose cursors for individual pointer roles. Unconfigured roles keep their existing cursor.");
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
        var list = new ListBox { ItemsSource = roles, MinHeight = 330, Margin = new Thickness(0, 0, 20, 0) }; grid.Children.Add(list);
        var details = new StackPanel(); Grid.SetColumn(details, 1); grid.Children.Add(details); page.Children.Add(grid);
        void Render()
        {
            details.Children.Clear(); if (list.SelectedItem is not string role) return;
            details.Children.Add(FeatureUi.Text(role, 21)); bool configured = assets.TryGetValue(role, out string? path);
            details.Children.Add(FeatureUi.Text(!configured ? "Keep current Windows setting" : path == "" ? "Silent" : Path.GetFileName(path) ?? "Unavailable asset", 15));
            if (!string.IsNullOrEmpty(path)) details.Children.Add(FeatureUi.Text(path, 12, FeatureUi.Muted));
            var actions = new WrapPanel(); details.Children.Add(actions);
            FeatureUi.Button(actions, "Choose file…", () => { var dialog = new OpenFileDialog { Filter = filter }; if (dialog.ShowDialog() == true) { assets[role] = dialog.FileName; Render(); } }, true);
            FeatureUi.Button(actions, "Keep current", () => { assets.Remove(role); Render(); });
            if (sound) FeatureUi.Button(actions, "Silent", () => { assets[role] = ""; Render(); });
            var status = FeatureUi.Text("", 13); details.Children.Add(status);
            if (!string.IsNullOrEmpty(path))
            {
                if (sound)
                {
                    FeatureUi.Button(actions, "Play", () => FeatureUi.Run(status, () => { _sound.Open(new Uri(path)); _sound.Play(); })); FeatureUi.Button(actions, "Stop", _sound.Stop);
                }
                else
                {
                    var sample = FeatureUi.Card("Cursor preview", "Move your pointer over this card to try the cursor.", FeatureUi.Text("Preview area", 20)); details.Children.Add(sample);
                    try { _cursor?.Dispose(); using var stream = File.OpenRead(path); _cursor = new Cursor(stream); sample.Cursor = _cursor; }
                    catch { status.Text = "Cursor preview is unavailable. Choose a valid .cur or .ani file."; }
                }
            }
        }
        list.SelectionChanged += (_, _) => Render(); list.SelectedIndex = 0; FeatureUi.Tab(tabs, title, page);
    }
    private static void ColorField(Panel parent, string label, string value, Action<string> changed)
    {
        parent.Children.Add(FeatureUi.Text(label, 13)); var row = new WrapPanel(); parent.Children.Add(row);
        var swatch = new Border { Width = 38, Height = 36, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 4, 10, 4) }; row.Children.Add(swatch);
        var text = new TextBox { Text = value, Width = 110, Padding = new Thickness(8), Margin = new Thickness(0, 4, 10, 4), MaxLength = 7 }; row.Children.Add(text);
        void Update() { changed(text.Text); try { ThemeDefinition.ValidateColor(text.Text); swatch.Background = (Brush)new BrushConverter().ConvertFromString(text.Text)!; } catch { swatch.Background = Brushes.Transparent; } }
        text.TextChanged += (_, _) => Update(); Update();
        FeatureUi.Button(row, "Choose color…", () =>
        {
            using var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true };
            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) text.Text = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
        });
    }
    public void Dispose() { _sound.Close(); _cursor?.Dispose(); }
}

public sealed class ThemePreview : Border
{
    public ThemePreview(ThemeDefinition theme)
    {
        Height = 150; CornerRadius = new CornerRadius(8); ClipToBounds = true; Margin = new Thickness(0, 0, 0, 10);
        Background = (Brush)new BrushConverter().ConvertFromString(theme.Background.Color)!;
        if (theme.Background.Kind == BackgroundKind.Image && File.Exists(theme.Background.Source))
        {
            try
            {
                var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 700; image.UriSource = new Uri(theme.Background.Source); image.EndInit(); image.Freeze();
                Background = new ImageBrush(image) { Stretch = LiveBackground.StretchFor(theme.Background.Fit) };
            }
            catch { /* Missing or unsupported images retain a color preview. */ }
        }
        var grid = new Grid(); Child = grid;
        var sample = new Border
        {
            Width = 145,
            Height = 80,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(18),
            CornerRadius = new CornerRadius(5),
            Background = theme.Mode == AppearanceMode.Dark ? new SolidColorBrush(Color.FromArgb(225, 38, 42, 49)) : new SolidColorBrush(Color.FromArgb(235, 250, 250, 250)),
            Padding = new Thickness(10)
        };
        var lines = new StackPanel(); sample.Child = lines; lines.Children.Add(new TextBlock { Text = "DesktopPossible", Foreground = theme.Mode == AppearanceMode.Dark ? Brushes.White : FeatureUi.Ink, FontSize = 13 });
        lines.Children.Add(new Border { Height = 7, Width = 80, HorizontalAlignment = HorizontalAlignment.Left, Background = (Brush)new BrushConverter().ConvertFromString(theme.Accent)!, Margin = new Thickness(0, 14, 0, 0), CornerRadius = new CornerRadius(3) }); grid.Children.Add(sample);
        grid.Children.Add(new Border { Height = 20, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(150, 20, 25, 32)), Child = new TextBlock { Text = theme.Background.Kind.ToString().ToUpperInvariant(), Foreground = Brushes.White, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center } });
    }
}
