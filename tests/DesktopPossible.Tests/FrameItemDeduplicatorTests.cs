using System;
using System.Collections.Generic;
using System.Dynamic;
using System.IO;
using Desktop_Frames;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class FrameItemDeduplicatorTests
{
    private const string Profile = @"C:\Profiles\Personal";
    private static JObject Item(string path) => new() { ["Filename"] = path, ["GridCol"] = 4, ["DisplayName"] = path };
    private static JObject Frame(params JObject[] items) => new() { ["ItemsType"] = "Data", ["Items"] = new JArray(items) };
    private static string? Identity(JObject item) => FrameItemDeduplicator.GetIdentity(item, Profile);

    [Fact]
    public void DifferentShortcutFilenamesForTheSameLaunch_HaveTheSameIdentity()
    {
        var first = Item(@"Shortcuts\Firefox.lnk");
        var second = Item(@"C:\Desktop\Firefox (1).lnk");
        var launch = new ShortcutLaunch(@"C:\Apps\firefox.exe", "--profile Work", @"C:\Apps");
        string? a = FrameItemDeduplicator.GetIdentity(first, Profile, _ => launch);
        string? b = FrameItemDeduplicator.GetIdentity(second, Profile,
            _ => launch with { Target = @"c:\APPS\firefox.exe", WorkingDirectory = @"c:\apps\." });
        a.ShouldNotBeNull();
        a.ShouldBe(b);
    }

    [Fact]
    public void NullArgumentOverride_PreservesTheShortcutsOwnArguments()
    {
        var item = Item("browser.lnk");
        item["Arguments"] = JValue.CreateNull();
        string? work = FrameItemDeduplicator.GetIdentity(item, Profile,
            _ => new ShortcutLaunch(@"C:\Apps\browser.exe", "--profile Work"));
        work.ShouldNotBe(FrameItemDeduplicator.GetIdentity(item, Profile,
            _ => new ShortcutLaunch(@"C:\Apps\browser.exe", "--profile Home")));
        item.Remove("Arguments");
        work.ShouldBe(FrameItemDeduplicator.GetIdentity(item, Profile,
            _ => new ShortcutLaunch(@"C:\Apps\browser.exe", "--profile Work")));
    }

    [Theory]
    [InlineData("--profile Personal", @"C:\Apps", false)]
    [InlineData("--profile WORK", @"C:\Apps", false)]
    [InlineData("--profile Work", @"C:\Other", false)]
    [InlineData("--profile Work", @"C:\Apps", true)]
    public void DifferentLaunchActions_ArePreserved(string arguments, string working, bool elevated)
    {
        var a = Item("first.lnk");
        var b = Item("second.lnk");
        b["AlwaysRunAsAdmin"] = elevated;
        FrameItemDeduplicator.GetIdentity(a, Profile,
            _ => new ShortcutLaunch(@"C:\Apps\browser.exe", "--profile Work", @"C:\Apps"))
            .ShouldNotBe(FrameItemDeduplicator.GetIdentity(b, Profile,
                _ => new ShortcutLaunch(@"C:\Apps\browser.exe", arguments, working)));
    }

    [Fact]
    public void FilenameNormalization_MatchesRelativeAbsoluteCaseAndDotSegments()
    {
        Identity(Item(@"Shortcuts\..\report.pdf")).ShouldBe(Identity(Item(@"c:\profiles\PERSONAL\report.pdf")));
        Identity(Item(@"C:\Other\report.pdf")).ShouldNotBe(Identity(Item(@"C:\Reports\report.pdf")));
    }

    [Fact]
    public void WebShortcutIdentity_PreservesCaseSensitivePathsAndQueries()
    {
        string? Key(string url) => FrameItemDeduplicator.GetIdentity(Item("site.url"), Profile, _ => new ShortcutLaunch(url));
        Key("https://EXAMPLE.com/App?id=A").ShouldBe(Key("https://example.com/App?id=A"));
        Key("https://example.com/App?id=A").ShouldNotBe(Key("https://example.com/app?id=A"));
        Key("https://example.com/App?id=A").ShouldNotBe(Key("https://example.com/App?id=a"));
        Identity(Item("https://example.com/App?id=A")).ShouldBe(Key("https://example.com/App?id=A"));
    }

    [Fact]
    public void UnresolvedShortcuts_AreComparedByTheirOwnPaths()
    {
        FrameItemDeduplicator.GetIdentity(Item("a.lnk"), Profile, _ => null)
            .ShouldNotBe(FrameItemDeduplicator.GetIdentity(Item("b.lnk"), Profile, _ => new ShortcutLaunch("")));
        FrameItemDeduplicator.GetIdentity(Item("a.lnk"), Profile, _ => throw new IOException()).ShouldBeNull();
    }

    [Fact]
    public void DifferentUserAndWindowStyle_AreSeparateLaunchActions()
    {
        var launch = new ShortcutLaunch(@"C:\Apps\app.exe");
        string? Key(ShortcutLaunch value) => FrameItemDeduplicator.GetIdentity(Item("app.lnk"), Profile, _ => value);
        Key(launch).ShouldNotBe(Key(launch with { DifferentUser = true }));
        Key(launch).ShouldNotBe(Key(launch with { WindowStyle = 3 }));
    }

    [Fact]
    public void RealUrlFiles_AreDeduplicatedAndCacheTracksEditsWithoutDeletingFiles()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dp-url-dedup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string a = Path.Combine(dir, "a.url"), b = Path.Combine(dir, "b.url");
            File.WriteAllText(a, "[InternetShortcut]\nURL=https://example.com/one");
            File.WriteAllText(b, "[InternetShortcut]\nURL=https://example.com/one");
            File.SetLastWriteTimeUtc(a, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Identity(Item(a)).ShouldBe(Identity(Item(b)));
            FrameItemDeduplicator.Contains(new[] { Frame(Item(a)) }, Item(b), Profile).ShouldBeTrue();
            File.WriteAllText(a, "[InternetShortcut]\nURL=https://example.com/two");
            File.SetLastWriteTimeUtc(a, new DateTime(2025, 1, 2, 0, 0, 0, DateTimeKind.Utc));
            Identity(Item(a)).ShouldNotBe(Identity(Item(b)));
            File.WriteAllText(b, "invalid URL file");
            Identity(Item(b)).ShouldBe(Identity(Item(Path.Combine(dir, ".", "b.url"))));
            File.Exists(a).ShouldBeTrue();
            File.Exists(b).ShouldBeTrue();
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("INTERNAL_BLANK_123")]
    [InlineData("bad\0path")]
    public void SpacersMissingAndInvalidPaths_AreNotDeduplicated(string? path)
    {
        var item = new JObject { ["Filename"] = path };
        Identity(item).ShouldBeNull();
    }

    [Fact]
    public void CleanupAcrossFrames_KeepsFirstMetadataAndLeavesBackingFilesAlone()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dp-dedup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "document.txt");
            File.WriteAllText(path, "untouched");
            var original = Item(path);
            var first = Frame(original);
            var second = Frame(Item(path));
            var before = original.DeepClone();
            FrameItemDeduplicator.RemoveDuplicates(new[] { first, second }, Identity).Count.ShouldBe(1);
            JToken.DeepEquals(original, before).ShouldBeTrue();
            ((JArray)second["Items"]!).ShouldBeEmpty();
            File.ReadAllText(path).ShouldBe("untouched");
            FrameItemDeduplicator.RemoveDuplicates(new[] { first, second }, Identity).ShouldBeEmpty();
            FrameItemDeduplicator.RemoveDuplicates(new[] { Frame(Item(path)) }, Identity).ShouldBeEmpty();
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void TabZeroMirror_IsPreservedWhileRealDuplicatesAreRemovedFromEveryTab()
    {
        var frame = Frame(Item("a.txt"), Item("a.txt"));
        frame["Tabs"] = new JArray(
            new JObject { ["Items"] = new JArray(Item("a.txt"), Item("a.txt"), Item("b.txt")) },
            new JObject { ["Items"] = new JArray(Item("a.txt"), Item("b.txt"), Item("c.txt")) });
        FrameItemDeduplicator.RemoveDuplicates(new[] { frame }, Identity).Count.ShouldBe(4);
        ((JArray)frame["Items"]!).Count.ShouldBe(1);
        ((JArray)frame["Tabs"]![0]!["Items"]!).Count.ShouldBe(2);
        ((JArray)frame["Tabs"]![1]!["Items"]!).Count.ShouldBe(1);
    }

    [Fact]
    public void Contains_FindsEquivalentPathsInTabsAndSupportsNewExpandoFrames()
    {
        dynamic frame = new ExpandoObject();
        frame.ItemsType = "Data";
        frame.Items = new JArray(Item("other.txt"));
        var tabbed = Frame();
        tabbed["Tabs"] = new JArray(new JObject { ["Items"] = new JArray(Item("wanted.txt")) });
        FrameItemDeduplicator.Contains(new dynamic[] { frame, tabbed }, Item(@"C:\Profiles\Personal\WANTED.txt"), Profile).ShouldBeTrue();
        FrameItemDeduplicator.Contains(new dynamic[] { frame, tabbed }, Item("missing.txt"), Profile).ShouldBeFalse();
        FrameItemDeduplicator.Contains(new dynamic[] { frame }, Item("INTERNAL_BLANK_1"), Profile).ShouldBeFalse();
    }

    [Fact]
    public void SameBackingPath_CannotBeRepeatedWithDifferentLaunchOverrides()
    {
        var first = Item("report.txt");
        var copy = Item(@"C:\Profiles\Personal\report.txt");
        copy["AlwaysRunAsAdmin"] = true;
        copy["Arguments"] = "different override";
        var frame = Frame(first);
        FrameItemDeduplicator.Contains(new[] { frame }, copy, Profile).ShouldBeTrue();
        ((JArray)frame["Items"]!).Add(copy);
        FrameItemDeduplicator.RemoveDuplicates(new[] { frame }, Identity, Profile).Count.ShouldBe(1);
        ((JArray)frame["Items"]!).Count.ShouldBe(1);
    }

    [Fact]
    public void NonDataFramesAndSpacers_ArePreserved()
    {
        var data = Frame(Item("INTERNAL_BLANK_1"), Item("INTERNAL_BLANK_1"), new JObject());
        var portal = Frame(Item("a.txt"), Item("a.txt"));
        portal["ItemsType"] = "Portal";
        string before = new JArray(data, portal).ToString();
        FrameItemDeduplicator.RemoveDuplicates(new[] { data, portal }, Identity).ShouldBeEmpty();
        new JArray(data, portal).ToString().ShouldBe(before);
    }

    [Fact]
    public void Find_PrefersTheSameFileOverAnotherItemWithTheSameLaunch()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dp-find-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string a = Path.Combine(dir, "a.url"), b = Path.Combine(dir, "b.url"), c = Path.Combine(dir, "c.url");
            foreach (string file in new[] { a, b, c }) File.WriteAllText(file, "[InternetShortcut]\nURL=https://example.com/one");
            var first = Frame(Item(a));
            var second = Frame(Item(b));

            var sameFile = FrameItemDeduplicator.Find(new[] { first, second }, Item(b), Profile);
            sameFile!.Value.Frame.ShouldBeSameAs(second);
            sameFile.Value.Item["Filename"]!.ToString().ShouldBe(b);

            var sameLaunch = FrameItemDeduplicator.Find(new[] { first, second }, Item(c), Profile);
            sameLaunch!.Value.Frame.ShouldBeSameAs(first);
            FrameItemDeduplicator.Find(new[] { first, second }, Item("other.txt"), Profile).ShouldBeNull();
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
