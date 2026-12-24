using System;
using System.IO;
using System.Runtime.InteropServices;
using Desktop_Frames;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

/// <summary>Windows shell integration, using only disposable links; no application is launched.</summary>
public class FrameItemDeduplicationIntegrationTests
{
    [Fact]
    public void RenamedNativeShortcut_IsRejectedAsDuplicate_WhileDifferentUserLaunchIsPreserved()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dp-native-dedup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        object? shell = null, shortcut = null;
        try
        {
            string first = Path.Combine(dir, "first.lnk"), second = Path.Combine(dir, "renamed.lnk");
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut = ((dynamic)shell!).CreateShortcut(first);
            ((dynamic)shortcut!).TargetPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
            ((dynamic)shortcut).Arguments = "--example";
            ((dynamic)shortcut).WorkingDirectory = dir;
            ((dynamic)shortcut).WindowStyle = 3;
            ((dynamic)shortcut).Save();
            File.Copy(first, second);
            var item = new JObject { ["Filename"] = first };
            var alias = new JObject { ["Filename"] = second };
            var frame = new JObject { ["ItemsType"] = "Data", ["Items"] = new JArray(item) };
            FrameItemDeduplicator.Contains(new[] { frame }, alias, dir).ShouldBeTrue();
            FrameItemDeduplicator.GetIdentity(item, dir).ShouldBe(FrameItemDeduplicator.GetIdentity(alias, dir));

            // SLDF_RUNAS_USER changes the launch action without changing target/arguments.
            using (var stream = new FileStream(second, FileMode.Open, FileAccess.ReadWrite))
            using (var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                stream.Position = 0x14;
                uint flags = reader.ReadUInt32();
                stream.Position = 0x14;
                writer.Write(flags | 0x00002000);
            }
            File.SetLastWriteTimeUtc(second, new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc));
            FrameItemDeduplicator.Contains(new[] { frame }, alias, dir).ShouldBeFalse();
            File.Exists(first).ShouldBeTrue();
            File.Exists(second).ShouldBeTrue();
        }
        finally
        {
            if (shortcut != null) Marshal.ReleaseComObject(shortcut);
            if (shell != null) Marshal.ReleaseComObject(shell);
            Directory.Delete(dir, recursive: true);
        }
    }
}
