using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Desktop_Frames
{
    public sealed record SensorMetricGroup(string Id, string Name, string Description, HardwareSensor[] Readings);
    public sealed record SensorDeviceGroup(string Id, string Name, SensorMetricGroup[] Metrics, bool IsSystemInterface = false);
    public sealed record SensorCategoryGroup(string Id, string Name, string Description, SensorDeviceGroup[] Devices);

    /// <summary>Turns discovery into device/metric choices without changing monitoring identity.</summary>
    public static class HardwareSensorCatalog
    {
        public static SensorCategoryGroup[] Build(IEnumerable<HardwareSensor> sensors)
        {
            var readings = sensors.GroupBy(s => s.Key, StringComparer.Ordinal).Select(g => Normalize(g.First())).ToArray();
            // Windows counters describe the whole machine. Join a single physical CPU/memory device,
            // but keep the aggregate distinct on multi-socket machines rather than implying a match.
            foreach (string kind in new[] { "Cpu", "Memory" })
            {
                var physical = readings.Where(s => s.Provider != "Windows" && s.DeviceKind == kind)
                    .GroupBy(s => s.DeviceId, StringComparer.Ordinal).ToArray();
                if (physical.Length != 1) continue;
                var device = physical[0].First();
                for (int i = 0; i < readings.Length; i++)
                    if (readings[i].Provider == "Windows" && readings[i].DeviceKind == kind)
                        readings[i] = readings[i] with { DeviceId = device.DeviceId, DeviceName = device.DeviceName };
            }

            return readings.GroupBy(s => Category(s.DeviceKind).Id).Select(category =>
            {
                var info = Category(category.First().DeviceKind);
                var devices = category.GroupBy(s => s.DeviceId, StringComparer.Ordinal)
                    .OrderBy(g => g.First().DeviceName, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key, StringComparer.Ordinal).ToArray();
                var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                return new SensorCategoryGroup(info.Id, info.Name, info.Description, devices.Select(device =>
                {
                    string name = device.First().DeviceName;
                    int sameNames = devices.Count(d => d.First().DeviceName.Equals(name, StringComparison.OrdinalIgnoreCase));
                    names.TryGetValue(name, out int ordinal); names[name] = ++ordinal;
                    string label = sameNames > 1 ? $"{name} · device {ordinal}" : name;
                    return new SensorDeviceGroup(device.Key, label, device.GroupBy(s => s.Metric, StringComparer.Ordinal)
                        .Select(metric =>
                        {
                            var description = DescribeMetric(metric.Key);
                            return new SensorMetricGroup(metric.Key, description.Name, description.Description,
                                metric.OrderBy(ReadingPriority).ThenBy(s => Regex.Replace(s.ReadingName, @"\d+", m => m.Value.PadLeft(12, '0')), StringComparer.OrdinalIgnoreCase)
                                    .ThenBy(s => s.Key, StringComparer.Ordinal).ToArray());
                        }).OrderBy(m => MetricPriority(m.Id)).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
                        info.Id == "network" && IsSystemInterface(name));
                }).ToArray());
            }).OrderBy(c => CategoryOrder(c.Id)).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static string ReadingGuidance(HardwareSensor sensor)
        {
            string description = DescribeMetric(sensor.Metric).Description;
            string name = sensor.ReadingName;
            if (sensor.Key == "windows/cpu/total") description = "Overall CPU activity across all logical processors. Start here for a single CPU usage monitor.";
            else if (sensor.Key.StartsWith("windows/cpu/", StringComparison.Ordinal)) description = "Activity on one Windows logical processor. A logical processor can be a hardware thread rather than a whole physical core.";
            else if (sensor.Key == "windows/memory/load") description = "The percentage of physical memory currently in use. Start here for a single memory usage monitor.";
            else if (sensor.Metric == "Temperature" && name.Contains("package", StringComparison.OrdinalIgnoreCase))
                description = "The processor's package temperature reading. A useful starting point for CPU thermal monitoring; individual core readings are separate.";
            else if (sensor.Metric == "Temperature" && name.Contains("hot spot", StringComparison.OrdinalIgnoreCase))
                description = "The device's reported hot-spot temperature. It can differ from its overall or core temperature.";
            else if (sensor.Metric == "Temperature" && name.Contains("core", StringComparison.OrdinalIgnoreCase) && name.Contains("average", StringComparison.OrdinalIgnoreCase))
                description = "The provider's average core temperature. Individual cores can be hotter or cooler than this average.";
            else if (sensor.Metric == "Temperature" && name.Contains("core", StringComparison.OrdinalIgnoreCase) && name.Contains("max", StringComparison.OrdinalIgnoreCase))
                description = "The highest core temperature reported by the provider. A useful overview when you care about the hottest core.";
            else if (sensor.Metric == "Temperature" && name.Contains("core", StringComparison.OrdinalIgnoreCase))
                description = "Temperature reported for this core. Other cores and package sensors may report different temperatures.";
            return description + (sensor.Available == false
                ? " No value was available during discovery. You can add it, but it may need sensor access, a driver, or an active device before it reports data."
                : "");
        }

        public static bool IsDetailedReading(HardwareSensor sensor) => sensor.DeviceKind == "Cpu" &&
            (sensor.Key.StartsWith("windows/cpu/", StringComparison.Ordinal) && sensor.Key != "windows/cpu/total" ||
             Regex.IsMatch(sensor.ReadingName, @"\b(?:[PE]-)?Core\s*#?\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));

        private static bool IsSystemInterface(string name) => new[]
        {
            "-QoS Packet Scheduler", "-WFP ", "-Native WiFi Filter Driver", "-Virtual WiFi Filter Driver",
            "-Hyper-V Virtual Switch Extension Filter", "-Virtual Filtering Platform VMSwitch Extension", "(Kernel Debugger)"
        }.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase));

        private static HardwareSensor Normalize(HardwareSensor sensor)
        {
            bool cpu = sensor.Key.StartsWith("windows/cpu/", StringComparison.Ordinal);
            bool memory = sensor.Key.StartsWith("windows/memory/", StringComparison.Ordinal);
            string[] parts = sensor.Name.Split(new[] { " · " }, 2, StringSplitOptions.None);
            return sensor with
            {
                DeviceKind = string.IsNullOrWhiteSpace(sensor.DeviceKind) ? cpu ? "Cpu" : memory ? "Memory" : "Other" : sensor.DeviceKind,
                DeviceId = string.IsNullOrWhiteSpace(sensor.DeviceId) ? cpu ? "windows/cpu" : memory ? "windows/memory" : sensor.Key : sensor.DeviceId,
                DeviceName = string.IsNullOrWhiteSpace(sensor.DeviceName) ? cpu ? "All processors (Windows)" : memory ? "System memory" : parts[0] : sensor.DeviceName,
                Metric = string.IsNullOrWhiteSpace(sensor.Metric) ? sensor.Unit switch
                { "°C" => "Temperature", "%" => "Load", "RPM" => "Fan", "W" => "Power", "V" => "Voltage", "A" => "Current", "MHz" => "Clock", "GB" or "GiB" or "MB" => "Data", "B/s" => "Throughput", _ => "Other" } : sensor.Metric,
                ReadingName = string.IsNullOrWhiteSpace(sensor.ReadingName) ? parts[^1] : sensor.ReadingName
            };
        }

        private static (string Id, string Name, string Description) Category(string kind) => kind switch
        {
            "Cpu" => ("cpu", "Processors", "CPU activity, temperatures and power"),
            "GpuNvidia" or "GpuAmd" or "GpuIntel" => ("gpu", "Graphics", "GPU activity, temperatures and fans"),
            "Memory" => ("memory", "Memory", "RAM usage, capacity and available sensors"),
            "Storage" => ("storage", "Storage", "Drives, temperatures and activity"),
            "Motherboard" or "SuperIO" or "EmbeddedController" => ("board", "Motherboard", "Board sensors, voltages and fan headers"),
            "Network" => ("network", "Network", "Adapters, traffic and transfer rates"),
            "Cooler" or "TBalancer" or "Heatmaster" or "AquaComputer" => ("cooling", "Cooling & controllers", "Cooling devices, pumps and controllers"),
            "Psu" => ("power", "Power supplies", "Power supply sensors"),
            "Battery" => ("battery", "Batteries", "Charge, capacity and power"),
            _ => ("other", "Other hardware", "Additional device sensors")
        };

        private static int CategoryOrder(string id) => Array.IndexOf(new[] { "cpu", "gpu", "memory", "storage", "board", "cooling", "network", "power", "battery", "other" }, id);
        private static int MetricPriority(string id) => id switch { "Temperature" => 0, "Load" => 1, "Fan" => 2, "Power" => 3, "Data" or "SmallData" => 4, _ => 5 };
        private static int ReadingPriority(HardwareSensor sensor) => sensor.Key is "windows/cpu/total" or "windows/memory/load" ? 0 :
            sensor.ReadingName.Contains("package", StringComparison.OrdinalIgnoreCase) || sensor.ReadingName.Contains("total", StringComparison.OrdinalIgnoreCase) ? 1 : 2;

        private static (string Name, string Description) DescribeMetric(string metric) => metric switch
        {
            "Temperature" => ("Temperature", "How hot the selected part is, in degrees Celsius. Use this for thermal alerts."),
            "Load" => ("Usage", "How busy a component is, or how much of its capacity is in use, as a percentage."),
            "Fan" => ("Fan speed", "How fast a fan is turning, in revolutions per minute (RPM). Zero can be normal when a fan is stopped."),
            "Power" => ("Power", "Electrical power reported by this part, in watts."),
            "Clock" => ("Clock speed", "The component's operating clock speed, in MHz. It can change with workload and power saving."),
            "Data" or "SmallData" => ("Capacity & data", "An amount of memory or data. Check the reading name and unit to distinguish used, available and total capacity."),
            "Throughput" => ("Transfer speed", "The rate of data transfer, in bytes per second."),
            "Voltage" => ("Voltage", "Electrical voltage reported by a device or board sensor, in volts."),
            "Current" => ("Current", "Electrical current reported by the sensor, in amperes."),
            "Control" => ("Control level", "The reported control setting, often a fan or pump percentage. Monitoring reads it; it does not change the setting."),
            "Level" => ("Level", "A reported percentage level, such as battery charge or remaining life. The reading name identifies what it measures."),
            "Flow" => ("Flow rate", "Liquid flow reported by a cooling sensor, in liters per hour."),
            "Energy" => ("Energy", "An accumulated or stored amount of energy. Check the unit shown for this reading."),
            "Frequency" => ("Frequency", "Frequency reported by the device, in hertz."),
            "Humidity" => ("Humidity", "Humidity reported by the sensor, as a percentage."),
            "TimeSpan" => ("Time", "A time measurement reported by the device. Check its reading name and unit."),
            "Factor" => ("Device statistics", "Device-specific statistics, such as storage health counters. The reading name identifies what is being measured."),
            _ => (string.IsNullOrWhiteSpace(metric) || metric == "Other" ? "Other readings" : metric, "An additional reading exposed by this device. Check its name and unit before adding it.")
        };
    }
}
