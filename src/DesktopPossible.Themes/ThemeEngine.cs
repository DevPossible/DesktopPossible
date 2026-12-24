using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Desktop_Frames.Themes;

public sealed class ThemeRecovery
{
    public WallpaperSnapshot? Wallpaper { get; set; }
    public FontSnapshot? Fonts { get; set; }
}
public sealed class ThemePreferences
{
    public bool ResumeBackground { get; set; }
    public ThemeDefinition? Active { get; set; }
}
public sealed class ThemeEngine : IDisposable
{
    private readonly IWallpaper _wallpaper;
    private readonly ISystemFonts _fonts;
    private readonly IUserSettings _settings;
    private readonly ILiveBackground _live;
    private readonly Action _refresh;
    private readonly string _root;
    private readonly UserSettingsJournal _journal;
    private bool _busy, _stopped;
    public string Status { get; private set; } = "No changes have been applied.";
    public event Action? Changed;
    public Action ReloadCursors { private get; set; } = () => { };
    public ThemeEngine(IWallpaper wallpaper, ISystemFonts fonts, IUserSettings settings, ILiveBackground live, string root, Action refresh)
    {
        _wallpaper = wallpaper; _fonts = fonts; _settings = settings; _live = live; _root = root; _refresh = refresh;
        _journal = new(settings, Path.Combine(root, "ThemeSettingsUndo.json"), ThemeAppearance.Allowed);
        if (live is LiveBackground native) native.Failed += error => { Status = error; Changed?.Invoke(); };
    }
    public WallpaperMonitor[] Monitors() => _wallpaper.Monitors();
    public ThemePreferences Preferences() => FeatureJson.Read(Path.Combine(_root, "ThemePreferences.json"), () => new ThemePreferences());
    public void SetResume(bool enabled) { var prefs = Preferences(); prefs.ResumeBackground = enabled; FeatureJson.Write(Path.Combine(_root, "ThemePreferences.json"), prefs); }
    public async Task Resume()
    {
        if (_busy || _stopped) return;
        var preferences = Preferences();
        if (!preferences.ResumeBackground || preferences.Active == null) return;
        if (preferences.Active.Background.Kind == BackgroundKind.Application) { Status = "Your app background is saved. Choose Apply to launch it for this run."; return; }
        // Only the live surface needs recreating. Windows retains static wallpaper and appearance settings.
        var background = preferences.Active.Background;
        if (background.IsLive)
        {
            _busy = true;
            try { background.Validate(true); await _live.Start(background, _wallpaper.Monitors()); Status = "Resumed " + preferences.Active.Name + "."; }
            finally { _busy = false; Changed?.Invoke(); }
        }
    }
    public async Task Apply(ThemeDefinition definition, bool backgroundOnly, Func<BackgroundDefinition, bool> approveApp)
    {
        if (_busy || _stopped) throw new InvalidOperationException("Wait for the current theme action to finish.");
        var theme = definition.Copy(); if (backgroundOnly) theme.ApplyColors = theme.ApplyCursors = theme.ApplyFonts = theme.ApplySounds = false;
        theme.Validate(true);
        if (theme.Background.Kind == BackgroundKind.Application && !approveApp(theme.Background)) return;
        _busy = true;
        try
        {
            // Validate all persisted recovery metadata before making any Windows changes.
            var preferences = Preferences(); var previousJournal = _journal.Changes().ToList();
            var recoveryPath = Path.Combine(_root, "ThemeRecovery.json"); var recovery = FeatureJson.Read(recoveryPath, () => new ThemeRecovery());
            var wallpaperBefore = _wallpaper.Capture(); var fontsBefore = theme.ApplyFonts ? _fonts.Capture() : null;
            var changes = ThemeAppearance.Changes(theme).ToArray(); var before = changes.ToDictionary(c => c.Setting, c => _settings.Read(c.Setting));
            recovery.Wallpaper ??= wallpaperBefore; if (fontsBefore != null) recovery.Fonts ??= fontsBefore;
            FeatureJson.Write(recoveryPath, recovery);
            try
            {
                foreach (var change in changes) _journal.Apply(change.Setting, change.Value);
                if (theme.ApplyFonts) _fonts.Apply(theme.FontFamily, theme.FontSize);
                if (theme.ApplyCursors && theme.Cursors.Count > 0) ReloadCursors();
                if (changes.Length > 0) _refresh();
                _wallpaper.Apply(theme.Background); await _live.Start(theme.Background, _wallpaper.Monitors());
                if (_stopped) throw new InvalidOperationException("The application is stopping.");
                preferences.Active = theme; FeatureJson.Write(Path.Combine(_root, "ThemePreferences.json"), preferences);
                Status = "Applied “" + theme.Name + "”" + (backgroundOnly || theme.BackgroundOnly ? " · background only." : " · selected theme components.");
            }
            catch
            {
                _live.Stop();
                // Restore the immediate prior state; the durable recovery record remains available if any restore fails.
                foreach (var setting in before) _settings.Write(setting.Key, setting.Value);
                if (fontsBefore != null) _fonts.Restore(fontsBefore);
                if (theme.ApplyCursors && theme.Cursors.Count > 0) ReloadCursors();
                if (changes.Length > 0) _refresh();
                _wallpaper.Restore(wallpaperBefore);
                FeatureJson.Write(Path.Combine(_root, "ThemeSettingsUndo.json"), previousJournal);
                Status = "Theme application failed. Previous Windows settings were restored; any prior live background must be reapplied.";
                throw;
            }
        }
        finally { _busy = false; Changed?.Invoke(); }
    }
    public void Restore()
    {
        if (_busy) throw new InvalidOperationException("Wait for the theme action to finish.");
        var recoveryPath = Path.Combine(_root, "ThemeRecovery.json"); var recovery = FeatureJson.Read(recoveryPath, () => new ThemeRecovery());
        var changes = _journal.Changes();
        // Check every registry value first so an external edit prevents partial undo.
        if (changes.Any(c => _settings.Read(c.Setting) != c.Applied && _settings.Read(c.Setting) != c.Before)) throw new InvalidOperationException("Some theme settings changed outside DesktopPossible. Restore stopped to protect those changes. Apply the desired Windows settings manually.");
        var preferences = Preferences(); _live.Stop();
        foreach (var change in changes.Reverse()) _journal.Undo(change.Setting);
        if (recovery.Fonts != null) _fonts.Restore(recovery.Fonts);
        if (changes.Any(c => c.Setting.Key == @"Control Panel\Cursors")) ReloadCursors();
        if (changes.Count > 0) _refresh();
        if (recovery.Wallpaper != null) _wallpaper.Restore(recovery.Wallpaper);
        File.Delete(recoveryPath); preferences.Active = null; preferences.ResumeBackground = false; FeatureJson.Write(Path.Combine(_root, "ThemePreferences.json"), preferences);
        Status = "Restored Windows appearance from before your first theme change."; Changed?.Invoke();
    }
    public void StopBackground()
    {
        if (_busy) throw new InvalidOperationException("Wait for the current background to finish starting.");
        _live.Stop(); SetResume(false); Status = "Live background stopped. The static Windows background is visible."; Changed?.Invoke();
    }
    public void Dispose() { _stopped = true; _live.Dispose(); _wallpaper.Dispose(); }
}
