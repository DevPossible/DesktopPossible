using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Desktop_Frames;

/// <summary>The scheduled action can only enter the sensor protocol, never the desktop or an alert action.</summary>
public static class SensorElevationTaskDefinition
{
    private static string Launcher => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wscript.exe");
    private static string Arguments(string executable) => "//B //E:JScript \"" + Path.Combine(Path.GetDirectoryName(executable)!, "SensorLauncher.js") + "\"";
    // The native Windows script host starts .NET with a clean environment and protected extraction directory.
    // The task has NO substituted arguments. Read bounded data instead, so input cannot become WSH options.
    public static string CreateLauncherScript(string requestPath) => "var requestPath = " +
        Newtonsoft.Json.JsonConvert.SerializeObject(requestPath, new Newtonsoft.Json.JsonSerializerSettings
            { StringEscapeHandling = Newtonsoft.Json.StringEscapeHandling.EscapeNonAscii }) + ";\r\n" + LauncherScript;
    private const string LauncherScript = """
        var fs = new ActiveXObject("Scripting.FileSystemObject");
        if (WScript.Arguments.length != 0 || !fs.FileExists(requestPath) || fs.GetFile(requestPath).Size > 128) WScript.Quit(1);
        var request = fs.OpenTextFile(requestPath, 1, false, 0);
        var args = request.ReadAll().split(/\r?\n/);
        request.Close();
        if (args.length != 2 || !/^DesktopPossible\.Sensors\.[a-f0-9]{32}$/.test(args[0]) || !/^[1-9][0-9]{0,9}$/.test(args[1])) WScript.Quit(1);
        var shell = new ActiveXObject("WScript.Shell");
        var dir = fs.GetParentFolderName(WScript.ScriptFullName);
        var env = shell.Environment("Process");
        var keys = [];
        for (var entries = new Enumerator(env); !entries.atEnd(); entries.moveNext()) {
            var entry = String(entries.item());
            var index = entry.indexOf("=");
            if (index > 0) keys.push(entry.substring(0, index));
        }
        for (var i = 0; i < keys.length; i++) env.Remove(keys[i]);
        var windows = String(fs.GetSpecialFolder(0));
        env("SystemRoot") = windows;
        env("windir") = windows;
        env("SystemDrive") = fs.GetDriveName(windows);
        env("ProgramData") = shell.ExpandEnvironmentStrings(shell.RegRead("HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\ProfileList\\ProgramData"));
        env("ALLUSERSPROFILE") = env("ProgramData");
        env("PATH") = windows + "\\System32";
        env("TEMP") = dir + "\\Cache";
        env("TMP") = dir + "\\Cache";
        env("DOTNET_BUNDLE_EXTRACT_BASE_DIR") = dir + "\\Cache";
        shell.CurrentDirectory = dir;
        WScript.Quit(shell.Run('"' + dir + '\\DesktopPossible.exe" --hardware-sensor-host ' + args[0] + ' ' + args[1], 0, true));
        """;
    public static string Name(string sid) => "DesktopPossible Sensors " + ValidSid(sid);
    public static string Create(string sid, string executable)
    {
        ValidSid(sid);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        XElement E(string name, object value) => new(ns + name, value);
        return new XElement(ns + "Task", new XAttribute("version", "1.2"),
            E("RegistrationInfo", E("Description", "DesktopPossible sensor-only helper. Enabled explicitly in Monitoring > Advanced.")),
            E("Principals", new XElement(ns + "Principal", new XAttribute("id", "User"), E("UserId", sid),
                E("LogonType", "InteractiveToken"), E("RunLevel", "HighestAvailable"))),
            E("Settings", new object[] { E("MultipleInstancesPolicy", "Parallel"), E("DisallowStartIfOnBatteries", false),
                E("StopIfGoingOnBatteries", false), E("AllowStartOnDemand", true), E("Enabled", true),
                E("ExecutionTimeLimit", "PT0S") }),
            new XElement(ns + "Actions", new XAttribute("Context", "User"), E("Exec", new object[] {
                E("Command", Launcher), E("Arguments", Arguments(executable)), E("WorkingDirectory", Path.GetDirectoryName(executable)!) }))).ToString();
    }

