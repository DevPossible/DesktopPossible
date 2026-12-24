using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

/// <summary>Data-only restore protections remain available even when a feature is absent or disabled.</summary>
public static class FeatureDataPolicy
{
    public static bool IsMachineLocalDesktopState(string name) => new[] { "WindowsTweaksUndo.json", "ThemeSettingsUndo.json", "ThemeRecovery.json", "ThemePreferences.json" }
        .Any(file => name.Equals(file, StringComparison.OrdinalIgnoreCase) || name.Equals(file + ".tmp", StringComparison.OrdinalIgnoreCase));
    public static string PrepareMonitoringRestore(string json)
    {
        var root = JObject.Parse(json);
        if ((int?)root["Version"] != 1 || root["Monitors"] is not JArray) throw new InvalidDataException("Unsupported hardware monitoring settings.");
        // JSON property matching is case insensitive just like the feature's model deserializer.
        foreach (var property in root.Descendants().OfType<JProperty>().Where(p => p.Name.Equals("LaunchProcess", StringComparison.OrdinalIgnoreCase)).ToArray())
            property.Value = false;
        return root.ToString();
    }
}
