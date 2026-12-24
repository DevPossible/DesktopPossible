using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

public sealed class FeatureState
{
    public FeaturePackage Package { get; }
    public bool Enabled { get; internal set; }
    public IAppFeature? Instance { get; internal set; }
    public bool Attempted { get; internal set; }
    public string? Error { get; internal set; }
    public bool Loaded => Instance != null;
    public bool RestartRequired => Attempted && (!Enabled || Error != null);
    public string Status => Error != null ? "Load failed; restart to retry. " + Error :
        Loaded ? Enabled ? "Loaded" : "Loaded until restart; disabled for next launch" : "Not loaded";
    public FeatureState(FeaturePackage package, bool enabled) { Package = package; Enabled = enabled; }
}

/// <summary>Deterministic feature lifecycle; no hot unload or implicit loading during discovery.</summary>
public sealed class FeatureRuntime
{
    private readonly Func<FeaturePackage, IAppFeature> _load;
    private readonly Action<string, bool> _save;
    private bool _stopped;
    public IReadOnlyList<FeatureState> Features { get; }
    public event Action? Changed;
    public FeatureRuntime(IEnumerable<FeaturePackage> packages, IReadOnlyDictionary<string, bool> enabled,
        Func<FeaturePackage, IAppFeature> load, Action<string, bool> save)
    {
        _load = load; _save = save;
        Features = packages.Select(p => new FeatureState(p, enabled.TryGetValue(p.Manifest.Id, out bool value) && value)).ToArray();
    }
    public void StartEnabled()
    {
        if (_stopped) return;
        foreach (var state in Features.Where(f => f.Enabled)) Load(state);
        Changed?.Invoke();
    }
    public void SetEnabled(string id, bool enabled)
    {
        if (_stopped) throw new InvalidOperationException("The application is stopping.");
        var state = Features.Single(f => f.Package.Manifest.Id == id);
        _save(id, enabled); // a failed write must not change either the current or next-launch behavior
        state.Enabled = enabled;
        if (enabled) Load(state);
        Changed?.Invoke();
    }
    private void Load(FeatureState state)
    {
        if (state.Attempted) return;
        state.Attempted = true;
        IAppFeature? feature = null;
        try { feature = _load(state.Package); feature.Start(); state.Instance = feature; }
        catch (Exception ex)
        {
            try { feature?.Stop(); } catch { }
            state.Error = ex.GetType().Name;
        }
    }
    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        foreach (var state in Features.Reverse())
            try { state.Instance?.Stop(); } catch { /* one failed plugin cannot prevent other cleanup */ }
    }
}

public sealed class FeaturePreferences
{
    public int Version { get; set; } = 1;
    public Dictionary<string, bool> Enabled { get; set; } = new(StringComparer.Ordinal);
    public static FeaturePreferences Load(string path, IEnumerable<FeaturePackage> packages, string dataRoot)
    {
        if (File.Exists(path))
        {
            var saved = JsonConvert.DeserializeObject<FeaturePreferences>(File.ReadAllText(path));
            if (saved == null || saved.Version != 1 || saved.Enabled == null) throw new InvalidDataException("Invalid Plugins.json; original settings preserved.");
            return saved;
        }
        var preferences = new FeaturePreferences();
        foreach (var package in packages)
        {
            bool existing = false;
            foreach (string file in package.Manifest.ExistingDataFiles)
            {
                string source = Path.Combine(dataRoot, file);
                if (!File.Exists(source)) continue;
                // Migration reads JSON metadata only; never initializes a disabled plugin to inspect data.
                try { existing |= JObject.Parse(File.ReadAllText(source))["Monitors"] is JArray monitors && monitors.Count > 0; }
                catch (JsonException) { /* preserve malformed feature data for its own UI to diagnose after enable */ }
            }
            preferences.Enabled[package.Manifest.Id] = existing;
        }
        preferences.Save(path); return preferences;
    }
    public void Save(string path) => AtomicFile.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
}
