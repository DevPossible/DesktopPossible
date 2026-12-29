using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    public sealed record ShortcutLaunch(string Target, string Arguments = "", string WorkingDirectory = "",
        bool DifferentUser = false, int WindowStyle = 1);

    /// <summary>One launch action per profile, including shortcuts with different filenames.</summary>
    public static class FrameItemDeduplicator
    {
        private static readonly ConcurrentDictionary<string, (DateTime Stamp, long Length, ShortcutLaunch? Launch)> Cache =
            new(StringComparer.OrdinalIgnoreCase);

        public static string? GetIdentity(JObject item, string profileDir, Func<string, ShortcutLaunch?>? readShortcut = null)
        {
            string? filename = item["Filename"]?.ToString();
            if (string.IsNullOrWhiteSpace(filename) || filename.StartsWith("INTERNAL_BLANK_", StringComparison.Ordinal)) return null;
            try
            {
                string full = ResolveFilename(filename, profileDir, out bool directUri);
                string ext = Path.GetExtension(full);
                ShortcutLaunch? launch = null;
                if (!directUri && (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase)))
                    launch = (readShortcut ?? ReadShortcut)(full);
                string target = string.IsNullOrWhiteSpace(launch?.Target) ? full : launch.Target;
                JToken? argumentOverride = item["Arguments"];
                string arguments = argumentOverride == null || argumentOverride.Type == JTokenType.Null
                    ? launch?.Arguments ?? "" : argumentOverride.ToString();
                string working = launch?.WorkingDirectory ?? "";
                bool elevated = bool.TryParse(item["AlwaysRunAsAdmin"]?.ToString(), out bool admin) && admin;
                return new JArray(NormalizeTarget(target), arguments, NormalizeTarget(working), elevated,
                    launch?.DifferentUser ?? false, launch?.WindowStyle ?? 1).ToString(Formatting.None);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // An unreadable/malformed item must not accidentally match another item.
                return null;
            }
        }

        public static bool Contains(IEnumerable<dynamic> frames, JObject candidate, string profileDir) =>
            Find(frames, candidate, profileDir) != null;

        /// <summary>The framed item that <paramref name="candidate"/> duplicates: same file first, else same launch action.</summary>
        public static (object Frame, JObject Item)? Find(IEnumerable<dynamic> frames, JObject candidate, string profileDir)
        {
            string? path = GetBackingPath(candidate, profileDir);
            if (path == null) return null;
            var entries = frames.SelectMany(f => ItemLists((object)f)
                .SelectMany(l => l.Items.OfType<JObject>().Select(i => (Frame: (object)f, Item: i)))).ToList();
            foreach (var entry in entries)
                if (string.Equals(GetBackingPath(entry.Item, profileDir), path, StringComparison.Ordinal)) return entry;

            string? identity = GetIdentity(candidate, profileDir);
            if (identity == null) return null;
            foreach (var entry in entries)
                if (string.Equals(GetIdentity(entry.Item, profileDir), identity, StringComparison.Ordinal)) return entry;
            return null;
        }

        /// <summary>Removes redundant entries only; never moves or deletes backing files.</summary>
        public static IReadOnlyList<JObject> RemoveDuplicates(IEnumerable<dynamic> frames, Func<JObject, string?> identity,
            string? profileDir = null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var seenPaths = new HashSet<string>(StringComparer.Ordinal);
            var removed = new List<JObject>();
            foreach (object frame in frames)
            {
                var main = new HashSet<string>(StringComparer.Ordinal);
                var mainPaths = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (items, isMain, isTab0) in ItemLists(frame))
                {
                    var local = new HashSet<string>(StringComparer.Ordinal);
                    var localPaths = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var item in items.OfType<JObject>().ToList())
                    {
                        string? key = identity(item);
                        string? path = GetBackingPath(item, profileDir ?? Environment.CurrentDirectory);
                        if (key == null && path == null) continue;
                        bool mirror = isTab0 && ((key != null && main.Contains(key)) || (path != null && mainPaths.Contains(path)));
                        bool localDuplicate = (key != null && local.Contains(key)) || (path != null && localPaths.Contains(path));
                        bool profileDuplicate = (key != null && seen.Contains(key)) || (path != null && seenPaths.Contains(path));
                        if (localDuplicate || (!mirror && profileDuplicate))
                        {
                            item.Remove();
                            removed.Add(item);
                        }
                        else
                        {
                            if (key != null) { local.Add(key); seen.Add(key); if (isMain) main.Add(key); }
                            if (path != null) { localPaths.Add(path); seenPaths.Add(path); if (isMain) mainPaths.Add(path); }
                        }
                    }
                }
            }
            return removed;
        }

        private static string ResolveFilename(string filename, string profileDir, out bool directUri)
        {
            directUri = Uri.TryCreate(filename, UriKind.Absolute, out var uri) && !uri.IsFile;
            return directUri ? uri!.AbsoluteUri : Path.GetFullPath(Path.IsPathRooted(filename) ? filename : Path.Combine(profileDir, filename));
        }

        private static string? GetBackingPath(JObject item, string profileDir)
        {
            string? name = item["Filename"]?.ToString();
            if (string.IsNullOrWhiteSpace(name) || name.StartsWith("INTERNAL_BLANK_", StringComparison.Ordinal)) return null;
            try { return NormalizeTarget(ResolveFilename(name, profileDir, out _)); }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return null; }
        }

        private static IEnumerable<(JArray Items, bool Main, bool Tab0)> ItemLists(object frame)
        {
            object? Get(string key) => frame is JObject obj ? obj[key] :
                frame is IDictionary<string, object> dict && dict.TryGetValue(key, out var value) ? value : null;
            if (Get("ItemsType")?.ToString() != "Data") yield break;
            if (Get("Items") is JArray main) yield return (main, true, false);
            if (Get("Tabs") is JArray tabs)
                for (int i = 0; i < tabs.Count; i++)
                    if (tabs[i] is JObject tab && tab["Items"] is JArray items) yield return (items, false, i == 0);
        }

        private static string NormalizeTarget(string value)
        {
            if (value.Length == 0) return value;
            value = Environment.ExpandEnvironmentVariables(value);
            if (Path.IsPathFullyQualified(value))
                return Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant();
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri.AbsoluteUri : value;
        }

        private static ShortcutLaunch? ReadShortcut(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return null;
                var stamp = info.LastWriteTimeUtc;
                long length = info.Length;
                if (Cache.TryGetValue(path, out var cached) && cached.Stamp == stamp && cached.Length == length) return cached.Launch;
                ShortcutLaunch? launch;
                if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                {
                    string? url = CoreUtilities.ExtractUrlFromFile(path);
                    launch = string.IsNullOrWhiteSpace(url) ? null : new ShortcutLaunch(url);
                }
                else
                {
                    object? shell = null, shortcut = null;
                    try
                    {
                        shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
                        shortcut = ((dynamic)shell!).CreateShortcut(path);
                        string target = ((dynamic)shortcut!).TargetPath;
                        if (string.IsNullOrWhiteSpace(target)) target = FilePathUtilities.GetShortcutTargetUnicodeSafe(path);
                        // ShellLinkHeader.LinkFlags at 0x14; preserve SLDF_RUNAS_USER.
                        // https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/ne-shlobj_core-shell_link_data_flags
                        using var reader = new BinaryReader(File.OpenRead(path));
                        reader.BaseStream.Position = 0x14;
                        bool differentUser = (reader.ReadUInt32() & 0x00002000) != 0;
                        launch = string.IsNullOrWhiteSpace(target) ? null : new ShortcutLaunch(target,
                            (string)((dynamic)shortcut).Arguments, (string)((dynamic)shortcut).WorkingDirectory,
                            differentUser, (int)((dynamic)shortcut).WindowStyle);
                    }
                    finally
                    {
                        if (shortcut != null) Marshal.ReleaseComObject(shortcut);
                        if (shell != null) Marshal.ReleaseComObject(shell);
                    }
                }
                if (Cache.Count >= 4096) Cache.Clear();
                Cache[path] = (stamp, length, launch);
                return launch;
            }
            catch (Exception ex)
            {
                LogManager.Log(LogManager.LogLevel.Debug, LogManager.LogCategory.IconHandling,
                    $"Duplicate shortcut check could not resolve '{path}': {ex.Message}");
                return null;
            }
        }
    }
}
