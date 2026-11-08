using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LibreHardwareMonitor.Hardware;
using Newtonsoft.Json;

namespace Desktop_Frames
{
    public sealed class SensorHostMessage
    {
        public int Version { get; set; } = 1;
        public string Operation { get; set; } = "";
        public string[] Keys { get; set; } = Array.Empty<string>();
        public List<HardwareSensor> Sensors { get; set; } = new();
        public Dictionary<string, MonitorReading> Readings { get; set; } = new();
        public string Status { get; set; } = "";
    }

    /// <summary>Bounded framing shared by the normal application and its sensor-only child process.</summary>
    public static class SensorHostProtocol
    {
        public const int MaximumMessageBytes = 1024 * 1024;
        public static async Task WriteAsync(Stream stream, SensorHostMessage message, CancellationToken cancellation)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(message));
            if (bytes.Length > MaximumMessageBytes) throw new InvalidDataException("Sensor response is too large.");
            await stream.WriteAsync(BitConverter.GetBytes(bytes.Length), cancellation);
            await stream.WriteAsync(bytes, cancellation);
            await stream.FlushAsync(cancellation);
        }
        public static async Task<SensorHostMessage> ReadAsync(Stream stream, CancellationToken cancellation)
        {
            byte[] header = new byte[4];
            await stream.ReadExactlyAsync(header, cancellation);
            int length = BitConverter.ToInt32(header);
            if (length < 2 || length > MaximumMessageBytes) throw new InvalidDataException("Invalid sensor message size.");
            byte[] bytes = new byte[length];
            await stream.ReadExactlyAsync(bytes, cancellation);
            var message = JsonConvert.DeserializeObject<SensorHostMessage>(Encoding.UTF8.GetString(bytes),
                new JsonSerializerSettings { MaxDepth = 16, TypeNameHandling = TypeNameHandling.None });
            if (message == null || message.Version != 1 || message.Keys == null || message.Keys.Length > 4096 ||
                message.Sensors == null || message.Readings == null)
                throw new InvalidDataException("Unsupported sensor message.");
            return message;
        }
    }

    /// <summary>
    /// Reuses the existing executable's helper-mode pattern. This mode branches before profiles,
    /// tray, monitoring runtime or any alert actions are initialized, even when elevated.
    /// </summary>
    internal static class HardwareSensorHost
    {
        public const string Argument = "--hardware-sensor-host";
        internal static bool IsElevated()
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        public static async Task RunAsync(string pipeName, int parentId)
        {
            if (!pipeName.StartsWith("DesktopPossible.Sensors.", StringComparison.Ordinal) || pipeName.Length > 100) return;
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            using var startup = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await client.ConnectAsync(startup.Token);
            if (!GetNamedPipeServerProcessId(client.SafePipeHandle.DangerousGetHandle(), out uint serverId) || serverId != parentId)
                throw new IOException("Sensor host parent identity mismatch.");
            using var parent = Process.GetProcessById(parentId);
            if (parent.SessionId != Process.GetCurrentProcess().SessionId) throw new IOException("Sensor host session mismatch.");
            var requestClock = Stopwatch.StartNew();
            using var watchdog = new Timer(_ =>
            {
                try { if (parent.HasExited || requestClock.IsRunning && requestClock.Elapsed > TimeSpan.FromSeconds(30)) Environment.Exit(1); }
                catch (InvalidOperationException) { Environment.Exit(1); }
            }, null, 1000, 1000);
            var computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsMotherboardEnabled = true,
                IsControllerEnabled = true,
                IsStorageEnabled = true,
                IsNetworkEnabled = true
            };
            try
            {
                computer.Open();
                requestClock.Reset();
                while (client.IsConnected && !parent.HasExited)
                {
                    var request = await SensorHostProtocol.ReadAsync(client, CancellationToken.None);
                    requestClock.Restart();
                    if (request.Operation == "stop") break;
                    if (request.Operation != "discover" && request.Operation != "read") throw new InvalidDataException("Unknown sensor operation.");
                    var response = new SensorHostMessage { Operation = request.Operation };
                    var selected = request.Keys.ToHashSet(StringComparer.Ordinal);
                    foreach (var hardware in computer.Hardware) Collect(hardware, selected, request.Operation == "discover", response);
                    response.Status = (IsElevated() ? "Elevated sensor helper active. " : "Normal sensor permissions. ") +
                        (LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled ? "PawnIO installed; hardware provider ready." : "PawnIO is not installed. Open Advanced to install it for CPU temperatures.");
                    await SensorHostProtocol.WriteAsync(client, response, CancellationToken.None);
                    requestClock.Reset();
                }
            }
            finally { computer.Close(); }
        }

        private static void Collect(IHardware hardware, HashSet<string> selected, bool discover, SensorHostMessage response)
        {
            bool needed = discover || selected.Any(key => key.StartsWith("lhm" + hardware.Identifier + "/", StringComparison.Ordinal));
            if (needed)
            {
                hardware.Update();
                foreach (var sensor in hardware.Sensors)
                {
                    // These exact equivalents have authoritative Windows sources.
                    if (hardware.HardwareType == HardwareType.Cpu && sensor.SensorType == SensorType.Load && sensor.Name == "CPU Total" ||
                        hardware.HardwareType == HardwareType.Memory &&
                        (sensor.SensorType == SensorType.Load && sensor.Name == "Memory" ||
                         sensor.SensorType == SensorType.Data && sensor.Name is "Memory Used" or "Memory Available")) continue;
                    string key = "lhm" + sensor.Identifier;
                    if (discover) response.Sensors.Add(new HardwareSensor(key, hardware.Name + " · " + sensor.Name,
                        Unit(sensor.SensorType), "Hardware")
                    {
                        DeviceKind = hardware.HardwareType.ToString(),
                        DeviceId = "lhm" + hardware.Identifier,
                        DeviceName = hardware.Name,
                        Metric = sensor.SensorType.ToString(),
                        ReadingName = sensor.Name,
                        Available = sensor.Value.HasValue && float.IsFinite(sensor.Value.Value)
                    });
                    if (selected.Contains(key)) response.Readings[key] = new MonitorReading(sensor.Value,
                        sensor.Value.HasValue ? "" : hardware.HardwareType == HardwareType.Cpu && sensor.SensorType == SensorType.Temperature && !LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled
                            ? "Unavailable: PawnIO driver missing (see Advanced)" : "Unavailable (sensor access or driver; see Advanced)")
                    { ProviderTemperatureLimit = TemperatureLimit(hardware, sensor) };
                }
            }
            foreach (var sub in hardware.SubHardware) Collect(sub, selected, discover, response);
        }

        private static double? TemperatureLimit(IHardware hardware, ISensor sensor)
        {
            if (sensor.SensorType != SensorType.Temperature || sensor.Name.Contains("Distance to TjMax", StringComparison.OrdinalIgnoreCase)) return null;
            // LHM's TjMax may itself be an estimate. Preserve that provenance; never use recorded Min/Max as a limit.
            var parameters = sensor.Parameters.AsEnumerable();
            if (sensor.Name is "Core Max" or "Core Average")
                parameters = hardware.Sensors.Where(s => s.SensorType == SensorType.Temperature).SelectMany(s => s.Parameters);
            var limits = parameters.Where(p => p.Name == "TjMax [°C]" && float.IsFinite(p.Value) && p.Value is >= 30 and <= 150).Select(p => (double)p.Value).ToArray();
            return limits.Length == 0 ? null : limits.Min();
        }

        private static string Unit(SensorType type) => type.ToString() switch
        {
            "Temperature" => "°C",
            "Load" or "Control" or "Level" or "Humidity" => "%",
            "Fan" => "RPM",
            "Voltage" => "V",
            "Current" => "A",
            "Power" => "W",
            "Clock" => "MHz",
            "Data" => "GB",
            "SmallData" => "MB",
            "Throughput" => "B/s",
            "Flow" => "L/h",
            "Energy" => "mWh",
            "Frequency" => "Hz",
            "TimeSpan" => "s",
            "Factor" => "",
            _ => type.ToString()
        };
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint id);
    }

    internal sealed class SensorHostClient : IDisposable
    {
        private NamedPipeServerStream? _pipe;
        private Process? _process;
        private Microsoft.Win32.SafeHandles.SafeProcessHandle? _scheduledProcess;
        public bool Elevated { get; set; }
        public bool UseScheduledTask { get; set; }
        public string Status { get; private set; } = "Hardware provider not started";

        public async Task<SensorHostMessage> RequestAsync(string operation, string[] keys, CancellationToken cancellation)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                if (_pipe == null || !_pipe.IsConnected) await StartAsync(timeout.Token);
                await SensorHostProtocol.WriteAsync(_pipe!, new SensorHostMessage { Operation = operation, Keys = keys }, timeout.Token);
                var response = await SensorHostProtocol.ReadAsync(_pipe!, timeout.Token);
                Status = response.Status;
                return response;
            }
            catch { Dispose(); throw; }
        }

        private async Task StartAsync(CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            Dispose();
            if (_scheduledProcess != null)
            {
                await SensorElevationTask.WaitForExitAsync(_scheduledProcess, cancellation);
                _scheduledProcess.Dispose(); _scheduledProcess = null;
            }
            if (_process != null)
            {
                // EOF lets an elevated helper exit even when a normal parent cannot terminate it.
                await _process.WaitForExitAsync(cancellation);
                _process.Dispose(); _process = null;
            }
            string name = "DesktopPossible.Sensors." + Guid.NewGuid().ToString("N");
            var security = new PipeSecurity();
            security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            _pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous, 4096, 4096, security);
            string executable = Path.Combine(AppContext.BaseDirectory, "DesktopPossible.exe");
            if (Elevated && UseScheduledTask)
            {
                using var launch = await Task.Run(() => SensorElevationTask.LaunchAsync(name, Environment.ProcessId, cancellation), cancellation);
                await _pipe.WaitForConnectionAsync(cancellation);
                if (!GetNamedPipeClientProcessId(_pipe.SafePipeHandle.DangerousGetHandle(), out uint scheduledId) ||
                    !SensorElevationTask.MatchesProcess((int)scheduledId, launch.Executable))
                    throw new IOException("Scheduled sensor helper identity mismatch.");
                _scheduledProcess = SensorElevationTask.OpenReadOnlyProcess((int)scheduledId);
                return;
            }
            // ShellExecute may wait for UAC. Keep the desktop dispatcher responsive while it does.
            _process = await Task.Run(() => Process.Start(new ProcessStartInfo(executable)
            {
                Arguments = $"{HardwareSensorHost.Argument} {name} {Environment.ProcessId}",
                UseShellExecute = Elevated,
                Verb = Elevated ? "runas" : "",
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = AppContext.BaseDirectory
            }) ?? throw new IOException("Unable to start hardware sensor helper."), cancellation);
            await _pipe.WaitForConnectionAsync(cancellation);
            if (!GetNamedPipeClientProcessId(_pipe.SafePipeHandle.DangerousGetHandle(), out uint clientId) || clientId != _process.Id)
                throw new IOException("Sensor helper identity mismatch.");
        }

        public void Dispose()
        {
            _pipe?.Dispose(); _pipe = null;
            if (_scheduledProcess != null && SensorElevationTask.HasExited(_scheduledProcess))
            { _scheduledProcess.Dispose(); _scheduledProcess = null; }
            // Only the process launched for this sensor connection is eligible for termination.
            // An elevated child may reject termination: retain its handle until its watchdog/EOF exit.
            if (_process != null)
            {
                try { if (!_process.HasExited) _process.Kill(); }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
                if (_process.HasExited) { _process.Dispose(); _process = null; }
            }
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint id);
    }
}
