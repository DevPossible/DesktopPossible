using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Desktop_Frames
{
    /// <summary>Windows-native CPU/memory measurements. Counters are created only for selected readings.</summary>
    public sealed class WindowsSensorProvider : IDisposable
    {
        private sealed class Counter : IDisposable
        {
            public IntPtr Query;
            public IntPtr Handle;
            public bool Primed;
            public void Dispose() { if (Query != IntPtr.Zero) PdhCloseQuery(Query); Query = IntPtr.Zero; }
        }

        private readonly Dictionary<string, Counter> _counters = new(StringComparer.Ordinal);

        public static IReadOnlyList<HardwareSensor> Discover()
        {
            var sensors = new List<HardwareSensor>
            {
                new("windows/cpu/total", "CPU · Total usage", "%", "Windows"),
                new("windows/memory/load", "Memory · Usage", "%", "Windows"),
                new("windows/memory/used", "Memory · Used", "GiB", "Windows"),
                new("windows/memory/available", "Memory · Available", "GiB", "Windows")
            };
            for (ushort group = 0; group < GetActiveProcessorGroupCount(); group++)
                for (uint core = 0; core < GetActiveProcessorCount(group); core++)
                    sensors.Add(new HardwareSensor($"windows/cpu/{group}/{core}", $"CPU · Logical processor {group}:{core}", "%", "Windows"));
            return sensors.ConvertAll(sensor => sensor with
            {
                DeviceKind = sensor.Key.StartsWith("windows/cpu/", StringComparison.Ordinal) ? "Cpu" : "Memory",
                DeviceId = sensor.Key.StartsWith("windows/cpu/", StringComparison.Ordinal) ? "windows/cpu" : "windows/memory",
                DeviceName = sensor.Key.StartsWith("windows/cpu/", StringComparison.Ordinal) ? "All processors (Windows)" : "System memory",
                Metric = sensor.Unit == "%" ? "Load" : "Data",
                ReadingName = sensor.Name[(sensor.Name.IndexOf('·') + 1)..].Trim()
            });
        }

        public MonitorReading Read(HardwareSensor sensor)
        {
            if (sensor.Key.StartsWith("windows/memory/", StringComparison.Ordinal))
            {
                var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
                if (!GlobalMemoryStatusEx(ref memory)) return new(null, "Windows memory reading failed");
                return sensor.Key switch
                {
                    "windows/memory/load" => new(memory.Load),
                    "windows/memory/used" => new((memory.Total - memory.Available) / 1073741824d),
                    "windows/memory/available" => new(memory.Available / 1073741824d),
                    _ => new(null, "Unknown Windows sensor")
                };
            }
            string? path = CounterPath(sensor.Key);
            if (path == null) return new(null, "Unknown Windows sensor");
            if (!_counters.TryGetValue(sensor.Key, out var counter))
            {
                counter = new Counter();
                if (PdhOpenQuery(null, IntPtr.Zero, out counter.Query) != 0 ||
                    PdhAddEnglishCounter(counter.Query, path, IntPtr.Zero, out counter.Handle) != 0)
                { counter.Dispose(); return new(null, "Windows counter unavailable"); }
                _counters[sensor.Key] = counter;
            }
            if (PdhCollectQueryData(counter.Query) != 0) { counter.Primed = false; return new(null, "Windows counter unavailable"); }
            if (!counter.Primed) { counter.Primed = true; return new(null, "Warming up"); }
            if (PdhGetFormattedCounterValue(counter.Handle, 0x200, out _, out var value) != 0 || value.Status > 1)
                return new(null, "Windows counter unavailable");
            return new(value.Value);
        }

        public static string? CounterPath(string key)
        {
            if (key == "windows/cpu/total") return @"\Processor Information(_Total)\% Processor Time";
            var parts = key.Split('/');
            if (parts.Length == 4 && parts[0] == "windows" && parts[1] == "cpu" &&
                ushort.TryParse(parts[2], out ushort group) && uint.TryParse(parts[3], out uint core))
                return $@"\Processor Information({group},{core})\% Processor Time";
            return null;
        }

        public void Dispose()
        {
            foreach (var counter in _counters.Values) counter.Dispose();
            _counters.Clear();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length, Load;
            public ulong Total, Available, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, Extended;
        }
        [StructLayout(LayoutKind.Explicit)]
        private struct CounterValue
        {
            [FieldOffset(0)] public uint Status;
            [FieldOffset(8)] public double Value;
        }
        [DllImport("kernel32.dll")] private static extern ushort GetActiveProcessorGroupCount();
        [DllImport("kernel32.dll")] private static extern uint GetActiveProcessorCount(ushort group);
        [DllImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQuery(string? source, IntPtr data, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
        [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out CounterValue value);
        [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    }
}
