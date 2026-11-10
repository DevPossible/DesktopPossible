using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Desktop_Frames;
using Desktop_Frames.Tweaks;
using NSubstitute;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

[Collection("Plugin options")]
public class TweakSettingsUiTests
{
    [Fact]
    public Task OpeningAndFilteringShowsActualChoicesWithoutWriting() => WidgetViewTests.OnSta(() =>
    {
        using var fixture = new Fixture(settings =>
        {
            foreach (var tweak in TweakCatalog.All) settings.Write(tweak.Setting, tweak.Choices.Last().Value);
        });
        foreach (var tweak in TweakCatalog.All) fixture.Selected(tweak.Id).ShouldBe(tweak.Choices.Last().Label);
        fixture.Search("File name extensions"); fixture.Choice("extensions").ShouldNotBeNull();
        File.Exists(fixture.Path).ShouldBeFalse(); fixture.Notifications.ShouldBe(0);
        fixture.Search("a setting that does not exist");
        Descendants<TextBlock>(fixture.Page).Any(t => t.Text.StartsWith("No matching settings")).ShouldBeTrue();
        return Task.CompletedTask;
    });

    [Fact]
    public Task MissingAndUnrecognizedValuesAreNotMisrepresentedAsTheFirstChoice() => WidgetViewTests.OnSta(() =>
    {
        using var fixture = new Fixture(s => s.Write(Setting("alignment"), UserSettingValue.Number(99)));
        fixture.Selected("extensions").ShouldBe("Windows default");
        fixture.Selected("alignment").ShouldBe("Custom Windows value");
        ((ComboBoxItem)fixture.Choice("alignment").SelectedItem).IsEnabled.ShouldBeFalse();
        File.Exists(fixture.Path).ShouldBeFalse(); fixture.Notifications.ShouldBe(0);
        return Task.CompletedTask;
    });

    [Fact]
    public Task DirectChangesAndDefaultResetKeepTheOriginalValueForUndo() => WidgetViewTests.OnSta(() =>
    {
        using var fixture = new Fixture(s => s.Write(Setting("extensions"), UserSettingValue.Number(0)));
        fixture.Search("File name extensions"); fixture.Select("extensions", "Hide extensions");
        fixture.Settings.Read(Setting("extensions")).ShouldBe(UserSettingValue.Number(1));
        fixture.Select("extensions", "Windows default"); fixture.Settings.Read(Setting("extensions")).Exists.ShouldBeFalse();
        fixture.Undo(); fixture.Settings.Read(Setting("extensions")).ShouldBe(UserSettingValue.Number(0));
        fixture.Selected("extensions").ShouldBe("Show extensions"); fixture.Notifications.ShouldBe(3);
        fixture.Journal.Changes().ShouldBeEmpty();
        return Task.CompletedTask;
    });

    [Fact]
    public Task FailedWriteRestoresVisibleSelectionAndKeepsRecoverableUndo() => WidgetViewTests.OnSta(() =>
    {
        using var fixture = new Fixture(s => s.Write(Setting("extensions"), UserSettingValue.Number(0)));
        fixture.Search("File name extensions"); fixture.Settings.FailWrite = true;
        fixture.Select("extensions", "Hide extensions");
        fixture.Selected("extensions").ShouldBe("Show extensions"); fixture.Notifications.ShouldBe(0);
        fixture.Settings.Read(Setting("extensions")).ShouldBe(UserSettingValue.Number(0));
        fixture.Journal.Changes().Count.ShouldBe(1);
        Descendants<TextBlock>(fixture.Page).Any(t => t.Text.Contains("could not be completed")).ShouldBeTrue();
        fixture.Settings.FailWrite = false; fixture.Undo(); fixture.Journal.Changes().ShouldBeEmpty();
        return Task.CompletedTask;
    });

