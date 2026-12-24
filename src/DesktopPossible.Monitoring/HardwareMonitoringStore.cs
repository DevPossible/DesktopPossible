using System;
using System.IO;
using Newtonsoft.Json;

namespace Desktop_Frames
{
    /// <summary>F-001-01/02: global definitions; never replace an unreadable source with defaults.</summary>
    public sealed class HardwareMonitoringStore
    {
        private readonly string _path;
        public HardwareMonitoringStore(string path) => _path = path;

        public HardwareMonitoringConfiguration Load()
        {
            if (!File.Exists(_path)) return new HardwareMonitoringConfiguration();
            var configuration = JsonConvert.DeserializeObject<HardwareMonitoringConfiguration>(File.ReadAllText(_path))
                ?? throw new InvalidDataException("Hardware monitoring configuration is empty.");
            configuration.Validate();
            return configuration;
        }

        public void Save(HardwareMonitoringConfiguration configuration)
        {
            configuration.Validate();
            AtomicFile.WriteAllText(_path, JsonConvert.SerializeObject(configuration, Formatting.Indented));
        }

        public static T Copy<T>(T value) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value))
            ?? throw new InvalidDataException("Unable to copy monitoring settings.");

        public static HardwareMonitoringConfiguration PrepareRestore(HardwareMonitoringConfiguration configuration)
        {
            configuration.Validate();
            var copy = Copy(configuration);
            foreach (var monitor in copy.Monitors)
                foreach (var rule in monitor.Rules) rule.Actions.LaunchProcess = false;
            return copy;
        }
    }
}
