using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Desktop_Frames;
using Desktop_Frames.Notes;
using Desktop_Frames.Capture;
using Desktop_Frames.Themes;
using Desktop_Frames.Tweaks;
using Desktop_Frames.Widgets;
using NSubstitute;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

[Collection("Plugin options")]
public class DesktopFeatureUiTests
{
    [Fact]
    public Task ThemeStudioSupportsEveryBackgroundAndPersistsSelectedComponents() => WidgetViewTests.OnSta(() =>
    {
        ThemeDefinition? saved = null; int closed = 0;
        using var editor = new ThemeEditor(new ThemeDefinition(), new[] { new WallpaperMonitor("one", 0, 0, 1920, 1080) }, theme => saved = theme) { Close = () => closed++ };
        Layout(editor); var tabs = Descendants<TabControl>(editor).Single(); tabs.Items.Count.ShouldBe(6);
        tabs.SelectedIndex = 1; Layout(editor);
        foreach (var button in Descendants<RadioButton>(editor).ToArray()) { button.IsChecked = true; Layout(editor); }
        Descendants<RadioButton>(editor).Single(b => (string)b.Content == "Solid color").IsChecked = true;
        tabs.SelectedIndex = 2; Layout(editor); Descendants<ComboBox>(editor).Single().SelectedItem = AppearanceMode.Light;
        tabs.SelectedIndex = 3; Layout(editor); var roles = Descendants<ListBox>(editor).Single(); roles.SelectedItem = "SystemHand";
        Click(editor, "Silent");
        tabs.SelectedIndex = 4; Layout(editor); Descendants<ListBox>(editor).Single().SelectedItem = "Hand"; Click(editor, "Keep current");
        tabs.SelectedIndex = 5; Layout(editor); Descendants<ComboBox>(editor).Last().SelectedItem = 14;
        tabs.SelectedIndex = 0; Layout(editor);
        var fields = Descendants<TextBox>(editor).ToArray(); fields[0].Text = "Evening notes"; fields[1].Text = "Configured through the studio";
        var checks = Descendants<CheckBox>(editor).ToArray(); checks[0].IsChecked = true; checks[1].IsChecked = true; checks[3].IsChecked = true;
        Click(editor, "Save theme"); saved.ShouldNotBeNull(); saved.Name.ShouldBe("Evening notes"); saved.Mode.ShouldBe(AppearanceMode.Light);
        saved.FontSize.ShouldBe(14); saved.Sounds["SystemHand"].ShouldBe(""); saved.ApplySounds.ShouldBeTrue(); saved.ApplyFonts.ShouldBeTrue(); closed.ShouldBe(1);
        return Task.CompletedTask;
    });
    [Fact]
    public Task ThemeStudioRejectsInvalidSaveAndCancelDoesNotMutateOriginal() => WidgetViewTests.OnSta(() =>
    {
        var theme = new ThemeDefinition { Name = "Original" }; bool saved = false, closed = false;
        using var editor = new ThemeEditor(theme, Array.Empty<WallpaperMonitor>(), _ => saved = true) { Close = () => closed = true }; Layout(editor);
        Descendants<TextBox>(editor).First().Text = " "; Click(editor, "Save theme"); saved.ShouldBeFalse(); closed.ShouldBeFalse();
        Click(editor, "Cancel"); closed.ShouldBeTrue(); theme.Name.ShouldBe("Original"); return Task.CompletedTask;
    });
    [Fact]
    public Task OtherPluginPagesScrollWithinTheOptionsHost() => WidgetViewTests.OnSta(() =>
    {
        string root = Path.Combine(Path.GetTempPath(), "DesktopPossible-scroll-" + Guid.NewGuid());
        using var engine = new ThemeEngine(Substitute.For<IWallpaper>(), Substitute.For<ISystemFonts>(),
            new DesktopFeaturesTests.FakeSettings(), Substitute.For<ILiveBackground>(), root, () => { });
        var themes = new ThemesPage(engine, new ThemeLibrary(root)); themes.Refresh();
        foreach (var page in new FeatureOptionsPage[] { new NotesPage(), new WidgetOptionsControl(), themes })
        {
            var host = new ContentControl { Content = page };
            void LayoutHost() { host.Measure(new Size(700, 180)); host.Arrange(new Rect(0, 0, 700, 180)); host.UpdateLayout(); }
            LayoutHost(); page.ScrollableHeight.ShouldBeGreaterThan(0);
            page.ComputedVerticalScrollBarVisibility.ShouldBe(Visibility.Visible);
            page.ScrollToEnd(); LayoutHost(); page.VerticalOffset.ShouldBe(page.ScrollableHeight);
            page.ScrollableWidth.ShouldBe(0);
            host.Content = null;
        }
        Directory.Exists(root).ShouldBeFalse();
        return Task.CompletedTask;
    });
    [Fact]
    public Task LongOptionsNavigationCaptionsWrapWithoutLosingTheirTitle() => WidgetViewTests.OnSta(() =>
    {
        const string title = "Themes & Backgrounds";
        var panel = new StackPanel();
        typeof(OptionsFormManager).GetMethod("CreateTabButton", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .Invoke(null, new object[] { panel, title, 0, false });
        var navigation = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        navigation.Measure(new Size(170, 300)); navigation.Arrange(new Rect(0, 0, 170, 300)); navigation.UpdateLayout();
        var button = (Button)panel.Children[0]; button.Content.ShouldBe(title);
        var caption = Descendants<TextBlock>(button).Single(t => t.Text == title);
        caption.TextWrapping.ShouldBe(TextWrapping.Wrap);
        caption.ActualHeight.ShouldBeGreaterThan(20);
        button.ActualHeight.ShouldBeGreaterThan(40);
        var edge = caption.TransformToAncestor(navigation).Transform(new Point(caption.ActualWidth, caption.ActualHeight));
        edge.X.ShouldBeLessThanOrEqualTo(170); edge.Y.ShouldBeLessThanOrEqualTo(button.ActualHeight);
        return Task.CompletedTask;
    });
    [Fact]
    public Task TweaksPageScrollsToTheLastSettingInAShortOptionsViewport() => WidgetViewTests.OnSta(() =>
    {
        var page = new TweaksPage(new DesktopFeaturesTests.FakeSettings(),
            Path.Combine(Path.GetTempPath(), "DesktopPossible-ui-" + Guid.NewGuid(), "undo.json"), 22631, () => { });
        page.Refresh();
        var host = new ContentControl { Content = page };
        void LayoutHost() { host.Measure(new Size(700, 450)); host.Arrange(new Rect(0, 0, 700, 450)); host.UpdateLayout(); }
        LayoutHost();
        var scroll = Descendants<ScrollViewer>(page).FirstOrDefault();
        scroll.ShouldNotBeNull();
        scroll.ScrollableHeight.ShouldBeGreaterThan(0);
        scroll.ComputedVerticalScrollBarVisibility.ShouldBe(Visibility.Visible);
        scroll.ScrollToEnd(); LayoutHost();
        var lastChoice = Descendants<ComboBox>(page).Single(b => Equals(b.Tag, "classic-menu"));
        var bottom = lastChoice.TransformToAncestor(host).Transform(new Point(0, lastChoice.ActualHeight));
        bottom.Y.ShouldBeInRange(0, 450);
        scroll.VerticalOffset.ShouldBeGreaterThan(0);
        scroll.ScrollToTop(); LayoutHost(); scroll.VerticalOffset.ShouldBe(0);
        return Task.CompletedTask;
    });
    [Fact]
    public Task TweaksPageAppliesOnlySelectedAllowlistedValue() => WidgetViewTests.OnSta(() =>
    {
        string root = Path.Combine(Path.GetTempPath(), "DesktopPossible-ui-" + Guid.NewGuid()); var settings = new DesktopFeaturesTests.FakeSettings();
        try
        {
            var page = new TweaksPage(settings, Path.Combine(root, "undo.json"), 22631, () => { }); page.Refresh(); Layout(page);
            Descendants<TextBox>(page).Single(t => t.TemplatedParent is not ComboBox).Text = "File name extensions"; Layout(page);
            var choice = Descendants<ComboBox>(page).Single(c => Equals(c.Tag, "extensions")); choice.SelectedItem = choice.Items.Cast<ComboBoxItem>().Single(c => Equals(c.Content, "Show extensions"));
            var key = TweakCatalog.All.Single(t => t.Id == "extensions").Setting; settings.Read(key).ShouldBe(UserSettingValue.Number(0));
            Layout(page); Click(page, "Undo"); settings.Read(key).Exists.ShouldBeFalse();
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        return Task.CompletedTask;
    });
    [Fact]
    public Task NoteEditorCancelsWithoutCreatingFrameAndPreviewResponds() => WidgetViewTests.OnSta(() =>
    {
        var original = new JObject { ["Title"] = "Original", ["Note"] = new JObject { ["Text"] = "Hello" } }; bool closed = false;
        var editor = new NoteEditor(original, "fixture") { Close = () => closed = true }; Layout(editor);
        Descendants<TextBox>(editor).First().Text = "Changed"; Descendants<ComboBox>(editor).First().SelectedItem = NoteColor.Lavender;
        Click(editor, "Cancel"); closed.ShouldBeTrue(); original["Title"]!.Value<string>().ShouldBe("Original");
        new NotesPlugin().CreateFrame("StickyNote").ShouldBeOfType<JObject>();
        Should.Throw<ArgumentException>(() => new NotesPlugin().CreateFrame("unknown")); return Task.CompletedTask;
    });
    [Theory]
    [InlineData("ThemeRecovery.json")]
    [InlineData("ThemePreferences.json")]
    [InlineData("WindowsTweaksUndo.json")]
    [InlineData("ThemeSettingsUndo.json.tmp")]
    public void PortableBackupsDoNotCarryMachineSpecificUndoOrStartup(string file) => FeatureDataPolicy.IsMachineLocalDesktopState(file).ShouldBeTrue();
    [Fact] public void LibraryFilesAndNotesRemainPortable() { FeatureDataPolicy.IsMachineLocalDesktopState("Themes/my.theme.json").ShouldBeFalse(); FeatureDataPolicy.IsMachineLocalDesktopState("frames.json").ShouldBeFalse(); }
    private static void Layout(FrameworkElement element) { element.Measure(new Size(1000, 800)); element.Arrange(new Rect(0, 0, 1000, 800)); element.UpdateLayout(); }
    private static void Click(DependencyObject root, string label) => Descendants<Button>(root).Single(b => Equals(b.Content, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T item) yield return item;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
