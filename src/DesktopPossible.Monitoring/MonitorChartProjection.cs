using System;
using System.Collections.Generic;
using System.Linq;

namespace Desktop_Frames
{
    public static class MonitorChartProjection
    {
        /// <summary>Keep summary values visible without connecting across incomplete or absent hours.</summary>
        public static MonitorSample[] ProjectHours(IReadOnlyList<MonitorHour> hours, Func<MonitorHour, double?> select)
        {
            var result = new List<MonitorSample>();
            MonitorHour? previous = null;
            foreach (var hour in hours)
            {
                if (previous != null && hour.Start > previous.Start.AddHours(1))
                    result.Add(new MonitorSample(previous.Start.AddHours(1), null));
                if (hour.MissingCount > 0) result.Add(new MonitorSample(hour.First, null));
                result.Add(new MonitorSample(hour.Last, select(hour)));
                if (hour.MissingCount > 0) result.Add(new MonitorSample(hour.Last, null));
                previous = hour;
            }
            return result.ToArray();
        }

        /// <summary>Bounds view work while retaining extrema. Buckets with missing data are gaps, never interpolated.</summary>
        public static MonitorSample[] Project(IReadOnlyList<MonitorSample> samples, int buckets)
        {
            if (buckets < 1 || buckets > 4096) throw new ArgumentOutOfRangeException(nameof(buckets));
            if (samples.Count <= buckets) return samples.ToArray();
            var result = new List<MonitorSample>(buckets * 4);
            for (int bucket = 0; bucket < buckets; bucket++)
            {
                int start = (int)((long)bucket * samples.Count / buckets);
                int end = (int)((long)(bucket + 1) * samples.Count / buckets);
                var items = Enumerable.Range(start, end - start).Select(i => samples[i]).ToArray();
                if (items.Any(p => !p.Value.HasValue))
                {
                    // Break the line across the entire unresolved pixel bucket; never hide a gap.
                    result.Add(new MonitorSample(items[0].Timestamp, null));
                    result.Add(new MonitorSample(items[^1].Timestamp, null));
                    continue;
                }
                var candidates = new[] { items[0], items.MinBy(p => p.Value), items.MaxBy(p => p.Value), items[^1] };
                result.AddRange(candidates.Distinct().OrderBy(p => p.Timestamp));
            }
            return result.ToArray();
        }
    }
}
