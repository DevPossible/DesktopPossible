using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Desktop_Frames.Themes;

public sealed class ThemeLibrary
{
    public string Root { get; }
    public ThemeLibrary(string? root = null) => Root = root ?? Path.Combine(AppPaths.DataRoot, "Themes");
    public IReadOnlyList<ThemeDefinition> Read(ICollection<string>? errors = null)
    {
        if (!Directory.Exists(Root)) return Array.Empty<ThemeDefinition>(); var themes = new List<ThemeDefinition>();
        foreach (string file in Directory.EnumerateFiles(Root, "*.theme.json"))
        {
            try { var theme = FeatureJson.Read<ThemeDefinition>(file, () => throw new InvalidDataException()); theme.Validate(); if (Path.GetFileName(file) != theme.Id + ".theme.json") throw new InvalidDataException(); themes.Add(theme); }
            catch { errors?.Add(Path.GetFileName(file) + " could not be read; the file has been preserved."); }
        }
        return themes.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    public void Save(ThemeDefinition theme) { theme.Validate(); FeatureJson.Write(Path.Combine(Root, theme.Id + ".theme.json"), theme); }
    public void Delete(ThemeDefinition theme) { theme.Validate(); File.Delete(Path.Combine(Root, theme.Id + ".theme.json")); }
    public ThemeDefinition Import(string path)
    {
        if (new FileInfo(path).Length > 4_000_000) throw new ArgumentException("Theme definitions must be under 4 MB.");
        var theme = Path.GetExtension(path).Equals(".theme", StringComparison.OrdinalIgnoreCase) ? WindowsThemeImport.Parse(File.ReadAllText(path), Path.GetDirectoryName(Path.GetFullPath(path))!) :
            FeatureJson.Read<ThemeDefinition>(path, () => throw new InvalidDataException("Theme file is missing."));
        theme.Id = Guid.NewGuid().ToString("N"); theme.Validate(); Save(theme); return theme;
    }
    public static void Export(ThemeDefinition theme, string path) { theme.Validate(); FeatureJson.Write(path, theme); }
    public static ThemeDefinition[] Samples() => new[]
    {
        new ThemeDefinition { Name = "Midnight", Description = "A quiet, dark desktop with blue accents.", ApplyColors = true },
        new ThemeDefinition { Name = "Paper", Description = "A warm, light workspace.", ApplyColors = true, Mode = AppearanceMode.Light, Accent = "#9D6C45", Background = new() { Color = "#E9E4DC" } },
        new ThemeDefinition { Name = "Forest", Description = "Deep green with soft natural accents.", ApplyColors = true, Accent = "#668E77", Background = new() { Color = "#213D32" } }
    };
}

/// <summary>Imports selected data only; never launches shell commands, screensavers or custom visual styles.</summary>
public static class WindowsThemeImport
{
    public static ThemeDefinition Parse(string text, string directory)
    {
        if (text.Length > 4_000_000) throw new ArgumentException("Theme definition is too large.");
        var values = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase); string section = "";
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim(); if (line.StartsWith(';') || line.Length == 0) continue;
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1]; if (!values.ContainsKey(section)) values[section] = new(StringComparer.OrdinalIgnoreCase); continue; }
            int equals = line.IndexOf('='); if (equals >= 0 && values.TryGetValue(section, out var entries)) entries[line[..equals].Trim()] = line[(equals + 1)..].Trim();
        }
        string Get(string key, string name, string fallback = "") => values.TryGetValue(key, out var items) && items.TryGetValue(name, out string? value) ? value : fallback;
        string Asset(string value) { value = Environment.ExpandEnvironmentVariables(value.Trim('"')); return Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(directory, value)); }
        var theme = new ThemeDefinition { Name = Get("Theme", "DisplayName", "Imported Windows theme"), Description = "Imported Windows theme. Review components and asset paths before applying; custom visual styles and screensavers are not executed." };
        if (theme.Name.StartsWith('@')) theme.Name = "Imported Windows theme";
        string wallpaper = Get(@"Control Panel\Desktop", "Wallpaper");
        if (wallpaper.Length > 0) { theme.Background.Kind = BackgroundKind.Image; theme.Background.Source = Asset(wallpaper); }
        theme.Background.Fit = Get(@"Control Panel\Desktop", "TileWallpaper") == "1" ? WallpaperFit.Tile : Get(@"Control Panel\Desktop", "WallpaperStyle") switch { "0" => WallpaperFit.Center, "2" => WallpaperFit.Stretch, "6" => WallpaperFit.Fit, "22" => WallpaperFit.Span, _ => WallpaperFit.Fill };
        string bg = Get(@"Control Panel\Colors", "Background"); var rgb = bg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (rgb.Length == 3 && rgb.All(v => byte.TryParse(v, out _))) theme.Background.Color = "#" + string.Concat(rgb.Select(v => byte.Parse(v).ToString("X2")));
        string mode = Get("VisualStyles", "AppMode"); if (mode is "Dark" or "Light") { theme.ApplyColors = true; theme.Mode = mode == "Dark" ? AppearanceMode.Dark : AppearanceMode.Light; }
        foreach (string role in ThemeDefinition.CursorRoles) { string path = Get(@"Control Panel\Cursors", role); if (path.Length > 0) theme.Cursors[role] = Asset(path); }
        foreach (string sound in ThemeDefinition.SoundEvents)
        {
            string key = @"AppEvents\Schemes\Apps\.Default\" + sound + @"\.Current";
            if (values.ContainsKey(key)) theme.Sounds[sound] = Get(key, "DefaultValue").Length > 0 ? Asset(Get(key, "DefaultValue")) : "";
        }
        theme.ApplyCursors = theme.Cursors.Count > 0; theme.ApplySounds = theme.Sounds.Count > 0;
        theme.Validate(); return theme;
    }
}