    public static string Validate(string xml, string sid, string protectedRoot)
    {
        ValidSid(sid);
        var doc = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var task = doc.Root!;
        var principal = task.Element(ns + "Principals")?.Elements().SingleOrDefault();
        var action = task.Element(ns + "Actions")?.Elements().SingleOrDefault();
        string? workingDirectory = action?.Element(ns + "WorkingDirectory")?.Value;
        string? path = workingDirectory == null ? null : Path.Combine(workingDirectory, "DesktopPossible.exe");
        string root = Path.GetFullPath(Path.Combine(protectedRoot, sid)) + Path.DirectorySeparatorChar;
        string? version = path == null ? null : Path.GetFileName(Path.GetDirectoryName(path));
        if (task.Name != ns + "Task" || principal?.Element(ns + "UserId")?.Value != sid ||
            principal.Element(ns + "LogonType")?.Value != "InteractiveToken" ||
            principal.Element(ns + "RunLevel")?.Value != "HighestAvailable" || action?.Name != ns + "Exec" ||
            !string.Equals(action.Element(ns + "Command")?.Value, Launcher, StringComparison.OrdinalIgnoreCase) || path == null ||
            action.Element(ns + "Arguments")?.Value != Arguments(path) ||
            !Guid.TryParseExact(version, "N", out _) ||
            !string.Equals(Path.GetFullPath(path), Path.Combine(root, version!, "DesktopPossible.exe"), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(action.Element(ns + "WorkingDirectory")?.Value, Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase) ||
            task.Element(ns + "Triggers")?.Elements().Any() == true ||
            task.Element(ns + "Settings")?.Element(ns + "Enabled")?.Value is "false" or "0")
            throw new InvalidDataException("The saved sensor task is invalid. Disable and enable Always start elevated to repair it.");
        return path;
    }

    private static string ValidSid(string sid) => new SecurityIdentifier(sid).IsAccountSid()
        ? sid : throw new ArgumentException("A Windows account SID is required.", nameof(sid));
}

public sealed record SensorElevationState(bool Enabled, bool UpdateAvailable = false, string? Error = null);

/// <summary>One explicit UAC setup; subsequent launches use an interactive, highest-privilege task.</summary>
internal static class SensorElevationTask
{
    public const string SetupArgument = "--configure-sensor-elevation";
    private static string Sid { get { using var identity = WindowsIdentity.GetCurrent(); return identity.User!.Value; } }
    private static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DesktopPossible Sensor Helper");
    private static string RequestPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopPossible", "SensorElevation.request");
    private static string PluginDirectory => Path.GetDirectoryName(typeof(MonitoringPlugin).Assembly.Location)!;
    private static readonly Lazy<string> PackageId = new(() => IsPublishedBundle()
        ? MonitoringPluginPayload.Fingerprint(Environment.ProcessPath!, PluginDirectory)
        : typeof(SensorElevationTask).Module.ModuleVersionId.ToString("N"));
    private static string Build => PackageId.Value;
    private static string? _executable;
    public static SensorElevationState State { get; private set; } = new(false);

    public static void Refresh()
    {
        try
        {
            string? xml = WithFolder(folder =>
            {
                dynamic? task = null;
                try { task = folder.GetTask(SensorElevationTaskDefinition.Name(Sid)); return (string)task.Xml; }
                catch (Exception ex) when (IsMissingTask(ex)) { return null; }
                finally { Release(task); }
            });
            _executable = xml == null ? null : SensorElevationTaskDefinition.Validate(xml, Sid, Root);
            if (_executable != null && !File.Exists(_executable)) throw new FileNotFoundException();
            State = new(_executable != null, _executable != null && Path.GetFileName(Path.GetDirectoryName(_executable)) != Build);
        }
        catch (Exception ex)
        {
            _executable = null;
            State = new(false, false, "Saved sensor elevation is unavailable (" + ex.GetType().Name + "). Set it up again in Advanced.");
        }
    }

