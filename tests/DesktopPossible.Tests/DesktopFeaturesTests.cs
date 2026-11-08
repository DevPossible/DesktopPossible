using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Desktop_Frames;
using Desktop_Frames.Notes;
using Desktop_Frames.Capture;
using Desktop_Frames.Tweaks;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class DesktopFeaturesTests
{
    [Fact]
    public void NoteRoundTripPreservesUnicodeChecklistAndReminder()
    {
        var note = new NoteSettings { Text = "Milk\n[x] Already done\n世界", Checklist = true, Color = NoteColor.Sky, Reminder = DateTimeOffset.Parse("2026-11-08T12:00:00Z") };
        note.Check(0, true); var frame = new JObject { ["Unrelated"] = 42 }; note.Apply(frame, " Shopping ");
        var saved = NoteSettings.Read(frame); saved.Lines().Select(l => l.Done).ShouldBe(new[] { true, true, false });
        saved.Reminder.ShouldBe(note.Reminder); saved.Text.ShouldContain("世界"); frame["Unrelated"]!.Value<int>().ShouldBe(42); frame["Title"]!.Value<string>().ShouldBe("Shopping");
        saved.Check(1, false); saved.Lines().ElementAt(1).Done.ShouldBeFalse();
    }
    [Fact]
    public void NoteReminderFiresOnceUntilRescheduled()
    {
        var now = DateTimeOffset.Parse("2026-11-08T12:00:00Z"); var note = new NoteSettings(); note.IsDue(now).ShouldBeFalse();
        note.Reminder = now.AddMinutes(1); note.IsDue(now).ShouldBeFalse(); note.IsDue(now.AddMinutes(1)).ShouldBeTrue();
        note.DismissedReminder = note.Reminder; note.IsDue(now.AddDays(1)).ShouldBeFalse(); note.Reminder = now.AddMinutes(5); note.IsDue(now.AddDays(1)).ShouldBeTrue();
    }
    [Theory][InlineData(9)][InlineData(49)] public void NoteRejectsInvalidTextSizes(int size) => Should.Throw<ArgumentException>(() => new NoteSettings { FontSize = size }.Validate());
    [Fact]
    public void NotesRejectInvalidVersionsAndOversizeTextWithoutMutatingFrame()
    {
        var frame = new JObject(); Should.Throw<ArgumentException>(() => new NoteSettings { Text = new string('x', 100001) }.Apply(frame, "Note")); frame.Count.ShouldBe(0);
        Should.Throw<ArgumentException>(() => new NoteSettings { Version = 2 }.Validate());
        Should.Throw<ArgumentException>(() => new NoteSettings { Color = (NoteColor)99 }.Validate());
        Should.Throw<ArgumentException>(() => new NoteSettings().Apply(frame, " "));
        Should.Throw<ArgumentOutOfRangeException>(() => new NoteSettings().Check(-1, true));
    }
    [Theory]
    [InlineData(10, 20, 100, 150, 20, 40, 180, 260)]
    [InlineData(100, 150, 10, 20, 20, 40, 180, 260)]
    [InlineData(-10, -20, 1000, 1000, 0, 0, 400, 400)]
    public void CaptureCropMapsPixelsAndClamps(double x1, double y1, double x2, double y2, int x, int y, int w, int h) =>
        CaptureService.CropBounds(x1, y1, x2, y2, 200, 200, 400, 400).ShouldBe(new Int32Rect(x, y, w, h));
    [Fact]
    public void CaptureRejectsEmptyAndInvalidSelection()
    {
        Should.Throw<ArgumentException>(() => CaptureService.CropBounds(10, 10, 10, 100, 200, 200, 400, 400));
        Should.Throw<ArgumentException>(() => CaptureService.CropBounds(0, 0, 10, 10, double.NaN, 200, 400, 400));
        Should.Throw<ArgumentException>(() => CaptureService.CropBounds(double.NaN, 0, 10, 10, 200, 200, 400, 400));
    }
    [Fact]
    public Task CapturePngRoundTripsAndRejectsWrongExtension() => WidgetViewTests.OnSta(() =>
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".png");
        try
        {
            var bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 0, 0, 0, 255 }, 8);
            CaptureService.SavePng(bitmap, path); using var stream = File.OpenRead(path); var result = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            result.PixelWidth.ShouldBe(2); result.PixelHeight.ShouldBe(2);
            Should.Throw<ArgumentException>(() => CaptureService.SavePng(bitmap, path + ".jpg"));
        }
        finally { File.Delete(path); }
        return Task.CompletedTask;
    });
    [Fact]
    public void TweaksHaveUniqueSettingsAndBuildGates()
    {
        TweakCatalog.All.Select(t => t.Id).Distinct().Count().ShouldBe(TweakCatalog.All.Count);
        TweakCatalog.All.Select(t => t.Setting).Distinct().Count().ShouldBe(TweakCatalog.All.Count);
        var alignment = TweakCatalog.All.Single(t => t.Id == "alignment"); TweakCatalog.Supported(alignment, 19045).ShouldBeFalse(); TweakCatalog.Supported(alignment, 22631).ShouldBeTrue();
        TweakCatalog.Describe(alignment, UserSettingValue.Number(0)).ShouldBe("Left"); TweakCatalog.Allowed(new("NotAllowed", "x")).ShouldBeFalse();
    }
    [Fact]
    public void JournalPersistsOriginalAcrossRepeatedChangesAndRestoresMissingValue()
    {
        InJournal((journal, settings, setting, path) =>
        {
            var before = settings.Read(setting); journal.Apply(setting, UserSettingValue.Number(1)); journal.Apply(setting, UserSettingValue.Number(2));
            new UserSettingsJournal(settings, path, _ => true).Changes().Single().Before.ShouldBe(before);
            journal.Undo(setting).ShouldBeTrue(); settings.Read(setting).ShouldBe(before); journal.Changes().ShouldBeEmpty(); journal.Undo(setting).ShouldBeFalse();
        });
    }
    [Fact]
    public void JournalProtectsExternalEditsAndSupportsForget()
    {
        InJournal((journal, settings, setting, _) =>
        {
            journal.Apply(setting, UserSettingValue.Number(1)); settings.Write(setting, UserSettingValue.Number(8));
            Should.Throw<InvalidOperationException>(() => journal.Undo(setting)); Should.Throw<InvalidOperationException>(() => journal.Apply(setting, UserSettingValue.Number(2)));
            settings.Read(setting).ShouldBe(UserSettingValue.Number(8)); journal.Forget(setting); journal.Changes().ShouldBeEmpty();
        });
    }
    [Fact]
    public void JournalRetainsRecoveryWhenNativeWriteFails()
    {
        InJournal((journal, settings, setting, _) =>
        {
            settings.FailWrite = true; Should.Throw<IOException>(() => journal.Apply(setting, UserSettingValue.Number(1))); journal.Changes().Count.ShouldBe(1);
            settings.FailWrite = false; journal.Undo(setting).ShouldBeTrue(); journal.Changes().ShouldBeEmpty();
        });
    }
    [Fact]
    public void JournalRejectsMalformedOrUnapprovedRecoveryData()
    {
        InJournal((journal, settings, setting, path) =>
        {
            journal.Apply(setting, UserSettingValue.Number(1)); Should.Throw<InvalidDataException>(() => new UserSettingsJournal(settings, path, _ => false).Changes());
            File.WriteAllText(path, "broken"); Should.Throw<Newtonsoft.Json.JsonException>(() => journal.Apply(setting, UserSettingValue.Number(2))); File.ReadAllText(path).ShouldBe("broken");
        });
    }
    private static void InJournal(Action<UserSettingsJournal, FakeSettings, UserSetting, string> test)
    {
        string directory = Path.Combine(Path.GetTempPath(), "DesktopPossible-test-" + Guid.NewGuid()); string path = Path.Combine(directory, "undo.json");
        var settings = new FakeSettings(); var setting = new UserSetting("Fixture", "Value");
        try { test(new(settings, path, s => s == setting), settings, setting, path); }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
    public sealed class FakeSettings : IUserSettings
    {
        private readonly Dictionary<UserSetting, UserSettingValue> _values = new(); public bool FailWrite;
        public UserSettingValue Read(UserSetting setting) => _values.TryGetValue(setting, out var value) ? value : new(false, Microsoft.Win32.RegistryValueKind.String, "", false);
        public void Write(UserSetting setting, UserSettingValue value) { if (FailWrite) throw new IOException(); _values[setting] = value; }
    }
}
