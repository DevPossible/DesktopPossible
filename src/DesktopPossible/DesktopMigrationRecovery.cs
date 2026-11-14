using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    /// <summary>
    /// Repairs stale profiles after another installation migrated the shared frame store.
    /// Only exact recorded moves are used; matching desktop filenames is not evidence.
    /// </summary>
    public static class DesktopMigrationRecovery
    {
        public static IReadOnlyDictionary<string, string> LoadHistory(IEnumerable<string> dataRoots)
        {
            var destinations = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in dataRoots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    string backups = Path.Combine(root, "Backups");
                    if (!Directory.Exists(backups)) continue;
                    foreach (string file in Directory.EnumerateFiles(backups, "Desktop migration *.json"))
                    {
                        try
                        {
                            foreach (var entry in JArray.Parse(File.ReadAllText(file)).OfType<JObject>())
                            {
                                string? source = entry["Source"]?.ToString();
                                string? dest = entry["Dest"]?.ToString();
                                if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(dest) ||
                                    !Path.IsPathFullyQualified(source) || !Path.IsPathFullyQualified(dest)) continue;
                                if (!destinations.TryGetValue(source, out var paths))
                                    destinations[source] = paths = new(StringComparer.OrdinalIgnoreCase);
                                paths.Add(dest);
                            }
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
                        {
                            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General,
                                $"Desktop migration recovery: cannot read '{file}': {ex.Message}");
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General,
                        $"Desktop migration recovery: cannot read history in '{root}': {ex.Message}");
                }
            }

            // Conflicting records cannot establish which destination belongs to the item.
            return destinations.Where(p => p.Value.Count == 1)
                .ToDictionary(p => p.Key, p => p.Value.Single(), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Changes only missing backing paths, preserving every other item field.</summary>
        public static int RepairFrames(IEnumerable<JObject> frames,
            IReadOnlyDictionary<string, string> history, Func<string, bool> exists)
        {
            int repaired = 0;
            foreach (var frame in frames)
                foreach (JArray items in AllProfileFrames.ItemArrays(frame))
                    foreach (var item in items.OfType<JObject>())
                    {
                        string? source = item["Filename"]?.ToString();
                        if (string.IsNullOrEmpty(source) || !history.TryGetValue(source, out string? dest) ||
                            exists(source) || !exists(dest)) continue;
                        item["Filename"] = dest;
                        repaired++;
                    }
            return repaired;
        }
    }
}
