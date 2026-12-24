using System;
using System.Globalization;

namespace Desktop_Frames;

public enum MonitorHealthMode { Automatic, Custom }
public enum MonitorRangeDirection { HighIsBad, LowIsBad }
public enum MonitorHealthLevel { Unknown, Normal, Busy, Warning, Critical }

public sealed class MonitorHealthSettings
{
    public MonitorHealthMode Mode { get; set; }
    public MonitorRangeDirection Direction { get; set; }
    public double Warning { get; set; } = 85;
    public double Critical { get; set; } = 95;
    public double RecoveryMargin { get; set; } = 2;

    public void Validate()
    {
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(Direction)) throw new ArgumentException("Choose a valid health range mode and direction.");
        if (Mode != MonitorHealthMode.Custom) return;
        double gap = Direction == MonitorRangeDirection.HighIsBad ? Critical - Warning : Warning - Critical;
        if (!double.IsFinite(Warning) || !double.IsFinite(Critical) || !double.IsFinite(gap) || gap <= 0 ||
            !double.IsFinite(RecoveryMargin) || RecoveryMargin < 0 || RecoveryMargin >= gap ||
            !double.IsFinite(Warning - RecoveryMargin) || !double.IsFinite(Warning + RecoveryMargin))
            throw new ArgumentException("Use finite warning and critical thresholds in severity order, with a recovery margin smaller than their separation.");
    }
}

public sealed record MonitorHealthRange(double? Warning, double? Critical, MonitorRangeDirection Direction,
    double RecoveryMargin, string Source, double? ProviderLimit = null, bool Activity = false, bool IsFallback = false)
{
    public bool HasBands => Warning.HasValue && Critical.HasValue;
    public string Caption(string unit)
    {
        if (Activity) return "0–100% utilization · busy ≥ 90%";
        if (!HasBands) return "Set ranges in the shared monitor settings";
        string sign = Direction == MonitorRangeDirection.HighIsBad ? "≥" : "≤";
        string normal = Direction == MonitorRangeDirection.HighIsBad ? "<" : ">";
        return $"Normal {normal} {Warning:G4} {unit}\nWarning {sign} {Warning:G4} · Critical {sign} {Critical:G4} {unit}\n{Source}";
    }
}

public sealed record MonitorHealthStatus(MonitorHealthLevel Level, string Label, string Detail, MonitorHealthRange Range);

/// <summary>Shared visual guidance only. Never creates alert events or executes actions.</summary>
public sealed class MonitorHealthEvaluator
{
    private MonitorHealthRange? _previousRange;
    private MonitorHealthLevel _previous;

    public static MonitorHealthRange Resolve(HardwareMonitorDefinition monitor, MonitorReading reading)
    {
        var settings = monitor.Health;
        if (settings.Mode == MonitorHealthMode.Custom)
            return new(settings.Warning, settings.Critical, settings.Direction, settings.RecoveryMargin, "Custom ranges");
        var sensor = monitor.Sensor;
        bool temperature = sensor.Unit == "°C";
        string name = string.IsNullOrEmpty(sensor.ReadingName) ? sensor.Name : sensor.ReadingName;
        if (temperature && name.Contains("Distance to TjMax", StringComparison.OrdinalIgnoreCase))
            return new(10, 5, MonitorRangeDirection.LowIsBad, 2, "Suggested headroom ranges");
        if (temperature && reading.ProviderTemperatureLimit is double limit && double.IsFinite(limit) && limit is >= 30 and <= 150)
            return new(limit - 15, limit - 5, MonitorRangeDirection.HighIsBad, 2, "Suggested from provider TjMax", limit);
        if (temperature) return TemperatureFallback(sensor, name);
        if (sensor.Key.StartsWith("windows/cpu/", StringComparison.Ordinal) ||
            sensor.DeviceKind == "Cpu" && sensor.Metric == "Load")
            return new(90, null, MonitorRangeDirection.HighIsBad, 2, "CPU activity, not a fault", Activity: true);
        return new(null, null, MonitorRangeDirection.HighIsBad, 0, "Range unknown");
    }

