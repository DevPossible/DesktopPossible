using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Desktop_Frames
{
    /// <summary>Owns monitoring for the application lifetime, independently of frame/profile lifecycle.</summary>
    public static class HardwareMonitoringManager
    {
        private static readonly object Gate = new();
        private static readonly object WindowsGate = new();
        private static readonly SemaphoreSlim HostGate = new(1, 1);
        private static readonly HardwareMonitoringEngine Engine = new();
        private static readonly Stopwatch Clock = new();
        private static readonly WindowsSensorProvider Windows = new();
        private static readonly SensorHostClient Host = new();
        private static readonly MonitorAlertActions Actions = new();
        private static HardwareMonitoringStore? _store;
        private static HardwareMonitoringConfiguration _configuration = new();
        private static CancellationTokenSource? _lifetime;
        private static CancellationTokenSource? _actionsLifetime;
        private static Mutex? _owner;
        private static bool _readOnly;
        private static bool _started;
        private static bool _stopped;
        private static int _windowsBusy;
        private static MonitorActionQueue? _deliveries;
        private static long _revision;
        private static string _status = "Monitoring not started";
        public static string Status { get { lock (Gate) return _status; } }
        public static string LastActionError => Actions.LastError;
        public static bool IsReadOnly => _readOnly;
        public static bool HelperIsElevated => Host.Elevated;
        public static bool DesktopIsElevated => HardwareSensorHost.IsElevated();
        public static SensorElevationState SavedElevation => SensorElevationTask.State;

        public static void Start()
        {
            lock (Gate)
            {
                if (_started || _stopped) return;
                _started = true;
                Clock.Start();
                _owner = new Mutex(true, @"Local\DesktopPossible_HardwareMonitoring", out bool owns);
                if (!owns)
                {
                    try { owns = _owner.WaitOne(TimeSpan.Zero); }
                    catch (AbandonedMutexException) { owns = true; }
                }
                _readOnly = !owns;
                if (!owns) { _status = "Monitoring is running in another DesktopPossible instance."; return; }
                _store = new HardwareMonitoringStore(Path.Combine(AppPaths.DataRoot, "HardwareMonitoring.json"));
                try { _configuration = _store.Load(); }
                catch (Exception ex)
                {
                    _readOnly = true;
                    _status = "Unable to load HardwareMonitoring.json; original file preserved. " + ex.GetType().Name;
                    return;
                }
                Engine.Configure(_configuration, Clock.Elapsed);
                _lifetime = new CancellationTokenSource();
                _actionsLifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                _deliveries = new MonitorActionQueue(ex =>
                {
                    lock (Gate) _status = "Alert delivery failed: " + ex.GetType().Name;
                });
                _status = "Monitoring ready";
                _ = Task.Run(async () =>
                {
                    await HostGate.WaitAsync(_lifetime.Token);
                    try
                    {
                        SensorElevationTask.Refresh();
                        Host.UseScheduledTask = SavedElevation.Enabled;
                        Host.Elevated = SavedElevation.Enabled;
                        if (SavedElevation.Error != null) { lock (Gate) _status = SavedElevation.Error; }
                    }
                    finally { HostGate.Release(); }
                    await LoopAsync(_lifetime.Token);
                });
            }
        }

        public static HardwareMonitoringConfiguration Configuration()
        { lock (Gate) return HardwareMonitoringStore.Copy(_configuration); }

        public static void Save(HardwareMonitoringConfiguration configuration)
        {
            configuration.Validate();
            lock (Gate)
            {
                if (_readOnly || _store == null) throw new InvalidOperationException(Status);
                var copy = HardwareMonitoringStore.Copy(configuration);
                _store.Save(copy); // only publish settings once durable save succeeds
                _configuration = copy;
                _revision++;
                _actionsLifetime?.Cancel();
                _actionsLifetime?.Dispose();
                _actionsLifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime!.Token);
                Engine.Configure(copy, Clock.Elapsed);
            }
        }

        public static HardwareMonitorSnapshot[] Snapshot(bool history = true)
        { lock (Gate) return Engine.Snapshot(history); }

        public static HardwareMonitorSnapshot? SnapshotMonitor(string id, bool history = true)
        { lock (Gate) return Engine.SnapshotMonitor(id, history); }

        public static async Task<IReadOnlyList<HardwareSensor>> DiscoverAsync(CancellationToken cancellation)
        {
            if (_readOnly) throw new InvalidOperationException(Status);
            var sensors = WindowsSensorProvider.Discover().ToList();
            await HostGate.WaitAsync(cancellation);
            try
            {
                var response = await Host.RequestAsync("discover", Array.Empty<string>(), cancellation);
                sensors.AddRange(response.Sensors);
                lock (Gate) _status = response.Status;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellation.IsCancellationRequested)
            { lock (Gate) _status = "Windows sensors available; hardware discovery failed: " + ex.GetType().Name; }
            finally { HostGate.Release(); }
            return sensors.GroupBy(s => s.Key, StringComparer.Ordinal).Select(g => g.First()).OrderBy(s => s.Name).ToArray();
        }

        public static async Task EnableElevatedHelperAsync(bool enabled, CancellationToken cancellation)
        {
            if (_readOnly) throw new InvalidOperationException(Status);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            lock (Gate) _status = enabled ? "Requesting elevated sensor access…" : "Switching sensor permissions…";
            try { await HostGate.WaitAsync(timeout.Token); }
            catch
            {
                lock (Gate) _status = "Sensor provider is busy. Permission change did not start; try again.";
                throw;
            }
            try
            {
                Host.Dispose();
                Host.UseScheduledTask = SavedElevation.Enabled;
                Host.Elevated = enabled;
                var response = await Host.RequestAsync("discover", Array.Empty<string>(), timeout.Token);
                HardwareMonitorDefinition[] refresh;
                long revision;
                lock (Gate)
                {
                    _status = response.Status + " Refreshing monitors…";
                    revision = ++_revision; // discard observations still in flight under the old permissions
                    refresh = Engine.TakeRefresh(Clock.Elapsed);
                }
                var windows = refresh.Where(m => m.Sensor.Provider == "Windows").ToArray();
                var hardware = refresh.Where(m => m.Sensor.Provider != "Windows").ToArray();
                await Task.WhenAll(
                    Task.Run(() => ReadWindows(windows, revision, timeout.Token), timeout.Token),
                    ReadHardwareLockedAsync(hardware, revision, timeout.Token)).WaitAsync(timeout.Token);
                lock (Gate) _status = response.Status + " Monitors refreshed.";
            }
            catch
            {
                Host.Elevated = false; // never repeatedly prompt for elevation from a sampling timer
                lock (Gate) _status = "Sensor access change failed or was canceled. Normal permissions will be used on the next sample.";
                throw;
            }
            finally { HostGate.Release(); }
        }

        public static async Task SaveElevationAsync(bool enabled, CancellationToken cancellation)
        {
            if (_readOnly) throw new InvalidOperationException(Status);
            await SensorElevationTask.ConfigureAsync(enabled, cancellation);
            await EnableElevatedHelperAsync(enabled, cancellation);
        }

        public static void SavePushbulletToken(string token)
        {
            if (_readOnly) throw new InvalidOperationException(Status);
            Actions.SaveToken(token);
        }
        public static Task<IReadOnlyList<PushbulletDevice>> PushbulletDevicesAsync(string token, CancellationToken cancellation) =>
            Actions.DevicesAsync(string.IsNullOrWhiteSpace(token) ? Actions.LoadToken() : token, cancellation);

        private static async Task LoopAsync(CancellationToken cancellation)
        {
            try
            {
                while (!cancellation.IsCancellationRequested)
                {
                    HardwareMonitorDefinition[] due;
                    long revision;
                    lock (Gate)
                    {
                        Engine.Maintain(DateTimeOffset.UtcNow, Clock.Elapsed);
                        due = Engine.TakeDue(Clock.Elapsed);
                        revision = _revision;
                        DispatchEvents(cancellation);
                    }
                    var windows = due.Where(m => m.Sensor.Provider == "Windows").ToArray();
                    var hardware = due.Where(m => m.Sensor.Provider != "Windows").ToArray();
                    if (windows.Length > 0 && Interlocked.CompareExchange(ref _windowsBusy, 1, 0) == 0)
                        _ = Task.Run(() =>
                        {
                            try { ReadWindows(windows, revision, cancellation); }
                            finally { Interlocked.Exchange(ref _windowsBusy, 0); }
                        });
                    if (hardware.Length > 0) _ = ReadHardwareAsync(hardware, revision, cancellation);
                    await Task.Delay(250, cancellation);
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex)
            {
                lock (Gate) _status = "Monitoring stopped: " + ex.GetType().Name;
                LogManager.Log(LogManager.LogLevel.Error, LogManager.LogCategory.General, Status);
            }
        }

        private static void ReadWindows(HardwareMonitorDefinition[] definitions, long revision, CancellationToken cancellation)
        {
            lock (WindowsGate)
            {
                if (cancellation.IsCancellationRequested) return;
                foreach (var definition in definitions)
                {
                    MonitorReading reading;
                    try { reading = Windows.Read(definition.Sensor); }
                    catch (Exception ex) { reading = new(null, "Windows reading failed: " + ex.GetType().Name); }
                    Record(definition, reading, revision, cancellation);
                }
            }
        }

        private static async Task ReadHardwareAsync(HardwareMonitorDefinition[] definitions, long revision, CancellationToken cancellation)
        {
            if (cancellation.IsCancellationRequested) return;
            if (!await HostGate.WaitAsync(0))
            {
                foreach (var definition in definitions) Record(definition, new(null, "Hardware provider is busy"), revision, cancellation);
                return;
            }
            try
            {
                await ReadHardwareLockedAsync(definitions, revision, cancellation);
            }
            catch (Exception ex)
            {
                // A failed elevated host must not create a repeating UAC prompt.
                Host.Elevated = false;
                foreach (var definition in definitions) Record(definition, new(null, "Hardware unavailable: " + ex.GetType().Name), revision, cancellation);
            }
            finally { HostGate.Release(); }
        }

        private static async Task ReadHardwareLockedAsync(HardwareMonitorDefinition[] definitions, long revision, CancellationToken cancellation)
        {
            if (definitions.Length == 0) return;
            var response = await Host.RequestAsync("read", definitions.Select(d => d.Sensor.Key).ToArray(), cancellation);
            foreach (var definition in definitions)
                Record(definition, response.Readings.GetValueOrDefault(definition.Sensor.Key, new(null, "Sensor unavailable")), revision, cancellation);
        }

        private static void Record(HardwareMonitorDefinition definition, MonitorReading reading, long revision, CancellationToken cancellation)
        {
            lock (Gate)
            {
                if (cancellation.IsCancellationRequested || revision != _revision) return;
                Engine.Observe(definition.Id, reading, DateTimeOffset.UtcNow, Clock.Elapsed);
                DispatchEvents(cancellation);
            }
        }

        private static void DispatchEvents(CancellationToken cancellation)
        {
            var actionCancellation = _actionsLifetime?.Token ?? cancellation;
            foreach (var alert in Engine.DrainEvents())
            {
                var monitor = _configuration.Monitors.FirstOrDefault(m => m.Id == alert.MonitorId);
                var rule = monitor?.Rules.FirstOrDefault(r => r.Id == alert.RuleId);
                if (monitor != null && rule != null)
                    if (_deliveries?.TryEnqueue(token => Actions.DispatchAsync(monitor, rule, alert, token), actionCancellation) != true)
                        _status = "Alert delivery queue is full; an action event was skipped.";
            }
        }

        public static void Stop()
        {
            lock (Gate)
            {
                if (_stopped) return;
                _stopped = true;
                _lifetime?.Cancel();
            }
            lock (WindowsGate) Windows.Dispose();
            _ = StopHostAsync();
            // Worker disposal is asynchronous so the UI dispatcher remains available for notifications.
            _ = StopActionsAsync();
            _owner?.Dispose(); _owner = null;
        }

        private static async Task StopHostAsync()
        {
            // Requests may be unwinding from cancellation. Serialize cleanup with their cleanup.
            await HostGate.WaitAsync();
            try { Host.Dispose(); }
            finally { HostGate.Release(); }
        }

        private static async Task StopActionsAsync()
        {
            if (_deliveries != null) await _deliveries.DisposeAsync();
            Actions.Dispose();
        }
    }
}
