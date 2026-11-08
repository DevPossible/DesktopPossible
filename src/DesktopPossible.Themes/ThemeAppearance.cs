using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Desktop_Frames.Themes;

public static class ThemeAppearance
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string Dwm = @"Software\Microsoft\Windows\DWM";
    public static IEnumerable<(UserSetting Setting, UserSettingValue Value)> Changes(ThemeDefinition theme)
    {
        if (theme.ApplyColors)
        {
            yield return (new(Personalize, "AppsUseLightTheme"), UserSettingValue.Number(theme.Mode == AppearanceMode.Light ? 1 : 0));
            yield return (new(Personalize, "SystemUsesLightTheme"), UserSettingValue.Number(theme.Mode == AppearanceMode.Light ? 1 : 0));
            yield return (new(Personalize, "EnableTransparency"), UserSettingValue.Number(theme.Transparency ? 1 : 0));
            yield return (new(Dwm, "ColorPrevalence"), UserSettingValue.Number(theme.AccentOnBorders ? 1 : 0));
            yield return (new(Dwm, "AccentColor"), UserSettingValue.Number(unchecked((int)(0xff000000 | DesktopWallpaper.ColorRef(theme.Accent)))));
            yield return (new(Dwm, "ColorizationColor"), UserSettingValue.Number(unchecked((int)(0xff000000 | Convert.ToUInt32(theme.Accent[1..], 16)))));
            yield return (new(Dwm, "AutoColorization"), UserSettingValue.Number(0));
        }
        if (theme.ApplySounds)
            foreach (var sound in theme.Sounds) yield return (new(@"AppEvents\Schemes\Apps\.Default\" + sound.Key + @"\.Current", ""), UserSettingValue.Text(sound.Value));
        if (theme.ApplyCursors)
            foreach (var cursor in theme.Cursors) yield return (new(@"Control Panel\Cursors", cursor.Key), UserSettingValue.Text(cursor.Value));
    }
    public static bool Allowed(UserSetting setting) =>
        setting.Key == Personalize && new[] { "AppsUseLightTheme", "SystemUsesLightTheme", "EnableTransparency" }.Contains(setting.Name) ||
        setting.Key == Dwm && new[] { "ColorPrevalence", "AccentColor", "ColorizationColor", "AutoColorization" }.Contains(setting.Name) ||
        setting.Key == @"Control Panel\Cursors" && ThemeDefinition.CursorRoles.Contains(setting.Name) ||
        setting.Name == "" && ThemeDefinition.SoundEvents.Any(e => setting.Key == @"AppEvents\Schemes\Apps\.Default\" + e + @"\.Current");
    public static void Refresh()
    {
        SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "ImmersiveColorSet", 2, 1000, out _);
    }
    public static void ReloadCursors()
    {
        if (!SystemParametersInfo(0x57, 0, IntPtr.Zero, 0)) throw new InvalidOperationException("Windows could not reload the cursor scheme. Restore or retry the theme.");
    }
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint param, IntPtr data, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wparam, string lparam, uint flags, uint timeout, out IntPtr result);
}

[StructLayout(LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
public struct ThemeLogFont
{
    public int Height, Width, Escapement, Orientation, Weight;
    public byte Italic, Underline, StrikeOut, CharSet, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FaceName;
}
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct ThemeMetrics
{
    public uint Size;
    public int BorderWidth, ScrollWidth, ScrollHeight, CaptionWidth, CaptionHeight;
    public ThemeLogFont CaptionFont;
    public int SmallCaptionWidth, SmallCaptionHeight;
    public ThemeLogFont SmallCaptionFont;
    public int MenuWidth, MenuHeight;
    public ThemeLogFont MenuFont, StatusFont, MessageFont;
    public int PaddedBorderWidth;
}
public sealed class FontSnapshot
{
    public ThemeMetrics Metrics { get; set; }
    public ThemeLogFont Icon { get; set; }
}
public interface ISystemFonts
{
    FontSnapshot Capture();
    void Apply(string family, int points);
    void Restore(FontSnapshot snapshot);
}
public sealed class WindowsSystemFonts : ISystemFonts
{
    public FontSnapshot Capture()
    {
        var metrics = new ThemeMetrics { Size = (uint)Marshal.SizeOf<ThemeMetrics>() }; var icon = new ThemeLogFont();
        if (!Metrics(0x29, metrics.Size, ref metrics, 0) || !Icon(0x1f, (uint)Marshal.SizeOf<ThemeLogFont>(), ref icon, 0)) throw new InvalidOperationException("Windows system fonts could not be read.");
        return new() { Metrics = metrics, Icon = icon };
    }
    public void Apply(string family, int points)
    {
        if (!System.Windows.Media.Fonts.SystemFontFamilies.Any(f => f.Source.Equals(family, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("The selected font is not installed on this computer.");
        var snapshot = Capture(); var metrics = snapshot.Metrics;
        ThemeLogFont Change(ThemeLogFont font) { font.FaceName = family; font.Height = -(int)Math.Round(points * GetDpiForSystem() / 72.0); return font; }
        metrics.CaptionFont = Change(metrics.CaptionFont); metrics.SmallCaptionFont = Change(metrics.SmallCaptionFont); metrics.MenuFont = Change(metrics.MenuFont);
        metrics.StatusFont = Change(metrics.StatusFont); metrics.MessageFont = Change(metrics.MessageFont); snapshot.Metrics = metrics; snapshot.Icon = Change(snapshot.Icon); Restore(snapshot);
    }
    public void Restore(FontSnapshot snapshot)
    {
        var metrics = snapshot.Metrics; metrics.Size = (uint)Marshal.SizeOf<ThemeMetrics>(); var icon = snapshot.Icon;
        if (!Metrics(0x2a, metrics.Size, ref metrics, 3) || !Icon(0x22, (uint)Marshal.SizeOf<ThemeLogFont>(), ref icon, 3)) throw new InvalidOperationException("Windows could not apply system fonts. Try restoring the previous theme.");
    }
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode)] private static extern bool Metrics(uint action, uint param, ref ThemeMetrics metrics, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode)] private static extern bool Icon(uint action, uint param, ref ThemeLogFont font, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
}