    public static async Task ConfigureAsync(bool enabled, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        // A protected copy must be self contained; copying only a development apphost would load missing/untrusted dependencies.
        if (enabled && !IsPublishedBundle())
            throw new InvalidOperationException("Always start elevated requires a published, single-file DesktopPossible build.");
        using var process = await Task.Run(() => Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
        {
            Arguments = $"{SetupArgument} {(enabled ? "enable" : "disable")} {Sid}",
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = AppContext.BaseDirectory
        }) ?? throw new IOException("Unable to start sensor elevation setup."), cancellation);
        // Once approved, let setup finish and report its actual outcome, even if the UI is closed.
        await process.WaitForExitAsync();
        Refresh();
        if (process.ExitCode == 2) throw new InvalidOperationException("Approve with this Windows account. Always start elevated requires an administrator account; a different administrator cannot register it for you.");
        if (process.ExitCode != 0 || State.Enabled != enabled)
            throw new InvalidOperationException("Could not change saved sensor elevation. Check Task Scheduler permissions and try again.");
    }

    public static int ConfigureElevated(string operation, string sid)
    {
        if (!HardwareSensorHost.IsElevated() || sid != Sid) return 2;
        if (operation is not ("enable" or "disable")) return 1;
        try
        {
            string name = SensorElevationTaskDefinition.Name(sid);
            if (operation == "disable")
            {
                WithFolder<object?>(folder =>
                {
                    try { folder.DeleteTask(name, 0); }
                    catch (Exception ex) when (IsMissingTask(ex)) { }
                    return null;
                });
                // Copies are inert without the task. Keep a running helper's files until a later setup.
                return 0;
            }
            if (!IsPublishedBundle()) return 1;
            EnsureProtectedDirectory(Root);
            string directory = Path.Combine(Root, sid, Build);
            EnsureProtectedDirectory(Path.Combine(Root, sid));
            EnsureProtectedDirectory(directory);
            EnsureProtectedDirectory(Path.Combine(directory, "Cache"));
            string executable = Path.Combine(directory, "DesktopPossible.exe");
            if (!File.Exists(executable))
            {
                string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                try { File.Copy(Environment.ProcessPath!, temporary); File.Move(temporary, executable); }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
            EnsureProtectedDirectory(Path.Combine(directory, "Plugins"));
            string targetPlugin = Path.Combine(directory, "Plugins", "Monitoring");
            EnsureProtectedDirectory(targetPlugin);
            foreach (string source in MonitoringPluginPayload.Files(PluginDirectory))
            {
                string target = Path.Combine(targetPlugin, Path.GetRelativePath(PluginDirectory, source));
                EnsureProtectedDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target) && UpdateInstaller.ComputeSha256(target) == UpdateInstaller.ComputeSha256(source)) continue;
                string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try { File.Copy(source, temporary); File.Move(temporary, target, true); }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
            if (MonitoringPluginPayload.Fingerprint(executable, targetPlugin) != Build)
                throw new InvalidDataException("The plugin package changed during setup. Try again after the update finishes.");
            File.WriteAllText(Path.Combine(directory, "SensorLauncher.js"), SensorElevationTaskDefinition.CreateLauncherScript(RequestPath), System.Text.Encoding.ASCII);
            // Administrator ownership is essential: the unelevated account may read/run, but cannot rewrite the task.
            string security = $"O:BAG:BAD:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGX;;;{sid})";
            WithFolder<object?>(folder =>
            {
                dynamic? task = null;
                try { task = folder.RegisterTask(name, SensorElevationTaskDefinition.Create(sid, executable), 6 | 16, sid, null, 3, security); }
                finally { Release(task); }
                return null;
            });
            return 0;
        }
        catch { return 1; }
    }

