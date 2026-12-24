using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace Desktop_Frames;

public sealed record FeaturePackage(FeatureManifest Manifest, string Directory);

public static class FeatureCatalog
{
    public static IReadOnlyList<FeaturePackage> Discover(string root, ICollection<string>? errors = null)
    {
        if (!System.IO.Directory.Exists(root)) return Array.Empty<FeaturePackage>();
        var packages = new List<FeaturePackage>();
        foreach (string directory in System.IO.Directory.EnumerateDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                string manifest = Path.Combine(directory, "plugin.json");
                if (!File.Exists(manifest)) continue;
                if (new FileInfo(manifest).Length > 65536) throw new InvalidDataException("Plugin manifest is too large.");
                var value = JsonConvert.DeserializeObject<FeatureManifest>(File.ReadAllText(manifest), new JsonSerializerSettings { MaxDepth = 16, TypeNameHandling = TypeNameHandling.None })
                    ?? throw new InvalidDataException("Plugin manifest is empty.");
                Validate(value);
                if (packages.Any(p => p.Manifest.Id == value.Id || p.Manifest.FrameTypes.Any(f => value.FrameTypes.Any(v => v.Type == f.Type)) ||
                    p.Manifest.Commands.Intersect(value.Commands, StringComparer.Ordinal).Any()))
                    throw new InvalidDataException("Duplicate plugin, frame type or command registration.");
                packages.Add(new(value, Path.GetFullPath(directory)));
            }
            catch (Exception ex) when (errors != null && ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                errors.Add(Path.GetFileName(directory) + ": invalid or unreadable plugin manifest (" + ex.GetType().Name + ").");
            }
        }
        return packages;
    }

    public static void Validate(FeatureManifest manifest)
    {
        static bool FileName(string value) => !string.IsNullOrWhiteSpace(value) && value == Path.GetFileName(value) && value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && value is not "." and not "..";
        if (manifest.ApiVersion != 1 || !Regex.IsMatch(manifest.Id ?? "", "^[a-z][a-z0-9-]{0,63}$") ||
            string.IsNullOrWhiteSpace(manifest.Name) || string.IsNullOrWhiteSpace(manifest.EntryPoint) || !FileName(manifest.Assembly) ||
            !manifest.Assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || manifest.FrameTypes == null || manifest.Commands == null || manifest.ExistingDataFiles == null ||
            manifest.FrameTypes.Any(f => f == null || string.IsNullOrWhiteSpace(f.Type) || string.IsNullOrWhiteSpace(f.CreateLabel)) ||
            manifest.Commands.Any(c => !Regex.IsMatch(c ?? "", "^--[a-z][a-z0-9-]+$")) || manifest.ExistingDataFiles.Any(f => !FileName(f)) ||
            manifest.FrameTypes.Select(f => f.Type).Distinct(StringComparer.Ordinal).Count() != manifest.FrameTypes.Count ||
            manifest.Commands.Distinct(StringComparer.Ordinal).Count() != manifest.Commands.Count)
            throw new InvalidDataException("Invalid or incompatible plugin manifest.");
    }

    public static IAppFeature Load(FeaturePackage package)
    {
        string path = Path.Combine(package.Directory, package.Manifest.Assembly);
        var context = new FeatureLoadContext(path);
        var type = context.LoadFromAssemblyPath(path).GetType(package.Manifest.EntryPoint, throwOnError: true)!;
        return Activator.CreateInstance(type) as IAppFeature ?? throw new InvalidDataException("Plugin does not implement host API v1.");
    }

    private sealed class FeatureLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;
        public FeatureLoadContext(string path) : base("Feature: " + Path.GetFileNameWithoutExtension(path), isCollectible: false) => _resolver = new(path);
        protected override Assembly? Load(AssemblyName name)
        {
            // Shared API and JSON values must keep their type identity across the boundary.
            if (name.Name == typeof(IAppFeature).Assembly.GetName().Name) return typeof(IAppFeature).Assembly;
            if (name.Name == typeof(JsonConvert).Assembly.GetName().Name) return typeof(JsonConvert).Assembly;
            string? path = _resolver.ResolveAssemblyToPath(name);
            return path == null ? null : LoadFromAssemblyPath(path);
        }
        protected override IntPtr LoadUnmanagedDll(string name)
        {
            string? path = _resolver.ResolveUnmanagedDllToPath(name);
            return path == null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
        }
    }
}
