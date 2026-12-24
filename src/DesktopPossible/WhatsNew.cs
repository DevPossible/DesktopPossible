using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Desktop_Frames;

public static class WhatsNew
{
    public const string PreferenceLabel = "Show What's New on first run after an update";
    public static string CurrentVersion => NormalizeVersion(typeof(WhatsNew).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(WhatsNew).Assembly.GetName().Version?.ToString() ?? "0.0.0");
    private static Window? _window;
    private static readonly WhatsNewStartup Startup = new();
    public static event Action? PreferenceChanged;

    public static string NormalizeVersion(string? version) => (version ?? "").Split('+')[0].Trim();
    public static bool ShouldShow(bool enabled, string? previousVersion, string currentVersion) =>
        enabled && NormalizeVersion(currentVersion).Length > 0 && !string.Equals(NormalizeVersion(previousVersion), NormalizeVersion(currentVersion), StringComparison.Ordinal);

    public static string ReadChangelog()
    {
        using var stream = typeof(WhatsNew).Assembly.GetManifestResourceStream("DesktopPossible.CHANGELOG.md");
        if (stream == null) return "The changelog is unavailable in this build.";
        using var reader = new StreamReader(stream); return reader.ReadToEnd();
    }
    public static void SetShowAfterUpdate(bool enabled)
    {
        SettingsManager.ShowWhatsNewOnUpdate = enabled; SettingsManager.SaveSettings(); PreferenceChanged?.Invoke();
    }
    public static void HandleStartup()
    {
        Startup.Run(CurrentVersion, SettingsManager.ShowWhatsNewOnUpdate, SettingsManager.LastWhatsNewVersion,
            version => { SettingsManager.LastWhatsNewVersion = version; SettingsManager.SaveSettings(); }, () => Show());
    }
    public static void Show(Window? owner = null)
    {
        if (_window != null) { _window.Activate(); return; }
        try
        {
            SettingsManager.LastWhatsNewVersion = CurrentVersion; SettingsManager.SaveSettings();
            var window = new Window
            {
                Title = "What's New — DesktopPossible",
                Width = Math.Min(820, SystemParameters.WorkArea.Width * .9),
                Height = Math.Min(720, SystemParameters.WorkArea.Height * .85),
                MinWidth = 420,
                MinHeight = 350,
                Background = Brushes.White,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Icon = DialogIconCache.AppIcon
            };
            if (owner?.IsVisible == true) { window.Owner = owner; window.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            _window = window; window.Content = new WhatsNewContent(CurrentVersion, ReadChangelog(), window.Close);
            window.ShowDialog();
        }
        catch (Exception ex) { LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.UI, "What's New could not be shown: " + ex.GetType().Name); }
        finally { _window = null; }
    }
}

public sealed class WhatsNewStartup
{
    private bool _handled;
    public void Run(string version, bool enabled, string previousVersion, Action<string> remember, Action show)
    {
        if (_handled) return; _handled = true;
        bool display = WhatsNew.ShouldShow(enabled, previousVersion, version);
        // Remember opted-out launches too; re-enabling later does not replay the current version.
        remember(WhatsNew.NormalizeVersion(version));
        if (display) show();
    }
}

/// <summary>Used by both General and the dialog; subscriptions follow the control's lifetime.</summary>
public sealed class WhatsNewPreferenceCheckBox : CheckBox
{
    public WhatsNewPreferenceCheckBox()
    {
        Name = "ShowWhatsNewOnUpdate"; Content = new TextBlock { Text = WhatsNew.PreferenceLabel, TextWrapping = TextWrapping.Wrap }; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
        Margin = new Thickness(15, 8, 0, 8); Refresh();
        Click += (_, _) => WhatsNew.SetShowAfterUpdate(IsChecked == true);
        Loaded += (_, _) => { WhatsNew.PreferenceChanged -= Refresh; WhatsNew.PreferenceChanged += Refresh; Refresh(); };
        Unloaded += (_, _) => WhatsNew.PreferenceChanged -= Refresh;
    }
    private void Refresh() => IsChecked = SettingsManager.ShowWhatsNewOnUpdate;
}

