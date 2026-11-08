using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Desktop_Frames
{
    public sealed record HardwareMonitorSnapshot(HardwareMonitorDefinition Definition, MonitorReading Reading,
        DateTimeOffset? LastRead, bool Alarm, MonitorSample[] Samples, MonitorHour[] Hours)
    {
        public MonitorHealthStatus? Health { get; init; }
    }

    /// <summary>
    /// F-001-02/03: deterministic shared runtime. The application serializes access to this object.
    /// All scheduling uses monotonic elapsed time; UTC is only a history/display coordinate.
    /// </summary>
    public sealed class HardwareMonitoringEngine
    {
        private sealed class State
        {
            public HardwareMonitorDefinition Definition = new();
            public readonly MonitorHistory History = new();
            public readonly Dictionary<string, MonitorAlertEvaluator> Rules = new(StringComparer.Ordinal);
            public MonitorReading Reading = new(null, "Waiting for first reading");
            public DateTimeOffset? LastRead;
            public TimeSpan NextRead;
            public TimeSpan? LastObservation;
            public readonly MonitorHealthEvaluator HealthEvaluator = new();
            public MonitorHealthStatus? Health;
        }

        private readonly Dictionary<string, State> _states = new(StringComparer.Ordinal);
        private readonly List<MonitorAlertEvent> _events = new();
        private TimeSpan _elapsed;

        public void Configure(HardwareMonitoringConfiguration configuration, TimeSpan elapsed)
        {
            configuration.Validate();
            CheckTime(elapsed);
            var copy = HardwareMonitoringStore.Copy(configuration);
            foreach (string id in _states.Keys.Except(copy.Monitors.Select(m => m.Id)).ToArray()) _states.Remove(id);
            foreach (var definition in copy.Monitors)
            {
                if (!_states.TryGetValue(definition.Id, out var state) || state.Definition.Sensor.Key != definition.Sensor.Key)
                    _states[definition.Id] = state = new State { NextRead = elapsed };
                var previous = state.Definition;
                bool enabledChanged = previous.Enabled != definition.Enabled;
                foreach (string id in state.Rules.Keys.Except(definition.Rules.Select(r => r.Id)).ToArray()) state.Rules.Remove(id);
                foreach (var rule in definition.Rules)
                {
                    var old = previous.Rules.FirstOrDefault(r => r.Id == rule.Id);
                    if (!state.Rules.ContainsKey(rule.Id) || enabledChanged || JsonConvert.SerializeObject(old) != JsonConvert.SerializeObject(rule))
                    {
                        var evaluator = new MonitorAlertEvaluator();
                        evaluator.Evaluate(rule, new MonitorReading(null), elapsed);
                        state.Rules[rule.Id] = evaluator;
                    }
                }
                if (enabledChanged || previous.IntervalSeconds != definition.IntervalSeconds) state.NextRead = elapsed;
                state.Definition = definition;
                if (!definition.Enabled) state.Reading = new MonitorReading(null, "Disabled");
                state.Health = state.HealthEvaluator.Evaluate(definition, state.Reading);
            }
            _events.Clear(); // configuration edits invalidate queued decisions
        }

        public HardwareMonitorDefinition[] TakeDue(TimeSpan elapsed)
        {
            CheckTime(elapsed);
            var due = _states.Values.Where(s => s.Definition.Enabled && s.NextRead <= elapsed).ToArray();
            foreach (var state in due) state.NextRead = elapsed + TimeSpan.FromSeconds(state.Definition.IntervalSeconds);
            return due.Select(s => HardwareMonitoringStore.Copy(s.Definition)).ToArray();
        }

        /// <summary>Refresh added, enabled readings now without resetting their history or alerts.</summary>
        public HardwareMonitorDefinition[] TakeRefresh(TimeSpan elapsed)
        {
            CheckTime(elapsed);
            foreach (var state in _states.Values.Where(s => s.Definition.Enabled)) state.NextRead = elapsed;
            return TakeDue(elapsed);
        }

        public void Observe(string monitorId, MonitorReading reading, DateTimeOffset timestamp, TimeSpan elapsed)
        {
            CheckTime(elapsed);
            if (!_states.TryGetValue(monitorId, out var state) || !state.Definition.Enabled) return;
            if (!reading.IsValid) reading = new MonitorReading(null, string.IsNullOrWhiteSpace(reading.Status) ? "Unavailable" : reading.Status);
            bool missedInterval = state.LastObservation.HasValue && elapsed - state.LastObservation.Value > TimeSpan.FromSeconds(state.Definition.IntervalSeconds * 1.5 + 1);
            if (missedInterval)
            {
                foreach (var rule in state.Definition.Rules.Where(r => r.Condition != MonitorCondition.NoData))
                    state.Rules[rule.Id].Evaluate(rule, new MonitorReading(null), elapsed);
                if (state.LastRead.HasValue && state.LastRead.Value.AddSeconds(state.Definition.IntervalSeconds) < timestamp)
                    state.History.Add(state.LastRead.Value.AddSeconds(state.Definition.IntervalSeconds), null);
            }
            state.LastObservation = elapsed;
            state.Reading = reading;
            state.Health = state.HealthEvaluator.Evaluate(state.Definition, reading);
            // Wall-clock adjustments never corrupt the ordered queue. Show the new current value,
            // but wait for UTC to advance before adding another historical point.
            if (!state.LastRead.HasValue || timestamp > state.LastRead.Value)
            {
                state.History.Add(timestamp, reading.Value);
                state.LastRead = timestamp;
            }
            foreach (var rule in state.Definition.Rules) Evaluate(state, rule, reading, timestamp, elapsed);
        }

        public void Maintain(DateTimeOffset now, TimeSpan elapsed)
        {
            CheckTime(elapsed);
            foreach (var state in _states.Values)
            {
                state.History.Prune(now);
                if (!state.Definition.Enabled) continue;
                if (state.Reading.IsValid && state.LastObservation.HasValue &&
                    elapsed - state.LastObservation.Value > TimeSpan.FromSeconds(state.Definition.IntervalSeconds * 1.5 + 1))
                {
                    state.Reading = new MonitorReading(null, "Reading overdue");
                    state.Health = state.HealthEvaluator.Evaluate(state.Definition, state.Reading);
                    foreach (var rule in state.Definition.Rules.Where(r => r.Condition != MonitorCondition.NoData))
                        state.Rules[rule.Id].Evaluate(rule, state.Reading, elapsed);
                }
                foreach (var rule in state.Definition.Rules.Where(r => r.Condition == MonitorCondition.NoData))
                    Evaluate(state, rule, new MonitorReading(null), now, elapsed);
            }
        }

        private void Evaluate(State state, MonitorRule rule, MonitorReading reading, DateTimeOffset now, TimeSpan elapsed)
        {
            var evaluator = state.Rules[rule.Id];
            var kind = evaluator.Evaluate(rule, reading, elapsed);
            if (kind.HasValue && (kind != MonitorEventKind.Recovered || rule.NotifyRecovery))
                _events.Add(new MonitorAlertEvent(state.Definition.Id, rule.Id, evaluator.Episode, kind.Value, reading.Value, now));
        }

        public MonitorAlertEvent[] DrainEvents()
        {
            var result = _events.ToArray();
            _events.Clear();
            return result;
        }

        public HardwareMonitorSnapshot[] Snapshot(bool includeHistory = true) => _states.Values.Select(state =>
            new HardwareMonitorSnapshot(HardwareMonitoringStore.Copy(state.Definition), state.Reading, state.LastRead,
                state.Definition.Enabled && state.Definition.Rules.Any(rule => rule.Enabled && rule.Actions.Visual && state.Rules[rule.Id].Active),
                includeHistory ? state.History.Samples() : Array.Empty<MonitorSample>(),
                includeHistory ? state.History.Hours() : Array.Empty<MonitorHour>()) { Health = state.Health }).ToArray();

        public HardwareMonitorSnapshot? SnapshotMonitor(string id, bool includeHistory = true)
        {
            if (!_states.TryGetValue(id, out var state)) return null;
            return new HardwareMonitorSnapshot(HardwareMonitoringStore.Copy(state.Definition), state.Reading, state.LastRead,
                state.Definition.Enabled && state.Definition.Rules.Any(rule => rule.Enabled && rule.Actions.Visual && state.Rules[rule.Id].Active),
                includeHistory ? state.History.Samples() : Array.Empty<MonitorSample>(),
                includeHistory ? state.History.Hours() : Array.Empty<MonitorHour>()) { Health = state.Health };
        }

        private void CheckTime(TimeSpan elapsed)
        {
            if (elapsed < _elapsed) throw new ArgumentException("Elapsed time must be monotonic.");
            _elapsed = elapsed;
        }
    }
}
