using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Desktop_Frames;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

[Collection("Plugin options")]
public class WhatsNewTests
{
    [Theory]
    [InlineData(true, "", "1.0.0", true)]
    [InlineData(true, null, "1.0.0", true)]
    [InlineData(true, "1.0.0", "1.1.0", true)]
    [InlineData(true, "1.0.0", "1.0.0", false)]
    [InlineData(false, "", "1.0.0", false)]
    [InlineData(false, "1.0.0", "2.0.0", false)]
    [InlineData(true, "1.0.0+abc", "1.0.0+def", false)]
    [InlineData(true, "1.0.0-rc.1", "1.0.0-rc.2", true)]
    [InlineData(true, "1.0.0-rc.1", "1.0.0", true)]
    [InlineData(true, " 1.0.0 ", "1.0.0", false)]
    [InlineData(true, "1.0.0", "", false)]
    public void VersionGate(bool enabled, string? previous, string current, bool expected) => WhatsNew.ShouldShow(enabled, previous, current).ShouldBe(expected);

    [Fact]
    public void StartupRunsOnlyOnceAndRemembersOptedOutVersions()
    {
        var startup = new WhatsNewStartup(); int shown = 0, writes = 0; string seen = "";
        void Remember(string version) { writes++; seen = version; }
        startup.Run("1.0.0+build", true, seen, Remember, () => shown++);
        seen.ShouldBe("1.0.0"); shown.ShouldBe(1); writes.ShouldBe(1);
        startup.Run("1.0.0", true, "", Remember, () => shown++); shown.ShouldBe(1); writes.ShouldBe(1);
        new WhatsNewStartup().Run("1.0.0", true, seen, Remember, () => shown++); shown.ShouldBe(1);
        new WhatsNewStartup().Run("2.0.0", false, seen, Remember, () => shown++); seen.ShouldBe("2.0.0"); shown.ShouldBe(1);
        new WhatsNewStartup().Run("2.0.0", true, seen, Remember, () => shown++); shown.ShouldBe(1);
        new WhatsNewStartup().Run("3.0.0", true, seen, Remember, () => shown++); shown.ShouldBe(2);
    }
    [Fact]
    public void FullChangelogIsEmbeddedAndMatchesShippedFile()
    {
        string embedded = WhatsNew.ReadChangelog(); embedded.ShouldContain("# Changelog"); embedded.ShouldContain("## [Unreleased]");
        embedded.ShouldBe(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "CHANGELOG.md")));
        WhatsNew.CurrentVersion.ShouldNotBeNullOrWhiteSpace(); WhatsNew.CurrentVersion.ShouldNotContain("+"); WhatsNew.NormalizeVersion(null).ShouldBeEmpty();
    }
    [Fact]
    public Task ChangelogRendersEverySectionAsSafeNativeContent() => WidgetViewTests.OnSta(() =>
    {
        var doc = ChangelogDocument.Create("# Release\n\n## New\n- **Feature** with `code` and [docs](https://example.com)\n  continued\n\n```html\n<script>alert(1)</script>\n```\n\n## Old\nStill included.\n[jump](javascript:alert)\n");
        string text = new TextRange(doc.ContentStart, doc.ContentEnd).Text;
        text.ShouldContain("Feature with code and docs continued"); text.ShouldContain("<script>alert(1)</script>"); text.ShouldContain("Old"); text.ShouldContain("Still included.");
        var links = doc.Blocks.OfType<Paragraph>().SelectMany(p => p.Inlines.OfType<Hyperlink>()).ToArray(); links.Length.ShouldBe(1); links[0].NavigateUri.Scheme.ShouldBe("https");
        text.ShouldContain("javascript:alert");
        var empty = ChangelogDocument.Create(""); empty.Blocks.Count.ShouldBe(0);
        return Task.CompletedTask;
    });
    [Fact]
    public Task GeneralAndDialogCheckboxesStayInSyncAndPersist() => WidgetViewTests.OnSta(() =>
    {
        string root = Path.Combine(Path.GetTempPath(), "whats-new-tests-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var pathField = typeof(SettingsManager).GetField("_activeOptionsPath", BindingFlags.NonPublic | BindingFlags.Static)!; var previousPath = pathField.GetValue(null);
        bool enabled = SettingsManager.ShowWhatsNewOnUpdate; string seen = SettingsManager.LastWhatsNewVersion;
        var general = new WhatsNewPreferenceCheckBox(); int closed = 0;
        var dialog = new WhatsNewContent("1.2.3", "# Changes\nFull history", () => closed++);
        try
        {
            pathField.SetValue(null, Path.Combine(root, "MasterOptions.json")); SettingsManager.ShowWhatsNewOnUpdate = true;
            general.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); dialog.Preference.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            general.IsChecked.ShouldBe(true); dialog.Preference.IsChecked.ShouldBe(true);
            dialog.Preference.IsChecked = false; dialog.Preference.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent)); general.IsChecked.ShouldBe(false);
            JObject.Parse(File.ReadAllText(Path.Combine(root, "MasterOptions.json")))["ShowWhatsNewOnUpdate"]!.Value<bool>().ShouldBeFalse();
            general.IsChecked = true; general.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent)); dialog.Preference.IsChecked.ShouldBe(true);
            dialog.Children.OfType<DockPanel>().Single().Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); closed.ShouldBe(1);
            new TextRange(dialog.Changelog.Document.ContentStart, dialog.Changelog.Document.ContentEnd).Text.ShouldContain("Full history");
        }
        finally
        {
            general.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent)); dialog.Preference.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            SettingsManager.ShowWhatsNewOnUpdate = enabled; SettingsManager.LastWhatsNewVersion = seen; pathField.SetValue(null, previousPath); Directory.Delete(root, true);
        }
        return Task.CompletedTask;
    });
    [Fact]
    public void OlderSettingsDefaultToEnabledAndSavedPreferenceRoundTrips()
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        var read = typeof(SettingsManager).GetMethod("ApplyJsonToProperties", flags)!;
        var write = typeof(SettingsManager).GetMethod("GetCurrentPropertiesAsObject", flags)!;
        var original = JObject.FromObject(write.Invoke(null, null)!);
        try
        {
            read.Invoke(null, new object[] { new JObject() }); SettingsManager.ShowWhatsNewOnUpdate.ShouldBeTrue(); SettingsManager.LastWhatsNewVersion.ShouldBeEmpty();
            SettingsManager.ShowWhatsNewOnUpdate = false; SettingsManager.LastWhatsNewVersion = "1.2.3-rc.1";
            var saved = JObject.FromObject(write.Invoke(null, null)!); read.Invoke(null, new object[] { new JObject() }); read.Invoke(null, new object[] { saved });
            SettingsManager.ShowWhatsNewOnUpdate.ShouldBeFalse(); SettingsManager.LastWhatsNewVersion.ShouldBe("1.2.3-rc.1");
        }
        finally { read.Invoke(null, new object[] { original }); }
    }
}
