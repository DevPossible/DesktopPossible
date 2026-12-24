using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Widgets;

public enum WidgetSource { Website, Html, Library }

public sealed class WidgetSettings
{
    public const int MaximumHtmlLength = 512_000;
    public int Version { get; set; } = 1;
    public WidgetSource Source { get; set; }
    public string Address { get; set; } = "";
    public string Html { get; set; } = "";
    public int ZoomPercent { get; set; } = 100;
    public bool ShowToolbar { get; set; } // legacy field; frames no longer display browser controls
    public int RefreshSeconds { get; set; }
    public WidgetDefinition? Definition { get; set; }
    public JObject Options { get; set; } = new();

    public void Validate()
    {
        if (Version != 1) throw new ArgumentException("This widget uses an unsupported settings version.");
        if (!Enum.IsDefined(Source)) throw new ArgumentException("Choose Web address or HTML / JavaScript.");
        if (Source == WidgetSource.Library)
        {
            if (Definition == null) throw new ArgumentException("Choose a widget from the library.");
            Definition.Validate(); WidgetContract.ValidateOptions(Options);
            if (Definition.Website && !WidgetNavigation.IsWebAddress((string?)Options["address"])) throw new ArgumentException("Enter a complete http:// or https:// web address.");
        }
        if (Source == WidgetSource.Website && !WidgetNavigation.IsWebAddress(Address))
            throw new ArgumentException("Enter a complete http:// or https:// address without embedded credentials.");
        if (Html == null || Html.Length > MaximumHtmlLength) throw new ArgumentException("HTML must be no more than 512,000 characters.");
        if (Source == WidgetSource.Html && string.IsNullOrWhiteSpace(Html)) throw new ArgumentException("Enter HTML content or choose a starter widget.");
        if (ZoomPercent is < 25 or > 300) throw new ArgumentException("Zoom must be between 25% and 300%.");
        if (RefreshSeconds != 0 && RefreshSeconds is < 10 or > 3600) throw new ArgumentException("Refresh must be 0 (off) or 10–3600 seconds.");
    }

    public static WidgetSettings Read(JObject frame) => frame["Widget"]?.ToObject<WidgetSettings>() ?? new();
    public WidgetSettings Copy()
    {
        var copy = (WidgetSettings)MemberwiseClone(); copy.Definition = Definition?.Copy(); copy.Options = (JObject)Options.DeepClone(); return copy;
    }
    public void Apply(JObject frame, string title)
    {
        Validate();
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200) throw new ArgumentException("Enter a widget name of 1–200 characters.");
        var value = frame["Widget"] as JObject ?? new JObject();
        foreach (var property in JObject.FromObject(this).Properties()) value[property.Name] = property.Value; // retain unknown top-level fields, replace the options snapshot
        frame["Widget"] = value; frame["Title"] = title.Trim(); frame["FeatureId"] = "widgets"; frame["ItemsType"] = "WebWidget";
    }
}

public static class WidgetNavigation
{
    public const string LocalHost = "widget.desktoppossible.invalid";
    public const string LocalAddress = "https://" + LocalHost + "/index.html";
    public static bool IsWebAddress(string? address) => !string.IsNullOrWhiteSpace(address) && address.Length <= 8192 &&
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" &&
        uri.UserInfo.Length == 0 && !string.IsNullOrEmpty(uri.Host) && !uri.Host.Equals(LocalHost, StringComparison.OrdinalIgnoreCase);
    public static bool CanNavigate(string? address, bool localContent) =>
        IsWebAddress(address) || localContent && Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && uri.Host == LocalHost && uri.IsDefaultPort;
    public static string ProfileName(string profile, string frameId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile + "\0" + frameId))).ToLowerInvariant();
    // Outside DataRoot: browser cookies and sign-ins must never enter frame backups/exports.
    public static string BrowserDataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopPossible", "WidgetBrowserData");
}
