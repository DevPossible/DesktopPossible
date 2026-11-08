using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Desktop_Frames;

/// <summary>Explicit opt-in installation of the pinned, signed official sensor driver.</summary>
public static class PawnIoInstaller
{
    public static readonly UpdateChecker.ReleaseAsset Package = new("PawnIO_setup.exe",
        "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe", 3410960,
        "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032");

    public static Version? InstalledVersion()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var driver = machine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
        using var product = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
        return driver != null && Version.TryParse(product?.GetValue("DisplayVersion") as string, out var version) ? version : null;
    }

    public static void VerifyPackage(string path, UpdateChecker.ReleaseAsset expected,
        Func<string, (bool Trusted, string? Subject)> signature)
    {
        if (new FileInfo(path).Length != expected.Size || string.IsNullOrWhiteSpace(expected.Sha256) ||
            !string.Equals(UpdateInstaller.ComputeSha256(path), expected.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("PawnIO download verification failed. The installer was not run.");
        var signed = signature(path);
        if (!signed.Trusted || signed.Subject == null || !signed.Subject.Split(',').Any(part => part.Trim() == "CN=namazso.eu"))
            throw new InvalidDataException("PawnIO's publisher signature could not be verified. The installer was not run.");
    }

    public static async Task InstallAsync(IProgress<string> progress, CancellationToken cancellation)
    {
        string folder = Path.Combine(Path.GetTempPath(), "DesktopPossible-PawnIO-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, Package.Name);
        try
        {
            progress.Report("Downloading the official signed PawnIO installer…");
            await UpdateInstaller.DownloadAsync(Package, path, null, cancellation);
            progress.Report("Verifying the installer download and publisher signature…");
            await Task.Run(() => VerifyPackage(path, Package, file =>
            {
                bool trusted = UpdateInstaller.VerifyAuthenticode(file, out string? subject);
                return (trusted, subject);
            }), cancellation);
            cancellation.ThrowIfCancellationRequested();
            progress.Report("Waiting for Windows permission and PawnIO installation to finish…");
            using var process = await Task.Run(() => Process.Start(new ProcessStartInfo(path)
            {
                Arguments = "-install", UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
            }) ?? throw new InvalidOperationException("Unable to start the PawnIO installer."), cancellation);
            // Do not interrupt an installer that is changing a system driver.
            await process.WaitForExitAsync(CancellationToken.None);
            if (process.ExitCode != 0) throw new InvalidOperationException($"PawnIO installation did not complete (exit code {process.ExitCode}).");
            if (InstalledVersion() == null) throw new InvalidOperationException("PawnIO is not detected yet. Restart Windows if the installer requested it, then check again.");
            progress.Report("PawnIO is installed. Enable the elevated helper if CPU temperatures are still unavailable.");
        }
        finally
        {
            try { if (File.Exists(path)) File.Delete(path); if (Directory.Exists(folder)) Directory.Delete(folder); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
