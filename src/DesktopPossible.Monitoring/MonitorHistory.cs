using System;
using System.Collections.Generic;
using System.Linq;

namespace Desktop_Frames
{
    public readonly record struct MonitorSample(DateTimeOffset Timestamp, double? Value);
    public sealed record MonitorHour(DateTimeOffset Start, long Count, double Sum, double? Minimum,
        double? Maximum, long MissingCount, DateTimeOffset First, DateTimeOffset Last)
    {
        public double? Average => Count == 0 ? null : Sum / Count;
    }

    /// <summary>F-001-06: one in-memory, age-bounded history per shared monitor.</summary>
    public sealed class MonitorHistory
    {
        public static readonly TimeSpan DetailedRetention = TimeSpan.FromHours(8);
        public static readonly TimeSpan TotalRetention = TimeSpan.FromHours(176);
        private readonly Queue<MonitorSample> _samples = new();
        private readonly SortedDictionary<DateTimeOffset, MonitorHour> _hours = new();
        private DateTimeOffset? _lastTimestamp;

        public void Add(DateTimeOffset timestamp, double? value)
        {
            timestamp = timestamp.ToUniversalTime();
            if (_lastTimestamp.HasValue && timestamp <= _lastTimestamp.Value)
                throw new ArgumentException("History timestamps must be strictly increasing.");
            _lastTimestamp = timestamp;
            _samples.Enqueue(new MonitorSample(timestamp, value.HasValue && double.IsFinite(value.Value) ? value : null));
            Prune(timestamp);
        }

        public void Prune(DateTimeOffset now)
        {
            var boundary = now - DetailedRetention;
            var oldest = now - TotalRetention;
            while (_samples.TryPeek(out var sample) && sample.Timestamp < boundary)
            {
                _samples.Dequeue();
                var start = new DateTimeOffset(sample.Timestamp.Year, sample.Timestamp.Month, sample.Timestamp.Day,
                    sample.Timestamp.Hour, 0, 0, TimeSpan.Zero);
                if (start.AddHours(1) <= oldest) continue;
                _hours.TryGetValue(start, out var previous);
                bool valid = sample.Value.HasValue;
                _hours[start] = new MonitorHour(start,
                    (previous?.Count ?? 0) + (valid ? 1 : 0),
                    (previous?.Sum ?? 0) + (sample.Value ?? 0),
                    valid ? Math.Min(previous?.Minimum ?? sample.Value!.Value, sample.Value!.Value) : previous?.Minimum,
                    valid ? Math.Max(previous?.Maximum ?? sample.Value!.Value, sample.Value!.Value) : previous?.Maximum,
                    (previous?.MissingCount ?? 0) + (valid ? 0 : 1),
                    previous?.First ?? sample.Timestamp, sample.Timestamp);
            }
            foreach (var key in _hours.Keys.Where(k => k.AddHours(1) <= oldest).ToArray()) _hours.Remove(key);
        }

        public MonitorSample[] Samples() => _samples.ToArray();
        public MonitorHour[] Hours() => _hours.Values.ToArray();
    }
}
