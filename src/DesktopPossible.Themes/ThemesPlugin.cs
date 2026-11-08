using System;
using System.IO;
using System.Windows;

namespace Desktop_Frames.Themes;

public sealed class ThemesPlugin : OptionsFeature
{
    private ThemeEngine? _engine;
    private string? _error;
    public override void Start()
    {
        try
        {
            _engine = new ThemeEngine(new DesktopWallpaper(), new WindowsSystemFonts(), new WindowsUserSettings(), new ProcessBackground(), AppPaths.DataRoot, ThemeAppearance.Refresh) { ReloadCursors = ThemeAppearance.ReloadCursors };
            Resume();
        }
        catch { _error = "Windows desktop personalization is unavailable. Check that Explorer is running and restart DesktopPossible."; }
    }
    private async void Resume()
    {
        try { await _engine!.Resume(); }
        catch { _error = "The saved live background could not resume. Choose a theme and Apply to retry."; }
    }
    public override void Stop() => _engine?.Dispose();
    public override int RunCommand(string[] arguments) => BackgroundHost.Run(arguments);
    public override FrameworkElement CreateOptionsPage() => _engine == null ? FeatureUi.Page("Themes & Backgrounds", _error ?? "Enable the feature to begin.") : new ThemesPage(_engine, new ThemeLibrary(), _error);
}
