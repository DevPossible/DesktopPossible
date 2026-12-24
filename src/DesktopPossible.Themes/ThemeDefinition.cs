using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Desktop_Frames.Themes;

public enum BackgroundKind { Solid, Image, Slideshow, Video, Web, Application }
public enum WallpaperFit { Center, Tile, Stretch, Fit, Fill, Span }
public enum AppearanceMode { Light, Dark }
public sealed class BackgroundDefinition
{
    public BackgroundKind Kind { get; set; } = BackgroundKind.Solid;
    public string Source { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string Monitor { get; set; } = "";
    public WallpaperFit Fit { get; set; } = WallpaperFit.Fill;
    public string Color { get; set; } = "#233447";
    public List<string> Slides { get; set; } = new();
    public int IntervalSeconds { get; set; } = 300;
    public bool Shuffle { get; set; }
    public bool Muted { get; set; } = true;
    public int Volume { get; set; } = 30;
    public bool PauseOnBattery { get; set; } = true;
    public bool PauseWhenFullScreen { get; set; } = true;
    public bool IsLive => Kind is BackgroundKind.Video or BackgroundKind.Web or BackgroundKind.Application;
    public void Validate(bool files)
    {
        if (!Enum.IsDefined(Kind) || !Enum.IsDefined(Fit)) throw new ArgumentException("Choose a background type and fit.");
        ThemeDefinition.ValidateColor(Color);
        if (Volume is < 0 or > 100 || IntervalSeconds is < 10 or > 86400) throw new ArgumentException("Volume must be 0–100; slideshow interval must be 10–86,400 seconds.");
        if (Monitor == null || Monitor.Length > 1024 || Arguments == null || Arguments.Length > 8192) throw new ArgumentException("Background settings are too long.");
        if (Kind == BackgroundKind.Slideshow)
        {
            if (Slides == null || Slides.Count is < 1 or > 500) throw new ArgumentException("Choose 1–500 slideshow images.");
            foreach (string path in Slides) ThemeDefinition.ValidateFile(path, ImageExtensions, files);
        }
        if (Kind == BackgroundKind.Image) ThemeDefinition.ValidateFile(Source, ImageExtensions, files);
        if (Kind == BackgroundKind.Video) ThemeDefinition.ValidateFile(Source, new[] { ".mp4", ".wmv", ".m4v" }, files);
        if (Kind == BackgroundKind.Application) ThemeDefinition.ValidateFile(Source, new[] { ".exe" }, files);
        if (Kind == BackgroundKind.Web && !IsWeb(Source)) ThemeDefinition.ValidateFile(Source, new[] { ".html", ".htm" }, files);
    }
    public static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff" };
    public static bool IsWeb(string value) => value != null && value.Length <= 8192 && Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;
}
public sealed class ThemeDefinition
{
    public int Version { get; set; } = 1;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New theme";
    public string Description { get; set; } = "";
    public BackgroundDefinition Background { get; set; } = new();
    public bool ApplyColors { get; set; }
    public bool ApplySounds { get; set; }
    public bool ApplyCursors { get; set; }
    public bool ApplyFonts { get; set; }
    public AppearanceMode Mode { get; set; } = AppearanceMode.Dark;
    public string Accent { get; set; } = "#4386B5";
    public bool Transparency { get; set; } = true;
    public bool AccentOnBorders { get; set; } = true;
    public string FontFamily { get; set; } = "Segoe UI";
    public int FontSize { get; set; } = 9;
    public Dictionary<string, string> Sounds { get; set; } = new();
    public Dictionary<string, string> Cursors { get; set; } = new();
    public bool BackgroundOnly => !ApplyColors && !ApplySounds && !ApplyCursors && !ApplyFonts;
    public static readonly string[] SoundEvents = { ".Default", "SystemAsterisk", "SystemExclamation", "SystemHand", "SystemQuestion", "Notification.Default", "Notification.Mail", "Notification.Reminder", "WindowsLogon", "WindowsLogoff", "DeviceConnect", "DeviceDisconnect", "EmptyRecycleBin" };
    public static readonly string[] CursorRoles = { "Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "NWPen", "No", "SizeNS", "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Pin", "Person" };
    public void Validate(bool files = false)
    {
        if (Version != 1 || !Guid.TryParseExact(Id, "N", out _)) throw new ArgumentException("Unsupported theme format or identifier.");
        if (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > 100 || Description == null || Description.Length > 1000) throw new ArgumentException("Give the theme a name of 1–100 characters and a description under 1,000 characters.");
        if (Background == null) throw new ArgumentException("Choose a background."); Background.Validate(files);
        if (!Enum.IsDefined(Mode)) throw new ArgumentException("Choose Light or Dark appearance."); ValidateColor(Accent);
        if (string.IsNullOrWhiteSpace(FontFamily) || FontFamily.Length > 31 || FontSize is < 6 or > 24) throw new ArgumentException("Choose a system font (up to 31 characters) and size between 6 and 24 points.");
        if (Sounds == null || Cursors == null || Sounds.Keys.Any(k => !SoundEvents.Contains(k)) || Cursors.Keys.Any(k => !CursorRoles.Contains(k))) throw new ArgumentException("The theme contains an unsupported sound event or cursor role.");
        foreach (string path in Sounds.Values) if (path != "") ValidateFile(path, new[] { ".wav" }, files && ApplySounds);
        foreach (string path in Cursors.Values) ValidateFile(path, new[] { ".cur", ".ani" }, files && ApplyCursors);
    }
    public ThemeDefinition Copy() => Newtonsoft.Json.JsonConvert.DeserializeObject<ThemeDefinition>(Newtonsoft.Json.JsonConvert.SerializeObject(this))!;
    public static void ValidateColor(string value) { if (value == null || !Regex.IsMatch(value, "^#[0-9a-fA-F]{6}$")) throw new ArgumentException("Enter a color as #RRGGBB, for example #4386B5."); }
    public static void ValidateFile(string path, string[] extensions, bool mustExist)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 32700 || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Choose a local file of type " + string.Join(", ", extensions) + ".");
        if (mustExist && !File.Exists(path)) throw new ArgumentException("A theme asset is missing. Choose its replacement in the theme editor.");
    }
}
