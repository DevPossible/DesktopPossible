using System;
using System.Collections.Generic;
using System.Linq;

namespace Desktop_Frames.Tweaks;

public sealed record TweakChoice(string Label, UserSettingValue Value) { public override string ToString() => Label; }
public sealed record TweakDefinition(string Id, string Category, string Name, string Description, UserSetting Setting, TweakChoice[] Choices, int MinimumBuild = 10240, bool Experimental = false);
public static class TweakCatalog
{
    private const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private static TweakChoice N(string label, int value) => new(label, UserSettingValue.Number(value));
    public static IReadOnlyList<TweakDefinition> All { get; } = new[]
    {
        new TweakDefinition("alignment", "Start & taskbar", "Start button alignment", "Choose whether Start and taskbar buttons sit at the left or center. Windows 11 only.", new(Explorer, "TaskbarAl"), new[] { N("Left", 0), N("Center", 1) }, 22000),
        new TweakDefinition("task-view", "Start & taskbar", "Task View button", "Show or hide the taskbar shortcut for switching windows and virtual desktops.", new(Explorer, "ShowTaskViewButton"), new[] { N("Show", 1), N("Hide", 0) }),
        new TweakDefinition("search", "Start & taskbar", "Taskbar search", "Choose a compact search icon or hide it. Available choices can vary with your Windows build.", new(@"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode"), new[] { N("Hidden", 0), N("Search icon", 1), N("Search box", 2) }),
        new TweakDefinition("extensions", "File Explorer", "File name extensions", "Show .txt, .jpg and other extensions so file types are visible.", new(Explorer, "HideFileExt"), new[] { N("Show extensions", 0), N("Hide extensions", 1) }),
        new TweakDefinition("hidden", "File Explorer", "Hidden files", "Show ordinary hidden files. Protected operating-system files stay protected.", new(Explorer, "Hidden"), new[] { N("Show hidden files", 1), N("Hide hidden files", 2) }),
        new TweakDefinition("compact", "File Explorer", "Compact spacing", "Reduce space between File Explorer rows on Windows 11.", new(Explorer, "UseCompactMode"), new[] { N("Compact", 1), N("Comfortable", 0) }, 22000),
        new TweakDefinition("launch", "File Explorer", "Open Explorer to", "Choose the initial location for new File Explorer windows.", new(Explorer, "LaunchTo"), new[] { N("This PC", 1), N("Home / Quick access", 2) }),
        new TweakDefinition("classic-menu", "Context menus", "Classic context menu", "Experimental compatibility override for Windows 11. Some builds ignore it. Restore removes only our override; sign out and back in to refresh Explorer.", new(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", ""), new[] { new TweakChoice("Use classic context menu", UserSettingValue.Text("")) }, 22000, true)
    };
    public static bool Allowed(UserSetting setting) => All.Any(t => t.Setting == setting);
    public static bool Supported(TweakDefinition tweak, int build) => build >= tweak.MinimumBuild;
    public static string Describe(TweakDefinition tweak, UserSettingValue value) => !value.Exists ? "Windows default" : tweak.Choices.FirstOrDefault(c => c.Value == value)?.Label ?? "Custom Windows value";
}
