using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    public static class MonitorArgumentTemplate
    {
        public static string Expand(string template, HardwareMonitorDefinition monitor, MonitorRule rule, MonitorAlertEvent alert)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sensor"] = monitor.Name, ["value"] = alert.Value?.ToString("G", CultureInfo.InvariantCulture) ?? "Unavailable",
                ["unit"] = monitor.Sensor.Unit, ["threshold"] = rule.Threshold.ToString("G", CultureInfo.InvariantCulture)
            };
            return Regex.Replace(template, @"\{([^{}]+)\}", match => values.TryGetValue(match.Groups[1].Value, out string? value)
                ? value : throw new ArgumentException("Unknown process argument placeholder: " + match.Groups[1].Value));
        }
    }

    public sealed record PushbulletDevice(string Id, string Name);

    public sealed class PushbulletAlertClient
    {
        private readonly HttpClient _http;
        public PushbulletAlertClient(HttpClient http) => _http = http;

        public async Task<IReadOnlyList<PushbulletDevice>> DevicesAsync(string token, CancellationToken cancellation)
        {
            var devices = new List<PushbulletDevice>();
            string? cursor = null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var cursors = new HashSet<string>(StringComparer.Ordinal);
            do
            {
                using var request = Request(HttpMethod.Get, "devices?active=true" + (cursor == null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)), token);
                using var response = await _http.SendAsync(request, cancellation);
                EnsureSuccess(response);
                var body = JObject.Parse(await response.Content.ReadAsStringAsync(cancellation));
                foreach (var device in body["devices"] as JArray ?? new JArray())
                {
                    string? id = (string?)device["iden"];
                    if (id != null && (bool?)device["active"] == true && seen.Add(id))
                        devices.Add(new PushbulletDevice(id, (string?)device["nickname"] ?? (string?)device["model"] ?? id));
                }
                string? next = (string?)body["cursor"];
                if (devices.Count > 4096 || next != null && (!cursors.Add(next) || cursors.Count > 100))
                    throw new InvalidOperationException("Pushbullet returned an invalid device listing.");
                cursor = next;
            } while (!string.IsNullOrEmpty(cursor));
            return devices;
        }

        public async Task SendAsync(string token, string? device, string title, string body, string eventId, CancellationToken cancellation)
        {
            using var request = Request(HttpMethod.Post, "pushes", token);
            var data = new JObject { ["type"] = "note", ["title"] = title, ["body"] = body, ["guid"] = eventId };
            if (device != null) data["device_iden"] = device;
            request.Content = new StringContent(data.ToString(Formatting.None), Encoding.UTF8, "application/json");
            using var response = await _http.SendAsync(request, cancellation);
            EnsureSuccess(response);
        }

        private static HttpRequestMessage Request(HttpMethod method, string path, string token)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Configure a Pushbullet access token first.");
            var request = new HttpRequestMessage(method, "https://api.pushbullet.com/v2/" + path);
            request.Headers.Add("Access-Token", token);
            return request;
        }
        private static void EnsureSuccess(HttpResponseMessage response)
        {
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Pushbullet returned HTTP {(int)response.StatusCode}. Check the account, selected devices, and rate limit.");
        }
    }

    internal sealed class MonitorAlertActions : IDisposable
    {
        private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
        private readonly MonitorProcessGuard _processes = new();
        private readonly SemaphoreSlim _deliverySlots = new(4, 4);
        public string LastError { get; private set; } = "";
        private string CredentialPath => Path.Combine(AppPaths.DataRoot, "HardwareMonitoring.credential");

        public void SaveToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) { if (File.Exists(CredentialPath)) File.Delete(CredentialPath); return; }
            // Keep only protected bytes on disk. AtomicFile handles crash-safe replacement.
            string protectedText = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token.Trim()), null, DataProtectionScope.CurrentUser));
            AtomicFile.WriteAllText(CredentialPath, protectedText);
        }

        public string LoadToken() => !File.Exists(CredentialPath) ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(
            Convert.FromBase64String(File.ReadAllText(CredentialPath)), null, DataProtectionScope.CurrentUser));

        public Task<IReadOnlyList<PushbulletDevice>> DevicesAsync(string token, CancellationToken cancellation) =>
            new PushbulletAlertClient(_http).DevicesAsync(token, cancellation);

        public async Task DispatchAsync(HardwareMonitorDefinition monitor, MonitorRule rule, MonitorAlertEvent alert, CancellationToken cancellation)
        {
            if (!await _deliverySlots.WaitAsync(0, cancellation)) { LastError = "Alert delivery is busy; an action event was skipped."; return; }
            try
            {
                string title = monitor.Name + " · " + rule.Name + " · " + alert.Kind;
                string body = alert.Value.HasValue ? $"{alert.Value.Value:G6} {monitor.Sensor.Unit}" : "No current reading";
                cancellation.ThrowIfCancellationRequested();
                if (rule.Actions.DesktopNotification)
                    await AttemptAsync(() => { SmartToast.Show(title, body); return Task.CompletedTask; });
                if (rule.Actions.Sound)
                    await AttemptAsync(() => { System.Media.SystemSounds.Exclamation.Play(); return Task.CompletedTask; });
                if (rule.Actions.LaunchProcess && alert.Kind != MonitorEventKind.Recovered)
                    await AttemptAsync(() => { cancellation.ThrowIfCancellationRequested(); Launch(monitor, rule, alert); return Task.CompletedTask; });
                if (rule.Actions.Pushbullet)
                {
                    var targets = rule.Actions.AllDevices ? new string?[] { null } : rule.Actions.DeviceIds.Distinct(StringComparer.Ordinal).Cast<string?>().ToArray();
                    // Each target fails independently. Never fall back to broadcast for a removed target.
                    foreach (string? target in targets)
                        await AttemptAsync(() => new PushbulletAlertClient(_http).SendAsync(LoadToken(), target, title, body,
                            $"{monitor.Id}-{rule.Id}-{alert.Episode}-{alert.Kind}-{alert.Timestamp.UtcTicks}-{target}", cancellation));
                }
            }
            finally { _deliverySlots.Release(); }
        }

        private async Task AttemptAsync(Func<Task> action)
        {
            try { await action(); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                // Provider/server bodies and credentials never enter the log.
                LastError = ex is InvalidOperationException or ArgumentException ? ex.Message : "Alert action failed: " + ex.GetType().Name;
                LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.General, "Hardware monitoring: " + LastError);
            }
        }

        private void Launch(HardwareMonitorDefinition monitor, MonitorRule rule, MonitorAlertEvent alert)
        {
            if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                throw new InvalidOperationException("Process alerts are disabled when the desktop application itself is elevated.");
            string key = monitor.Id + "/" + rule.Id;
            _processes.TryLaunch(key, () =>
            {
                var start = new ProcessStartInfo(rule.Actions.Executable)
                {
                    UseShellExecute = false, WorkingDirectory = rule.Actions.WorkingDirectory,
                    CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
                };
                foreach (string argument in rule.Actions.Arguments) start.ArgumentList.Add(MonitorArgumentTemplate.Expand(argument, monitor, rule, alert));
                return new RunningProcess(Process.Start(start) ?? throw new InvalidOperationException("Unable to start the configured process."));
            });
        }

        private sealed class RunningProcess(Process process) : IMonitorProcess
        {
            public bool HasExited => process.HasExited;
            public void Dispose() => process.Dispose();
        }

        public void Dispose()
        {
            _http.Dispose();
            _processes.Dispose();
        }
    }
}