    public static async Task<SensorTaskLaunch> LaunchAsync(string pipe, int parentId, CancellationToken cancellation)
    {
        if (_executable == null) throw new InvalidOperationException("Saved sensor elevation is not available. Open Advanced to set it up again.");
        Directory.CreateDirectory(Path.GetDirectoryName(RequestPath)!);
        FileStream lease;
        // Serialize the short startup handshake across copies/sessions for this Windows account.
        // A separate lease permits the native launcher to read the request with its own sharing mode.
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            try { lease = new FileStream(RequestPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); break; }
            catch (IOException) { await Task.Delay(50, cancellation); }
        }
        try
        {
            AtomicFile.WriteAllText(RequestPath, pipe + "\n" + parentId.ToString(CultureInfo.InvariantCulture));
            WithFolder<object?>(folder =>
            {
                dynamic? task = null, running = null;
                try
                {
                    task = folder.GetTask(SensorElevationTaskDefinition.Name(Sid));
                    string executable = SensorElevationTaskDefinition.Validate((string)task.Xml, Sid, Root);
                    if (!string.Equals(executable, _executable, StringComparison.OrdinalIgnoreCase)) throw new IOException("Sensor task changed. Restart DesktopPossible.");
                    running = task.Run(null);
                }
                finally { Release(running); Release(task); }
                return null;
            });
            return new SensorTaskLaunch(_executable, lease);
        }
        catch { lease.Dispose(); throw; }
    }

    public static bool MatchesProcess(int processId, string executable)
    {
        using var process = Process.GetProcessById(processId);
        // QueryLimitedInformation works across integrity levels; Process.MainModule does not.
        IntPtr handle = OpenProcess(0x1000, false, processId);
        if (handle == IntPtr.Zero) return false;
        try
        {
            var path = new System.Text.StringBuilder(32768); int length = path.Capacity;
            return QueryFullProcessImageName(handle, 0, path, ref length) &&
                string.Equals(path.ToString(), executable, StringComparison.OrdinalIgnoreCase) &&
                process.SessionId == Process.GetCurrentProcess().SessionId;
        }
        finally { CloseHandle(handle); }
    }

    public static Microsoft.Win32.SafeHandles.SafeProcessHandle OpenReadOnlyProcess(int processId)
    {
        var handle = new Microsoft.Win32.SafeHandles.SafeProcessHandle(OpenProcess(0x1000, false, processId), true);
        if (handle.IsInvalid) { handle.Dispose(); throw new Win32Exception(Marshal.GetLastWin32Error()); }
        return handle;
    }

    public static bool HasExited(Microsoft.Win32.SafeHandles.SafeProcessHandle process)
    {
        if (!GetExitCodeProcess(process, out uint code)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return code != 259; // STILL_ACTIVE; the fixed helper exits only with 0 or 1.
    }

    public static async Task WaitForExitAsync(Microsoft.Win32.SafeHandles.SafeProcessHandle process, CancellationToken cancellation)
    {
        // Process.WaitForExitAsync requests SYNCHRONIZE, which a medium-integrity caller may not have.
        // Retaining the read-only handle also prevents PID reuse from being mistaken for this helper.
        while (!HasExited(process)) await Task.Delay(50, cancellation);
    }

    private static void EnsureProtectedDirectory(string directory)
    {
        for (var current = new DirectoryInfo(directory); current != null; current = current.Parent)
            if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Sensor helper directories cannot contain links.");
        var info = Directory.CreateDirectory(directory);
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        acl.SetOwner(administrators);
        foreach (var entry in new[] { (administrators, FileSystemRights.FullControl),
            (new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl),
            (new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute) })
            acl.AddAccessRule(new FileSystemAccessRule(entry.Item1, entry.Item2,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        info.SetAccessControl(acl);
    }

    private static T WithFolder<T>(Func<dynamic, T> action)
    {
        dynamic? scheduler = null, folder = null;
        try
        {
            scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!);
            scheduler!.Connect(); folder = scheduler.GetFolder("\\");
            return action(folder);
        }
        finally { Release(folder); Release(scheduler); }
    }
    private static void Release(object? value) { if (value != null && Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value); }
    private static bool IsMissingTask(Exception exception) => exception is FileNotFoundException ||
        exception is COMException && (uint)exception.HResult == 0x80070002;
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("SingleFile", "IL3000",
        Justification = "An empty assembly Location intentionally identifies the bundled payload; this is not used to locate files.")]
    private static bool IsPublishedBundle() => string.IsNullOrEmpty(typeof(IAppFeature).Assembly.Location);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, System.Text.StringBuilder path, ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(Microsoft.Win32.SafeHandles.SafeProcessHandle handle, out uint code);
}

internal sealed record SensorTaskLaunch(string Executable, FileStream Lease) : IDisposable
{
    public void Dispose() => Lease.Dispose();
}
