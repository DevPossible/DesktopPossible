using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Newtonsoft.Json;

namespace Desktop_Frames.Themes;

public sealed class BackgroundRequest
{
    public BackgroundDefinition Background { get; set; } = new();
    public string? BrowserRoot { get; set; }
}
/// <summary>Explorer parenting changes process DPI state. Keep it outside the desktop/frame process.</summary>
public sealed class ProcessBackground : ILiveBackground
{
    private readonly string _executable;
    private readonly string? _browserRoot;
    private NamedPipeServerStream? _pipe;
    private Process? _process;
    public ProcessBackground() : this(Environment.ProcessPath!, null) { }
    public ProcessBackground(string executable, string? browserRoot) { _executable = executable; _browserRoot = browserRoot; }
    public async Task Start(BackgroundDefinition definition, WallpaperMonitor[] monitors)
    {
        Stop(); if (!definition.IsLive) return; definition.Validate(true);
        string name = "DesktopPossible.Background." + Guid.NewGuid().ToString("N");
        var pipe = _pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            var start = new ProcessStartInfo(_executable) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            start.ArgumentList.Add("--desktop-background-host"); start.ArgumentList.Add(name); start.ArgumentList.Add(Environment.ProcessId.ToString());
            _process = Process.Start(start) ?? throw new InvalidOperationException("The background host could not start.");
            await pipe.WaitForConnectionAsync().WaitAsync(TimeSpan.FromSeconds(15));
            byte[] payload = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new BackgroundRequest { Background = definition, BrowserRoot = _browserRoot }));
            if (payload.Length > 256_000) throw new ArgumentException("Live background settings are too large.");
            await pipe.WriteAsync(BitConverter.GetBytes(payload.Length)); await pipe.WriteAsync(payload); await pipe.FlushAsync();
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, true);
            string? response = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(90));
            if (response != "READY") throw new InvalidOperationException(response?.StartsWith("ERROR:", StringComparison.Ordinal) == true ? response[6..] : "The background host stopped before it was ready.");
        }
        catch { Stop(); throw; }
    }
    public void Stop()
    {
        _pipe?.Dispose(); _pipe = null;
        if (_process == null) return;
        try { if (!_process.HasExited && !_process.WaitForExit(3000)) _process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        finally { _process.Dispose(); _process = null; }
    }
    public void Dispose() => Stop();
}

public static class BackgroundHost
{
    public static bool ValidArguments(string[] arguments) => arguments.Length == 3 && arguments[0] == "--desktop-background-host" &&
        Regex.IsMatch(arguments[1], "\\ADesktopPossible\\.Background\\.[a-f0-9]{32}\\z") && int.TryParse(arguments[2], out int id) && id > 0 && id != Environment.ProcessId;
    public static int Run(string[] arguments)
    {
        if (!ValidArguments(arguments)) return 1;
        int result = 1; var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(async () =>
        {
            using var cancellation = new CancellationTokenSource();
            using var pipe = new NamedPipeClientStream(".", arguments[1], PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            LiveBackground? background = null;
            try
            {
                using var parent = Process.GetProcessById(int.Parse(arguments[2])); parent.EnableRaisingEvents = true;
                parent.Exited += (_, _) =>
                {
                    cancellation.Cancel();
                    // A native rendering hang must not leave an orphan after the desktop app exits.
                    _ = Task.Run(async () => { await Task.Delay(3000); if (frame.Continue) Process.GetCurrentProcess().Kill(entireProcessTree: true); });
                };
                if (parent.HasExited) return;
                await pipe.ConnectAsync(10000, cancellation.Token);
                byte[] lengthBytes = new byte[4]; await pipe.ReadExactlyAsync(lengthBytes, cancellation.Token);
                int length = BitConverter.ToInt32(lengthBytes); if (length is <= 0 or > 256_000) throw new InvalidDataException("Invalid background request size.");
                byte[] bytes = new byte[length]; await pipe.ReadExactlyAsync(bytes, cancellation.Token);
                var request = JsonConvert.DeserializeObject<BackgroundRequest>(Encoding.UTF8.GetString(bytes), new JsonSerializerSettings { MaxDepth = 16, TypeNameHandling = TypeNameHandling.None }) ?? throw new InvalidDataException();
                request.Background.Validate(true);
                using var wallpaper = new DesktopWallpaper(); background = new LiveBackground(request.BrowserRoot);
                await background.Start(request.Background, wallpaper.Monitors()).WaitAsync(TimeSpan.FromSeconds(75), cancellation.Token);
                await pipe.WriteAsync(Encoding.UTF8.GetBytes("READY\n"), cancellation.Token); await pipe.FlushAsync(cancellation.Token);
                byte[] stop = new byte[1]; result = await pipe.ReadAsync(stop, cancellation.Token) == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                try
                {
                    string error = ex is ArgumentException or InvalidOperationException ? ex.Message : "The live background could not start. Check WebView2, media format and application compatibility.";
                    if (pipe.IsConnected) { await pipe.WriteAsync(Encoding.UTF8.GetBytes("ERROR:" + error.Replace('\n', ' ').Replace('\r', ' ') + "\n")); await pipe.FlushAsync(); }
                }
                catch { }
            }
            finally { background?.Dispose(); frame.Continue = false; }
        });
        Dispatcher.PushFrame(frame); return result;
    }
}