    [Fact]
    public Task ExternalEditsArePreservedOnUndoAndSubsequentSelections() => WidgetViewTests.OnSta(() =>
    {
        using var fixture = new Fixture(); fixture.Search("File name extensions");
        fixture.Select("extensions", "Show extensions"); fixture.Settings.Write(Setting("extensions"), UserSettingValue.Number(99));
        fixture.Undo(); fixture.Selected("extensions").ShouldBe("Custom Windows value");
        fixture.Select("extensions", "Hide extensions");
        fixture.Settings.Read(Setting("extensions")).ShouldBe(UserSettingValue.Number(99)); fixture.Notifications.ShouldBe(1);
        fixture.Selected("extensions").ShouldBe("Custom Windows value"); fixture.Journal.Changes().Count.ShouldBe(1);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ExperimentalCancellationResetsSelectionAndDefaultDoesNotPrompt() => WidgetViewTests.OnSta(() =>
    {
        bool accept = false; int prompts = 0;
        using var fixture = new Fixture(confirm: _ => { prompts++; return accept; });
        fixture.Select("classic-menu", "Use classic context menu"); fixture.Selected("classic-menu").ShouldBe("Windows default");
        File.Exists(fixture.Path).ShouldBeFalse(); fixture.Notifications.ShouldBe(0);
        accept = true; fixture.Select("classic-menu", "Use classic context menu"); fixture.Settings.Read(Setting("classic-menu")).ShouldBe(UserSettingValue.Text(""));
        fixture.Select("classic-menu", "Windows default"); fixture.Settings.Read(Setting("classic-menu")).Exists.ShouldBeFalse();
        prompts.ShouldBe(2); fixture.Notifications.ShouldBe(2);
        return Task.CompletedTask;
    });

    [Fact]
    public Task UnsupportedChoicesRemainDisabledAndDoNotWrite() => WidgetViewTests.OnSta(() =>
    {
        using var fixture = new Fixture(build: 19045);
        foreach (string id in new[] { "alignment", "compact", "classic-menu" })
        {
            var choice = fixture.Choice(id); choice.IsEnabled.ShouldBeFalse(); choice.SelectedIndex = 1;
            fixture.Settings.Read(Setting(id)).Exists.ShouldBeFalse();
        }
        File.Exists(fixture.Path).ShouldBeFalse(); fixture.Notifications.ShouldBe(0);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ReadFailureDisablesTheControlWithoutInventingAValue() => WidgetViewTests.OnSta(() =>
    {
        var settings = Substitute.For<IUserSettings>();
        settings.Read(Arg.Any<UserSetting>()).Returns(_ => throw new IOException("fixture read failure"));
        var page = new TweaksPage(settings, System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid() + ".json"), 22631, () => { });
        page.Refresh(); page.Measure(new Size(900, 800)); page.Arrange(new Rect(0, 0, 900, 800)); page.UpdateLayout();
        foreach (var choice in Descendants<ComboBox>(page).Where(c => c.Tag is string))
        {
            choice.IsEnabled.ShouldBeFalse(); choice.SelectedItem.ShouldBeNull();
        }
        Descendants<TextBlock>(page).Any(t => t.Text.Contains("could not be read")).ShouldBeTrue();
        settings.DidNotReceive().Write(Arg.Any<UserSetting>(), Arg.Any<UserSettingValue>());
        return Task.CompletedTask;
    });

    [Fact]
    public Task NotificationFailureDoesNotMisreportASavedSettingAsUnsaved() => WidgetViewTests.OnSta(() =>
    {
        using var fixture = new Fixture(notify: () => throw new InvalidOperationException("fixture notification failure"));
        fixture.Select("extensions", "Show extensions");
        fixture.Selected("extensions").ShouldBe("Show extensions"); fixture.Settings.Read(Setting("extensions")).ShouldBe(UserSettingValue.Number(0));
        fixture.Journal.Changes().Count.ShouldBe(1);
        Descendants<TextBlock>(fixture.Page).Any(t => t.Text.Contains("saved.") && t.Text.Contains("could not refresh")).ShouldBeTrue();
        return Task.CompletedTask;
    });

    [Fact]
    public Task NarrowRowsKeepTheSettingAndSelectionWithinTheViewport() => WidgetViewTests.OnSta(() =>
    {
        using var fixture = new Fixture(); fixture.Search("File name extensions");
        fixture.Layout(480, 600);
        var choice = fixture.Choice("extensions");
        var bounds = choice.TransformToAncestor(fixture.Page).TransformBounds(new Rect(choice.RenderSize));
        bounds.Left.ShouldBeGreaterThanOrEqualTo(0); bounds.Right.ShouldBeLessThanOrEqualTo(480); bounds.Bottom.ShouldBeLessThanOrEqualTo(600);
        choice.ActualWidth.ShouldBeGreaterThan(180);
        return Task.CompletedTask;
    });

    private static UserSetting Setting(string id) => TweakCatalog.All.Single(t => t.Id == id).Setting;
    private sealed class Fixture : IDisposable
    {
        private readonly string _root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DesktopPossible-tweaks-ui-" + Guid.NewGuid());
        public string Path => System.IO.Path.Combine(_root, "undo.json");
        public DesktopFeaturesTests.FakeSettings Settings { get; } = new();
        public UserSettingsJournal Journal => new(Settings, Path, TweakCatalog.Allowed);
        public TweaksPage Page { get; }
        public int Notifications { get; private set; }
        public Fixture(Action<DesktopFeaturesTests.FakeSettings>? seed = null, int build = 22631, Func<TweakDefinition, bool>? confirm = null, Action? notify = null)
        {
            seed?.Invoke(Settings);
            Page = new TweaksPage(Settings, Path, build, () => { Notifications++; notify?.Invoke(); }, confirm ?? (_ => true)); Page.Refresh(); Layout();
        }
        public ComboBox Choice(string id) => Descendants<ComboBox>(Page).Single(c => Equals(c.Tag, id));
        public string Selected(string id) => (string)((ComboBoxItem)Choice(id).SelectedItem).Content;
        public void Select(string id, string label) { var choice = Choice(id); choice.SelectedItem = choice.Items.Cast<ComboBoxItem>().Single(c => Equals(c.Content, label)); Layout(); }
        public void Search(string text) { Descendants<TextBox>(Page).Single(t => t.TemplatedParent is not ComboBox).Text = text; Layout(); }
        public void Undo() { Descendants<Button>(Page).Single(b => Equals(b.Content, "Undo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(); }
        public void Layout(double width = 900, double height = 800) { Page.Measure(new Size(width, height)); Page.Arrange(new Rect(0, 0, width, height)); Page.UpdateLayout(); }
        public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T value) yield return value;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(parent, i))) yield return child;
    }
}
