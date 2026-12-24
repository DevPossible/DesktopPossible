using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Desktop_Frames;
using Desktop_Frames.Themes;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class ThemeTests
{
    [Fact]
    public void StarterThemesAndEmptyLibrariesAreUsableWithoutCreatingFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), "DesktopPossible-absent-" + Guid.NewGuid());
        new ThemeLibrary(root).Read().ShouldBeEmpty(); Directory.Exists(root).ShouldBeFalse();
        var samples = ThemeLibrary.Samples(); samples.Length.ShouldBe(3);
        foreach (var theme in samples) theme.Validate(); samples.Select(s => s.Id).Distinct().Count().ShouldBe(3);
    }
    [Fact]
    public void AppearanceChangesContainOnlyChosenRolesAndComponents()
    {
        var theme = new ThemeDefinition { ApplyCursors = true, ApplySounds = true };
        theme.Cursors["Arrow"] = @"C:\cursor.cur"; theme.Sounds["SystemHand"] = "";
        var changes = ThemeAppearance.Changes(theme).ToArray(); changes.Length.ShouldBe(2);
        changes.ShouldAllBe(c => ThemeAppearance.Allowed(c.Setting));
        changes.Single(c => c.Setting.Name == "Arrow").Value.Data.ShouldBe(@"C:\cursor.cur");
        theme.ApplyCursors = false; ThemeAppearance.Changes(theme).Count().ShouldBe(1);
        ThemeAppearance.Allowed(new UserSetting(@"Software\Unknown", "Value")).ShouldBeFalse();
    }
    [Fact]
    public void BackgroundHostRejectsMalformedCommands()
    {
        BackgroundHost.ValidArguments(Array.Empty<string>()).ShouldBeFalse();
        BackgroundHost.ValidArguments(new[] { "--desktop-background-host", "arbitrary-pipe", "1" }).ShouldBeFalse();
        BackgroundHost.ValidArguments(new[] { "--desktop-background-host", "DesktopPossible.Background." + new string('a', 32), Environment.ProcessId.ToString() }).ShouldBeFalse();
        BackgroundHost.ValidArguments(new[] { "--desktop-background-host", "DesktopPossible.Background." + new string('a', 32), "1" }).ShouldBeTrue();
    }
    [Fact]
    public void VideoPlayerUsesLocalSourceAndCorrectPlaybackOptions()
    {
        string html = LiveBackground.VideoDocument(new BackgroundDefinition { Source = @"C:\Media\a b.mp4", Kind = BackgroundKind.Video, Fit = WallpaperFit.Fit, Volume = 20 });
        html.ShouldContain("object-fit:contain"); html.ShouldContain("v.volume=0.2"); html.ShouldContain("a%20b.mp4"); html.ShouldContain("muted"); html.ShouldContain("loop autoplay");
        html.ShouldNotContain(@"C:\Media");
    }
    [Fact]
    public void BackgroundOnlyHasNoAppearanceChanges()
    {
        var theme = new ThemeDefinition(); theme.Validate(); theme.BackgroundOnly.ShouldBeTrue(); ThemeAppearance.Changes(theme).ShouldBeEmpty();
        theme.ApplyColors = true; ThemeAppearance.Changes(theme).Count().ShouldBe(7); theme.BackgroundOnly.ShouldBeFalse();
        ThemeAppearance.Changes(theme).ShouldAllBe(c => ThemeAppearance.Allowed(c.Setting));
    }
    [Theory]
    [InlineData("#000000", 0u)]
    [InlineData("#FF0000", 255u)]
    [InlineData("#0000FF", 16711680u)]
    public void WindowsColorsUseBgr(string color, uint expected) => DesktopWallpaper.ColorRef(color).ShouldBe(expected);
    [Theory]
    [InlineData("red")]
    [InlineData("#ABC")]
    [InlineData("#12345678")]
    [InlineData("#GG0000")]
    public void InvalidColorsAreRejected(string color) => Should.Throw<ArgumentException>(() => ThemeDefinition.ValidateColor(color));
    [Theory]
    [InlineData("https://example.com/app", true)]
    [InlineData("http://example.com/", true)]
    [InlineData("file:///C:/a.html", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://user:password@example.com", false)]
    public void WebBackgroundAddressesAreBounded(string address, bool valid) => BackgroundDefinition.IsWeb(address).ShouldBe(valid);
    [Fact]
    public void InvalidFilesAndSettingsFailBeforeApplication()
    {
        Should.Throw<ArgumentException>(() => new BackgroundDefinition { Kind = BackgroundKind.Video, Source = @"C:\x.exe" }.Validate(false));
        Should.Throw<ArgumentException>(() => new BackgroundDefinition { Kind = BackgroundKind.Application, Source = @"\\server\x.exe" }.Validate(false));
        Should.Throw<ArgumentException>(() => new BackgroundDefinition { Kind = BackgroundKind.Slideshow }.Validate(false));
        Should.Throw<ArgumentException>(() => new BackgroundDefinition { IntervalSeconds = 9 }.Validate(false));
        Should.Throw<ArgumentException>(() => new BackgroundDefinition { Volume = 101 }.Validate(false));
        Should.Throw<ArgumentException>(() => new ThemeDefinition { Id = "../escape" }.Validate());
        Should.Throw<ArgumentException>(() => new ThemeDefinition { Cursors = new() { ["BadRole"] = @"C:\a.cur" } }.Validate());
        Should.Throw<ArgumentException>(() => new ThemeDefinition { Sounds = new() { ["SystemHand"] = @"C:\a.exe" } }.Validate());
        Should.Throw<ArgumentException>(() => new ThemeDefinition { FontSize = 25 }.Validate());
    }
    [Fact]
    public void ThemeCopyDoesNotShareMutableComponents()
    {
        var theme = new ThemeDefinition(); theme.Sounds["SystemHand"] = ""; theme.Background.Slides.Add(@"C:\x.png");
        var copy = theme.Copy(); copy.Sounds.Clear(); copy.Background.Slides.Clear(); theme.Sounds.Count.ShouldBe(1); theme.Background.Slides.Count.ShouldBe(1);
    }
    [Fact]
    public void NativeThemeImportReadsDataAndIgnoresExecutableFields()
    {
        var theme = WindowsThemeImport.Parse("""
            [Theme]
            DisplayName=My desktop
            [Control Panel\Desktop]
            Wallpaper=wall.png
            WallpaperStyle=6
            SCRNSAVE.EXE=evil.exe
            [Control Panel\Colors]
            Background=12 34 56
            [Control Panel\Cursors]
            Arrow=arrow.cur
            [AppEvents\Schemes\Apps\.Default\SystemHand\.Current]
            DefaultValue=error.wav
            [VisualStyles]
            AppMode=Dark
            Path=unsigned.msstyles
            """, @"C:\Themes");
        theme.Name.ShouldBe("My desktop"); theme.Background.Source.ShouldBe(@"C:\Themes\wall.png"); theme.Background.Fit.ShouldBe(WallpaperFit.Fit);
        theme.Background.Color.ShouldBe("#0C2238"); theme.ApplyCursors.ShouldBeTrue(); theme.ApplySounds.ShouldBeTrue(); theme.ApplyColors.ShouldBeTrue();
        theme.Background.Kind.ShouldBe(BackgroundKind.Image); theme.Cursors["Arrow"].ShouldBe(@"C:\Themes\arrow.cur");
    }
    [Fact]
    public void ThemeLibraryPreservesBrokenFilesAndCreatesNewIdentityOnImport()
    {
        InDirectory(root =>
        {
            var library = new ThemeLibrary(root); var theme = new ThemeDefinition { Name = "Original" }; library.Save(theme);
            string export = Path.Combine(root, "export.json"); ThemeLibrary.Export(theme, export); var imported = library.Import(export); imported.Id.ShouldNotBe(theme.Id);
            File.WriteAllText(Path.Combine(root, "broken.theme.json"), "invalid"); var errors = new List<string>(); library.Read(errors).Count.ShouldBe(2); errors.Count.ShouldBe(1);
            File.ReadAllText(Path.Combine(root, "broken.theme.json")).ShouldBe("invalid"); library.Delete(imported); library.Read().Count.ShouldBe(1);
        });
    }
    [Fact]
    public async Task BackgroundOnlyApplyDoesNotMutateFontsSoundsCursorsOrColors()
    {
        await InEngine(async (engine, wallpaper, fonts, settings, live, root) =>
        {
            var theme = new ThemeDefinition { ApplyColors = true, ApplyFonts = true, ApplySounds = true, ApplyCursors = true };
            theme.Sounds["SystemHand"] = "";
            await engine.Apply(theme, true, _ => throw new Exception("Unexpected process approval"));
            fonts.Applies.ShouldBe(0); fonts.Reads.ShouldBe(0); settings.Writes.ShouldBe(0); wallpaper.Applies.ShouldBe(1); live.Starts.ShouldBe(1);
            engine.Preferences().Active!.BackgroundOnly.ShouldBeTrue(); engine.Status.ShouldContain("background only");
        });
    }
    [Fact]
    public async Task FullThemeRestoresOriginalWindowsSettings()
    {
        await InEngine(async (engine, wallpaper, fonts, settings, live, root) =>
        {
            var theme = new ThemeDefinition { ApplyColors = true, ApplyFonts = true }; theme.ApplySounds = true; theme.Sounds["SystemHand"] = "";
            await engine.Apply(theme, false, _ => true); fonts.Applies.ShouldBe(1); settings.Writes.ShouldBe(8); engine.SetResume(true);
            engine.Restore(); wallpaper.Restores.ShouldBe(1); fonts.Restores.ShouldBe(1); settings.Values.Values.ShouldAllBe(v => !v.Exists);
            engine.Preferences().Active.ShouldBeNull(); engine.Preferences().ResumeBackground.ShouldBeFalse();
        });
    }
    [Fact]
    public async Task FailedBackgroundRollsBackCompletedAppearanceChanges()
    {
        await InEngine(async (engine, wallpaper, fonts, settings, live, root) =>
        {
            wallpaper.FailApply = true;
            await Should.ThrowAsync<InvalidOperationException>(() => engine.Apply(new ThemeDefinition { ApplyColors = true, ApplyFonts = true }, false, _ => true));
            fonts.Restores.ShouldBe(1); wallpaper.Restores.ShouldBe(1); settings.Values.Values.ShouldAllBe(v => !v.Exists);
            engine.Preferences().Active.ShouldBeNull(); engine.Status.ShouldContain("restored");
        });
    }
    [Fact]
    public async Task DeclinedApplicationDoesNotChangeDesktopOrLaunchProcess()
    {
        await InEngine(async (engine, wallpaper, fonts, settings, live, root) =>
        {
            string executable = Path.Combine(root, "fixture.exe"); File.WriteAllText(executable, "Not executable, never launched");
            await engine.Apply(new ThemeDefinition { Background = new() { Kind = BackgroundKind.Application, Source = executable } }, false, _ => false);
            wallpaper.Applies.ShouldBe(0); live.Starts.ShouldBe(0); settings.Writes.ShouldBe(0);
        });
    }
    [Fact]
    public async Task AppBackgroundNeverAutoLaunchesAfterRestart()
    {
        await InEngine(async (engine, wallpaper, fonts, settings, live, root) =>
        {
            engine.SetResume(true); var prefs = engine.Preferences(); prefs.Active = new ThemeDefinition { Background = new() { Kind = BackgroundKind.Application, Source = @"C:\fixture.exe" } };
            FeatureJson.Write(Path.Combine(root, "ThemePreferences.json"), prefs); await engine.Resume(); live.Starts.ShouldBe(0); engine.Status.ShouldContain("Choose Apply");
        });
    }
    [Fact]
    public async Task ThemeRestoreProtectsExternalRegistryChangesBeforeAnyUndo()
    {
        await InEngine(async (engine, wallpaper, fonts, settings, live, root) =>
        {
            var theme = new ThemeDefinition { ApplyColors = true }; await engine.Apply(theme, false, _ => true);
            var key = ThemeAppearance.Changes(theme).First().Setting; settings.Write(key, UserSettingValue.Number(72));
            Should.Throw<InvalidOperationException>(engine.Restore); wallpaper.Restores.ShouldBe(0); settings.Read(key).ShouldBe(UserSettingValue.Number(72));
        });
    }
    [Fact]
    public void LiveBackgroundBoundsHandleNegativeMonitorOrigins()
    {
        LiveBackground.Bounds(new[] { new WallpaperMonitor("left", -1920, 0, 1920, 1080), new WallpaperMonitor("right", 0, -200, 2560, 1440) }).ShouldBe(new WallpaperMonitor("", -1920, -200, 4480, 1440));
        Should.Throw<ArgumentException>(() => LiveBackground.Bounds(Array.Empty<WallpaperMonitor>()));
    }
    private static void InDirectory(Action<string> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "DesktopPossible-theme-test-" + Guid.NewGuid()); Directory.CreateDirectory(root);
        try { test(root); } finally { Directory.Delete(root, true); }
    }
    private static async Task InEngine(Func<ThemeEngine, FakeWallpaper, FakeFonts, FakeSettings, FakeLive, string, Task> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "DesktopPossible-theme-test-" + Guid.NewGuid()); Directory.CreateDirectory(root);
        var wallpaper = new FakeWallpaper(); var fonts = new FakeFonts(); var settings = new FakeSettings(); var live = new FakeLive();
        using var engine = new ThemeEngine(wallpaper, fonts, settings, live, root, () => { });
        try { await test(engine, wallpaper, fonts, settings, live, root); } finally { Directory.Delete(root, true); }
    }
    private sealed class FakeWallpaper : IWallpaper
    {
        public int Applies, Restores; public bool FailApply;
        public WallpaperMonitor[] Monitors() => new[] { new WallpaperMonitor("monitor", 0, 0, 1920, 1080) };
        public WallpaperSnapshot Capture() => new() { Color = 12, Enabled = true, Images = new() { ["monitor"] = @"C:\before.png" } };
        public void Apply(BackgroundDefinition background) { Applies++; if (FailApply) throw new InvalidOperationException("Fixture failure"); }
        public void Restore(WallpaperSnapshot snapshot) { snapshot.Color.ShouldBe(12u); Restores++; }
        public void Dispose() { }
    }
    private sealed class FakeFonts : ISystemFonts
    {
        public int Reads, Applies, Restores; public FontSnapshot Capture() { Reads++; return new(); }
        public void Apply(string family, int points) => Applies++; public void Restore(FontSnapshot snapshot) => Restores++;
    }
    private sealed class FakeSettings : IUserSettings
    {
        public Dictionary<UserSetting, UserSettingValue> Values = new(); public int Writes;
        public UserSettingValue Read(UserSetting setting) => Values.TryGetValue(setting, out var v) ? v : new(false, Microsoft.Win32.RegistryValueKind.String, "", false);
        public void Write(UserSetting setting, UserSettingValue value) { Writes++; Values[setting] = value; }
    }
    private sealed class FakeLive : ILiveBackground
    {
        public int Starts, Stops; public Task Start(BackgroundDefinition definition, WallpaperMonitor[] monitors) { Starts++; return Task.CompletedTask; }
        public void Stop() => Stops++; public void Dispose() { }
    }
}
