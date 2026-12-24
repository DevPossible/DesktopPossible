using System;
using System.Collections.Generic;
using System.IO;
using Desktop_Frames;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class DesktopMigrationRecoveryTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "dp-migration-recovery-" + Guid.NewGuid().ToString("N"));

    public DesktopMigrationRecoveryTests() => Directory.CreateDirectory(_temp);
    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private void WriteHistory(string root, string stamp, params JObject[] entries)
    {
        string dir = Path.Combine(root, "Backups");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"Desktop migration {stamp}.json"), new JArray(entries).ToString());
    }

    private static JObject Move(string source, string dest) => new() { ["Source"] = source, ["Dest"] = dest, ["CopyFile"] = true };
    private static JObject Item(string path) => new() { ["Filename"] = path, ["GridCol"] = 3, ["DisplayName"] = "My document" };

    [Fact]
    public void StalePortableProfile_UsesInstalledMigrationRecord_AndPreservesItemsAndTabs()
    {
        string portable = Path.Combine(_temp, "portable");
        string installed = Path.Combine(_temp, "installed");
        string old = Path.Combine(_temp, "store", "report.pdf");
        string dest = Path.Combine(_temp, "report (1).pdf");
        File.WriteAllText(dest, "original document");
        WriteHistory(installed, "2026-10-19 214714", Move(old, dest));
        var frame = new JObject
        {
            ["ItemsType"] = "Data",
            ["Items"] = new JArray(Item(old)),
            ["Tabs"] = new JArray(new JObject { ["Items"] = new JArray(Item(old)) })
        };
        var expected = (JObject)frame.DeepClone();
        expected["Items"]![0]!["Filename"] = dest;
        expected["Tabs"]![0]!["Items"]![0]!["Filename"] = dest;

        var history = DesktopMigrationRecovery.LoadHistory(new[] { portable, installed });
        DesktopMigrationRecovery.RepairFrames(new[] { frame }, history, File.Exists).ShouldBe(2);

        JToken.DeepEquals(frame, expected).ShouldBeTrue();
        File.ReadAllText(dest).ShouldBe("original document");
        File.Exists(old).ShouldBeFalse();
        DesktopMigrationRecovery.RepairFrames(new[] { frame }, history, File.Exists).ShouldBe(0);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void ExistingSourceOrMissingDestination_IsNeverRepointed(bool sourceExists, bool destExists)
    {
        var frame = new JObject { ["ItemsType"] = "Data", ["Items"] = new JArray(Item("source")) };
        var history = new Dictionary<string, string> { ["source"] = "dest" };
        DesktopMigrationRecovery.RepairFrames(new[] { frame }, history,
            p => p == "source" ? sourceExists : destExists).ShouldBe(0);
        frame["Items"]![0]!["Filename"]!.ToString().ShouldBe("source");
    }

    [Fact]
    public void ConflictingMoves_AreIgnored_WhileDuplicateIdenticalMovesAreAccepted()
    {
        string source = Path.Combine(_temp, "source.txt");
        string other = Path.Combine(_temp, "other.txt");
        string dest = Path.Combine(_temp, "dest.txt");
        WriteHistory(_temp, "1", Move(source, dest), Move(other, dest));
        WriteHistory(_temp, "2", Move(source, Path.Combine(_temp, "different.txt")), Move(other.ToUpperInvariant(), dest));
        var history = DesktopMigrationRecovery.LoadHistory(new[] { _temp, _temp.ToUpperInvariant() });
        history.Count.ShouldBe(1);
        history[other].ShouldBe(dest);
    }

    [Fact]
    public void MalformedHistoryAndIncompleteEntries_DoNotPreventValidRecovery()
    {
        string source = Path.Combine(_temp, "source.txt");
        string dest = Path.Combine(_temp, "dest.txt");
        WriteHistory(_temp, "1", new JObject(), Move("relative", dest), Move(source, "relative"), Move(source, dest));
        File.WriteAllText(Path.Combine(_temp, "Backups", "Desktop migration broken.json"), "{broken");
        DesktopMigrationRecovery.LoadHistory(new[] { _temp }).Count.ShouldBe(1);
    }

    [Fact]
    public void UnrecordedPathsAndNonDataFrames_AreUntouched()
    {
        var frame = new JObject
        {
            ["ItemsType"] = "Data",
            ["Items"] = new JArray(Item("unrecorded"), new JObject(), "invalid")
        };
        var portal = new JObject { ["ItemsType"] = "Portal", ["Items"] = new JArray(Item("recorded")) };
        var empty = new JObject { ["ItemsType"] = "Data" };
        string before = new JArray(frame, portal, empty).ToString();
        var history = new Dictionary<string, string> { ["recorded"] = "dest" };
        DesktopMigrationRecovery.RepairFrames(new[] { frame, portal, empty }, history, _ => true).ShouldBe(0);
        new JArray(frame, portal, empty).ToString().ShouldBe(before);
    }
}
