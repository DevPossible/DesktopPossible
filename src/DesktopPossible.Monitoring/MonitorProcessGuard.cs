using System;
using System.Collections.Generic;

namespace Desktop_Frames
{
    public interface IMonitorProcess : IDisposable { bool HasExited { get; } }

    /// <summary>F-001-12: one process per configured action, including concurrent trigger/reminder calls.</summary>
    public sealed class MonitorProcessGuard : IDisposable
    {
        private readonly Dictionary<string, IMonitorProcess> _running = new(StringComparer.Ordinal);
        private bool _disposed;

        public bool TryLaunch(string actionId, Func<IMonitorProcess> start)
        {
            lock (_running)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_running.TryGetValue(actionId, out var previous))
                {
                    if (!previous.HasExited) return false;
                    previous.Dispose(); _running.Remove(actionId);
                }
                // A failed launch never acquires the guard.
                _running[actionId] = start() ?? throw new InvalidOperationException("Process launch returned no process.");
                return true;
            }
        }

        public void Dispose()
        {
            lock (_running)
            {
                if (_disposed) return;
                _disposed = true;
                foreach (var process in _running.Values) process.Dispose();
                _running.Clear(); // dispose handles, never kill user-configured processes
            }
        }
    }
}
