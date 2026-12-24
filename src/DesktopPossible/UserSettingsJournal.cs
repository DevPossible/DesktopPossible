using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Desktop_Frames;

public sealed record UserSetting(string Key, string Name);
public sealed record UserSettingValue(bool Exists, RegistryValueKind Kind, string Data, bool KeyExisted = true)
{
    public static UserSettingValue Number(int value) => new(true, RegistryValueKind.DWord, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    public static UserSettingValue Text(string value) => new(true, RegistryValueKind.String, value);
}
public interface IUserSettings
{
    UserSettingValue Read(UserSetting setting);
    void Write(UserSetting setting, UserSettingValue value);
}
public sealed class WindowsUserSettings : IUserSettings
{
    public UserSettingValue Read(UserSetting setting)
    {
        using var key = Registry.CurrentUser.OpenSubKey(setting.Key);
        if (key == null || !key.GetValueNames().Contains(setting.Name, StringComparer.OrdinalIgnoreCase)) return new(false, RegistryValueKind.String, "", key != null);
        var kind = key.GetValueKind(setting.Name); object? value = key.GetValue(setting.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return new(true, kind, kind == RegistryValueKind.Binary ? Convert.ToBase64String((byte[])value!) :
            kind == RegistryValueKind.MultiString ? System.Text.Json.JsonSerializer.Serialize((string[])value!) : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "");
    }
    public void Write(UserSetting setting, UserSettingValue value)
    {
        if (!value.Exists)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(setting.Key, true)) key?.DeleteValue(setting.Name, false);
            if (!value.KeyExisted)
            {
                bool empty; using (var key = Registry.CurrentUser.OpenSubKey(setting.Key)) empty = key is { SubKeyCount: 0, ValueCount: 0 };
                if (empty) Registry.CurrentUser.DeleteSubKey(setting.Key, false);
            }
            return;
        }
        object data = value.Kind switch
        {
            RegistryValueKind.DWord => int.Parse(value.Data, System.Globalization.CultureInfo.InvariantCulture),
            RegistryValueKind.QWord => long.Parse(value.Data, System.Globalization.CultureInfo.InvariantCulture),
            RegistryValueKind.Binary => Convert.FromBase64String(value.Data),
            RegistryValueKind.MultiString => System.Text.Json.JsonSerializer.Deserialize<string[]>(value.Data)!,
            _ => value.Data
        };
        using var writable = Registry.CurrentUser.CreateSubKey(setting.Key); writable.SetValue(setting.Name, data, value.Kind);
    }
}
public sealed class SettingChange
{
    public UserSetting Setting { get; set; } = new("", "");
    public UserSettingValue Before { get; set; } = new(false, RegistryValueKind.String, "");
    public UserSettingValue Applied { get; set; } = new(false, RegistryValueKind.String, "");
}
/// <summary>Durable per-feature undo. External edits are never overwritten by undo.</summary>
public sealed class UserSettingsJournal
{
    private readonly IUserSettings _settings;
    private readonly string _path;
    private readonly Func<UserSetting, bool> _allowed;
    public UserSettingsJournal(IUserSettings settings, string path, Func<UserSetting, bool> allowed) { _settings = settings; _path = path; _allowed = allowed; }
    public IReadOnlyList<SettingChange> Changes()
    {
        var changes = FeatureJson.Read(_path, () => new List<SettingChange>());
        if (changes.Any(c => c == null || c.Setting == null || c.Before == null || c.Applied == null || !_allowed(c.Setting))) throw new InvalidDataException("Undo data contains unsupported settings; it has been preserved.");
        return changes;
    }
    public void Apply(UserSetting setting, UserSettingValue value)
    {
        if (!_allowed(setting)) throw new ArgumentException("This setting is not supported.");
        var changes = Changes().ToList(); var existing = changes.SingleOrDefault(c => c.Setting == setting); var current = _settings.Read(setting);
        if (existing != null && current != existing.Applied) throw new InvalidOperationException("This setting changed outside DesktopPossible. Undo or forget its previous change before applying again.");
        var before = existing?.Before ?? current; changes.RemoveAll(c => c.Setting == setting);
        changes.Add(new() { Setting = setting, Before = before, Applied = value });
        FeatureJson.Write(_path, changes); // recovery survives a process exit between saving and writing the registry
        try { _settings.Write(setting, value); }
        catch
        {
            // A failed write leaves a recoverable entry. Undo also recognizes the unchanged original value.
            throw;
        }
    }
    public bool Undo(UserSetting setting)
    {
        var changes = Changes().ToList(); var change = changes.SingleOrDefault(c => c.Setting == setting); if (change == null) return false;
        var current = _settings.Read(setting);
        if (current != change.Applied && current != change.Before) throw new InvalidOperationException("Windows or another app changed this value. Restore was stopped to preserve that change. Use Forget undo to accept the current value.");
        _settings.Write(setting, change.Before); changes.Remove(change); FeatureJson.Write(_path, changes); return true;
    }
    public void Forget(UserSetting setting) { var changes = Changes().Where(c => c.Setting != setting).ToList(); FeatureJson.Write(_path, changes); }
}