public sealed class WhatsNewContent : DockPanel
{
    public FlowDocumentScrollViewer Changelog { get; }
    public WhatsNewPreferenceCheckBox Preference { get; } = new() { Margin = new Thickness(0, 8, 0, 8) };
    public WhatsNewContent(string version, string changelog, Action close)
    {
        Margin = new Thickness(22); Background = Brushes.White;
        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        heading.Children.Add(new TextBlock { Text = "What's New", FontSize = 26, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(new TextBlock { Text = "DesktopPossible " + version + " · Full changelog", FontSize = 14, Foreground = Brushes.DimGray, Margin = new Thickness(0, 5, 0, 0) });
        SetDock(heading, Dock.Top); Children.Add(heading);
        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = true };
        var done = new Button { Content = "Close", IsCancel = true, Padding = new Thickness(18, 7, 18, 7), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        done.Click += (_, _) => close(); SetDock(done, Dock.Right); footer.Children.Add(done); footer.Children.Add(Preference);
        SetDock(footer, Dock.Bottom); Children.Add(footer);
        Changelog = new FlowDocumentScrollViewer { Document = ChangelogDocument.Create(changelog), IsToolBarVisible = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Children.Add(Changelog);
    }
}

/// <summary>Renders local release-note paragraphs and headings; never executes HTML or remote content.</summary>
public static class ChangelogDocument
{
    public static FlowDocument Create(string markdown)
    {
        var document = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), FontSize = 14, Foreground = Brushes.Black, PagePadding = new Thickness(4, 0, 16, 12) };
        Paragraph? paragraph = null; bool code = false;
        foreach (string line in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal)) { code = !code; paragraph = null; continue; }
            if (code) { document.Blocks.Add(new Paragraph(new Run(line)) { FontFamily = new FontFamily("Consolas"), Margin = new Thickness(8, 0, 0, 0) }); continue; }
            if (string.IsNullOrWhiteSpace(line)) { paragraph = null; continue; }
            int heading = 0; while (heading < line.Length && line[heading] == '#') heading++;
            if (heading is > 0 and <= 6 && heading < line.Length && line[heading] == ' ')
            {
                var title = new Paragraph { FontSize = heading <= 2 ? 21 : 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 8) };
                AddText(title, line[(heading + 1)..]); document.Blocks.Add(title); paragraph = null; continue;
            }
            bool bullet = line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal);
            if (paragraph == null || bullet)
            {
                paragraph = new Paragraph { Margin = new Thickness(bullet ? 8 : 0, 0, 0, 8) }; document.Blocks.Add(paragraph);
                AddText(paragraph, bullet ? "• " + line[2..] : line);
            }
            else AddText(paragraph, " " + line.Trim());
        }
        return document;
    }
    private static readonly Regex InlineMarkup = new(@"\[(?<label>[^\]]+)\]\((?<url>https?://[^\s)]+)\)|\*\*(?<bold>[^*]+)\*\*|`(?<code>[^`]+)`", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static void AddText(Paragraph paragraph, string text)
    {
        int position = 0;
        foreach (Match match in InlineMarkup.Matches(text))
        {
            paragraph.Inlines.Add(new Run(text[position..match.Index]));
            if (match.Groups["url"].Success && Uri.TryCreate(match.Groups["url"].Value, UriKind.Absolute, out var uri))
            {
                var link = new Hyperlink(new Run(match.Groups["label"].Value)) { NavigateUri = uri };
                link.RequestNavigate += (_, e) => { e.Handled = true; try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { } };
                paragraph.Inlines.Add(link);
            }
            else if (match.Groups["bold"].Success) paragraph.Inlines.Add(new Bold(new Run(match.Groups["bold"].Value)));
            else if (match.Groups["code"].Success) paragraph.Inlines.Add(new Run(match.Groups["code"].Value) { FontFamily = new FontFamily("Consolas") });
            else paragraph.Inlines.Add(new Run(match.Value));
            position = match.Index + match.Length;
        }
        paragraph.Inlines.Add(new Run(text[position..]));
    }
}