    private static MonitorHealthRange TemperatureFallback(HardwareSensor sensor, string name)
    {
        // App guidance, not hardware specifications. Stable keys also cover saved sensors without discovery metadata.
        bool Key(string prefix) => sensor.Key.StartsWith("lhm/" + prefix + "/", StringComparison.OrdinalIgnoreCase);
        MonitorHealthRange Suggested(double warning, double critical, string kind) =>
            new(warning, critical, MonitorRangeDirection.HighIsBad, 2, "Suggested fallback · " + kind, IsFallback: true);
        if (string.Equals(sensor.DeviceKind, "Cpu", StringComparison.OrdinalIgnoreCase) || Key("intelcpu") || Key("amdcpu") || Key("cpu"))
            return Suggested(85, 95, "CPU temperature");
        if ((sensor.DeviceKind ?? "").StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) ||
            sensor.Key.StartsWith("lhm/gpu-", StringComparison.OrdinalIgnoreCase) || Key("gpu"))
        {
            bool hotspot = name.Contains("hot spot", StringComparison.OrdinalIgnoreCase) || name.Contains("hotspot", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("junction", StringComparison.OrdinalIgnoreCase) || name.Contains("memory", StringComparison.OrdinalIgnoreCase);
            return hotspot ? Suggested(90, 100, "GPU hotspot / memory temperature") : Suggested(80, 90, "GPU temperature");
        }
        if (string.Equals(sensor.DeviceKind, "Storage", StringComparison.OrdinalIgnoreCase) || Key("nvme") || Key("hdd") || Key("ssd") || Key("storage"))
            return Suggested(60, 70, "storage temperature");
        return Suggested(70, 85, "general temperature");
    }

    public MonitorHealthStatus Evaluate(HardwareMonitorDefinition monitor, MonitorReading reading)
    {
        var range = Resolve(monitor, reading);
        if (range != _previousRange) _previous = MonitorHealthLevel.Unknown;
        _previousRange = range;
        MonitorHealthStatus Result(MonitorHealthLevel level, string label, string detail)
        { _previous = level; return new(level, label, detail, range); }
        if (!monitor.Enabled) return Result(MonitorHealthLevel.Unknown, "? Disabled", "Monitoring is disabled.");
        if (!reading.IsValid) return Result(MonitorHealthLevel.Unknown, "? Unavailable", string.IsNullOrWhiteSpace(reading.Status) ? "No valid reading." : reading.Status);
        double value = reading.Value!.Value;
        if (range.Activity)
        {
            bool busy = value >= (_previous == MonitorHealthLevel.Busy ? 88 : 90);
            return Result(busy ? MonitorHealthLevel.Busy : MonitorHealthLevel.Normal, busy ? "● Busy" : "✓ Normal activity", "High CPU utilization indicates work, not overheating or a hardware fault.");
        }
        if (!range.HasBands) return Result(MonitorHealthLevel.Unknown, "? Range unknown", "No reliable automatic range is available. Set custom ranges for this monitor.");
        bool Bad(double threshold) => range.Direction == MonitorRangeDirection.HighIsBad ? value >= threshold : value <= threshold;
        double Recovery(double threshold) => threshold + (range.Direction == MonitorRangeDirection.HighIsBad ? -range.RecoveryMargin : range.RecoveryMargin);
        bool critical = Bad(range.Critical!.Value) || _previous == MonitorHealthLevel.Critical && Bad(Recovery(range.Critical.Value));
        bool warning = Bad(range.Warning!.Value) || _previous is MonitorHealthLevel.Warning or MonitorHealthLevel.Critical && Bad(Recovery(range.Warning.Value));
        string basis = range.Source == "Custom ranges" ? "configured" : "suggested";
        string detail = critical ? $"At or above the {basis} critical severity; check cooling or workload." :
            warning ? $"In the {basis} warning range; watch for sustained readings." : $"Within the {basis} normal range; this is not a guarantee of hardware health.";
        if (range.ProviderLimit.HasValue) detail += $" Provider TjMax: {range.ProviderLimit:G4} °C (the provider may estimate this). Suggested warning is 15 °C below it; critical is 5 °C below it.";
        if (range.IsFallback) detail += " No usable provider limit was supplied. These are suggested app defaults, not device-specific limits. Override them in Monitors → Edit → Ranges & status → Custom.";
        detail += $" Recovery margin: {range.RecoveryMargin.ToString("G4", CultureInfo.CurrentCulture)} {monitor.Sensor.Unit}. Status can remain elevated until the reading crosses that margin. Notifications are configured separately in Alerts.";
        return Result(critical ? MonitorHealthLevel.Critical : warning ? MonitorHealthLevel.Warning : MonitorHealthLevel.Normal,
            critical ? "! Critical" : warning ? "⚠ Warning" : "✓ Normal", detail);
    }
}
