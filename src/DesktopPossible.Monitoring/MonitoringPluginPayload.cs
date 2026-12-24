using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Desktop_Frames;

/// <summary>Identifies the exact host plus external plugin files approved for a protected sensor helper.</summary>
public static class MonitoringPluginPayload
{
    public static string[] Files(string directory)
    {
        var root = new DirectoryInfo(Path.GetFullPath(directory));
        if (!root.Exists || !File.Exists(Path.Combine(root.FullName, "plugin.json")) ||
            !File.Exists(Path.Combine(root.FullName, "DesktopPossible.Monitoring.dll")))
            throw new InvalidDataException("The monitoring plugin package is incomplete.");
        void Check(DirectoryInfo folder)
        {
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Plugin packages cannot contain linked directories.");
            foreach (var child in folder.GetDirectories()) Check(child);
        }
        Check(root);
        var files = root.GetFiles("*", SearchOption.AllDirectories).Where(f => f.Extension != ".pdb").OrderBy(f => Path.GetRelativePath(root.FullName, f.FullName), StringComparer.Ordinal).ToArray();
        if (files.Any(f => (f.Attributes & FileAttributes.ReparsePoint) != 0)) throw new InvalidDataException("Plugin packages cannot contain linked files.");
        return files.Select(f => f.FullName).ToArray();
    }
    public static string Fingerprint(string executable, string directory)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(string name, string path)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(name + "\0"));
            using var stream = File.OpenRead(path);
            hash.AppendData(SHA256.HashData(stream));
        }
        Add("DesktopPossible.exe", executable);
        foreach (string file in Files(directory)) Add(Path.GetRelativePath(directory, file).Replace('\\', '/'), file);
        return Convert.ToHexString(hash.GetHashAndReset())[..32].ToLowerInvariant();
    }
}
