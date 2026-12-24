using System;

namespace Desktop_Frames
{
    /// <summary>F-001-07/08/09: deterministic rule state; elapsed time must be monotonic.</summary>
    public sealed class MonitorAlertEvaluator
    {
        private TimeSpan? _pending;
        private TimeSpan _lastValid;
        private TimeSpan _lastEvent;
        private TimeSpan _lastEvaluation;
        private bool _started;
        public bool Active { get; private set; }
        public long Episode { get; private set; }

        public MonitorEventKind? Evaluate(MonitorRule rule, MonitorReading reading, TimeSpan elapsed)
        {
            if (_started && elapsed < _lastEvaluation) throw new ArgumentException("Elapsed time must be monotonic.");
            if (!_started) { _started = true; _lastValid = elapsed; }
            _lastEvaluation = elapsed;
            if (!rule.Enabled) { Active = false; _pending = null; _lastValid = elapsed; return null; }
            if (reading.IsValid) _lastValid = elapsed;

            bool missingRule = rule.Condition == MonitorCondition.NoData;
            if (!missingRule && !reading.IsValid) { _pending = null; return null; }
            bool breach = missingRule ? elapsed - _lastValid >= TimeSpan.FromSeconds(rule.DurationSeconds) :
                rule.Condition == MonitorCondition.Above ? reading.Value > rule.Threshold : reading.Value < rule.Threshold;
            bool recover = missingRule ? reading.IsValid :
                rule.Condition == MonitorCondition.Above ? reading.Value < rule.RecoveryThreshold : reading.Value > rule.RecoveryThreshold;
            if (Active)
            {
                if (recover)
                {
                    Active = false;
                    _pending = null;
                    return MonitorEventKind.Recovered;
                }
                if (rule.RepeatSeconds > 0 && elapsed - _lastEvent >= TimeSpan.FromSeconds(rule.RepeatSeconds))
                {
                    _lastEvent = elapsed;
                    return MonitorEventKind.Reminder;
                }
                return null;
            }
            if (!breach) { _pending = null; return null; }
            _pending ??= elapsed;
            if (!missingRule && elapsed - _pending.Value < TimeSpan.FromSeconds(rule.DurationSeconds)) return null;
            Active = true;
            Episode++;
            _lastEvent = elapsed;
            return MonitorEventKind.Triggered;
        }
    }
}
