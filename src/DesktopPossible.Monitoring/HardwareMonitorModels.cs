using System;
using System.Collections.Generic;
using System.Linq;

namespace Desktop_Frames
{
    public enum MonitorVisualization { Number, Bar, Gauge, History }
    public enum MonitoringLayout { Horizontal, Cards, Grid }
    public enum MonitorCondition { Above, Below, NoData }
    public enum MonitorEventKind { Triggered, Reminder, Recovered }

    public sealed record HardwareSensor(string Key, string Name, string Unit, string Provider)
    {
        // Discovery metadata is additive; existing saved monitors keep their original sensor keys.
        public string DeviceKind { get; init; } = "";
        public string DeviceId { get; init; } = "";
        public string DeviceName { get; init; } = "";
        public string Metric { get; init; } = "";
        public string ReadingName { get; init; } = "";
        public bool? Available { get; init; }
    }
    public readonly record struct MonitorReading(double? Value, string Status = "")
    {
        public bool IsValid => Value.HasValue && double.IsFinite(Value.Value);
        public double? ProviderTemperatureLimit { get; init; }
    }

    public sealed class MonitorActions
    {
        public bool Visual { get; set; } = true;
        public bool DesktopNotification { get; set; }
        public bool Sound { get; set; }
        public bool Pushbullet { get; set; }
        public bool AllDevices { get; set; } = true;
        public List<string> DeviceIds { get; set; } = new();
        public bool LaunchProcess { get; set; }
        public string Executable { get; set; } = "";
        public string WorkingDirectory { get; set; } = "";
        public List<string> Arguments { get; set; } = new();
    }

    public sealed class MonitorRule
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "Alert";
        public bool Enabled { get; set; } = true;
        public MonitorCondition Condition { get; set; }
        public double Threshold { get; set; } = 90;
        public double RecoveryThreshold { get; set; } = 85;
        public int DurationSeconds { get; set; }
        public int RepeatSeconds { get; set; }
        public bool NotifyRecovery { get; set; }
        public MonitorActions Actions { get; set; } = new();

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Name))
                throw new ArgumentException("Every rule needs an ID and name.");
            if (!Enum.IsDefined(Condition) || !double.IsFinite(Threshold) || !double.IsFinite(RecoveryThreshold))
                throw new ArgumentException("Choose a valid condition and finite thresholds.");
            if (DurationSeconds < 0 || RepeatSeconds < 0)
                throw new ArgumentException("Alert durations cannot be negative.");
            if (Condition == MonitorCondition.Above && RecoveryThreshold > Threshold ||
                Condition == MonitorCondition.Below && RecoveryThreshold < Threshold)
                throw new ArgumentException("The recovery threshold must be on the safe side of the trigger threshold.");
            if (Condition == MonitorCondition.NoData && DurationSeconds < 1)
                throw new ArgumentException("A no-data timeout must be at least one second.");
            if (Actions == null || Actions.DeviceIds == null || Actions.Arguments == null ||
                Actions.DeviceIds.Any(string.IsNullOrWhiteSpace) || Actions.Arguments.Any(a => a == null))
                throw new ArgumentException("Invalid alert action settings.");
            if (Actions.Pushbullet && !Actions.AllDevices && Actions.DeviceIds.Count == 0)
                throw new ArgumentException("Select at least one Pushbullet device or choose all devices.");
            if (Actions.LaunchProcess && !System.IO.Path.IsPathFullyQualified(Actions.Executable ?? ""))
                throw new ArgumentException("Choose an absolute executable path.");
            if (Actions.LaunchProcess && !string.Equals(System.IO.Path.GetExtension(Actions.Executable), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose an executable (.exe); scripts require an explicitly chosen interpreter.");
            if (!string.IsNullOrWhiteSpace(Actions.WorkingDirectory) && !System.IO.Path.IsPathFullyQualified(Actions.WorkingDirectory))
                throw new ArgumentException("Working directory must be an absolute path.");
            if (Actions.LaunchProcess)
                foreach (string argument in Actions.Arguments)
                    MonitorArgumentTemplate.Expand(argument, new HardwareMonitorDefinition(), this,
                        new MonitorAlertEvent("", Id, 0, MonitorEventKind.Triggered, null, DateTimeOffset.UnixEpoch));
        }
    }

    public sealed class HardwareMonitorDefinition
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public HardwareSensor Sensor { get; set; } = new("", "", "", "");
        public string Name { get; set; } = "";
        public bool Enabled { get; set; } = true;
        public int IntervalSeconds { get; set; } = 5;
        public List<MonitorRule> Rules { get; set; } = new();
        public MonitorHealthSettings Health { get; set; } = new();

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Name) || Sensor == null ||
                string.IsNullOrWhiteSpace(Sensor.Key) || string.IsNullOrWhiteSpace(Sensor.Provider))
                throw new ArgumentException("Every monitor needs a name and a sensor.");
            if (IntervalSeconds < 1 || IntervalSeconds > 3600)
                throw new ArgumentException("Update interval must be between 1 and 3600 seconds.");
            if (Rules == null || Rules.Any(r => r == null)) throw new ArgumentException("Invalid alert rules.");
            if (Health == null) throw new ArgumentException("Invalid health range settings.");
            Health.Validate();
            foreach (var rule in Rules) rule.Validate();
            if (Rules.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != Rules.Count)
                throw new ArgumentException("Rule IDs must be unique within a monitor.");
        }
    }

    public sealed class HardwareMonitoringConfiguration
    {
        public int Version { get; set; } = 1;
        public List<HardwareMonitorDefinition> Monitors { get; set; } = new();

        public void Validate()
        {
            if (Version != 1) throw new ArgumentException("Unsupported hardware monitoring configuration version.");
            if (Monitors == null || Monitors.Any(m => m == null)) throw new ArgumentException("Invalid monitor list.");
            foreach (var monitor in Monitors) monitor.Validate();
            if (Monitors.Select(m => m.Id).Distinct(StringComparer.Ordinal).Count() != Monitors.Count ||
                Monitors.Select(m => m.Sensor.Key).Distinct(StringComparer.Ordinal).Count() != Monitors.Count)
                throw new ArgumentException("Only one monitor per hardware reading is allowed.");
        }
    }

    public sealed class MonitorPlacement
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string MonitorId { get; set; } = "";
        public MonitorVisualization Visualization { get; set; }
        public double Minimum { get; set; }
        public double Maximum { get; set; } = 100;
        public bool ShowHealth { get; set; }
    }

    public sealed record MonitorAlertEvent(string MonitorId, string RuleId, long Episode,
        MonitorEventKind Kind, double? Value, DateTimeOffset Timestamp);
}
