using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Desktop_Frames;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class FeatureRuntimeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "DesktopPossible-plugins-" + Guid.NewGuid().ToString("N"));
    public FeatureRuntimeTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);
    private FeaturePackage Package(string id = "monitoring") => new(new FeatureManifest
    {
        Id = id, Name = id, Assembly = id + ".dll", EntryPoint = "Example.Plugin",
        ExistingDataFiles = new() { "HardwareMonitoring.json" }
    }, _root);
    private sealed class FakeFeature : IAppFeature
    {
        public int Starts, Stops;
        public bool FailStart, FailStop;
        public void Start() { Starts++; if (FailStart) throw new InvalidOperationException("private details"); }
        public void Stop() { Stops++; if (FailStop) throw new InvalidOperationException(); }
        public FrameworkElement CreateOptionsPage() => new StackPanel();
        public void NavigateOptions(FrameworkElement page, string? section) { }
        public object CreateFrame(string frameType) => new JObject();
        public void EditFrame(object frame) { }
        public void CreateFrameContent(object frame, DockPanel parent) { }
        public int RunCommand(string[] arguments) => 0;
    }

    [Fact]
    public void DisabledFeatureIsNeverLoadedAndEnableLoadsExactlyOnceUntilRestart()
    {
        var feature = new FakeFeature(); int loads = 0;
        var saved = new Dictionary<string, bool>();
        var runtime = new FeatureRuntime(new[] { Package() }, saved, _ => { loads++; return feature; }, (id, value) => saved[id] = value);
        runtime.StartEnabled(); loads.ShouldBe(0);
        runtime.SetEnabled("monitoring", true);
        loads.ShouldBe(1); feature.Starts.ShouldBe(1); saved["monitoring"].ShouldBeTrue();
        runtime.SetEnabled("monitoring", false);
        feature.Stops.ShouldBe(0); runtime.Features.Single().Loaded.ShouldBeTrue();
        runtime.Features.Single().RestartRequired.ShouldBeTrue(); saved["monitoring"].ShouldBeFalse();
        runtime.SetEnabled("monitoring", true); runtime.StartEnabled();
        runtime.Features.Single().RestartRequired.ShouldBeFalse(); loads.ShouldBe(1);
        runtime.SetEnabled("monitoring", false); runtime.Stop(); runtime.Stop();
        feature.Stops.ShouldBe(1);
        var restarted = new FeatureRuntime(new[] { Package() }, saved, _ => throw new Exception("Disabled feature was loaded"), (_, _) => { });
        restarted.StartEnabled(); restarted.Features.Single().Loaded.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => runtime.SetEnabled("monitoring", true));
    }

    [Fact]
    public void SaveFailureLeavesBothPreferenceAndRuntimeUntouched()
    {
        var runtime = new FeatureRuntime(new[] { Package() }, new Dictionary<string, bool>(), _ => throw new Exception("must not load"), (_, _) => throw new IOException());
        Should.Throw<IOException>(() => runtime.SetEnabled("monitoring", true));
        runtime.Features.Single().Enabled.ShouldBeFalse(); runtime.Features.Single().Attempted.ShouldBeFalse();
    }

    [Fact]
    public void FailedPluginIsCleanedUpAndDoesNotBlockOtherPluginsOrLeakErrorDetails()
    {
        var broken = new FakeFeature { FailStart = true, FailStop = true }; var working = new FakeFeature();
        var runtime = new FeatureRuntime(new[] { Package("broken"), Package("working") },
            new Dictionary<string, bool> { ["broken"] = true, ["working"] = true },
            p => p.Manifest.Id == "broken" ? broken : working, (_, _) => { });
        runtime.StartEnabled(); runtime.StartEnabled();
        broken.Starts.ShouldBe(1); broken.Stops.ShouldBe(1); working.Starts.ShouldBe(1);
        runtime.Features[0].Status.ShouldNotContain("private details"); runtime.Features[0].RestartRequired.ShouldBeTrue();
        runtime.Features[1].Loaded.ShouldBeTrue(); runtime.Stop(); working.Stops.ShouldBe(1);
    }

    [Fact]
    public void AssemblyLoadFailureIsReportedAndNotRetriedThisSession()
    {
        int attempts = 0;
        var runtime = new FeatureRuntime(new[] { Package() }, new Dictionary<string, bool>(), _ => { attempts++; throw new FileNotFoundException(); }, (_, _) => { });
        runtime.SetEnabled("monitoring", true); runtime.SetEnabled("monitoring", true);
        attempts.ShouldBe(1); runtime.Features.Single().Error.ShouldBe(nameof(FileNotFoundException));
    }

    [Theory]
    [InlineData("{}", false)] [InlineData("{\"Monitors\":[]}", false)]
    [InlineData("{\"Monitors\":[{}]}", true)] [InlineData("broken", false)]
    public void FirstRunMigratesOnlyExistingMonitorsWithoutLoadingAssemblies(string data, bool enabled)
    {
        File.WriteAllText(Path.Combine(_root, "HardwareMonitoring.json"), data);
        string path = Path.Combine(_root, "Plugins.json");
        var preferences = FeaturePreferences.Load(path, new[] { Package() }, _root);
        preferences.Enabled["monitoring"].ShouldBe(enabled);
        preferences.Enabled["monitoring"] = false; preferences.Save(path);
        FeaturePreferences.Load(path, new[] { Package() }, _root).Enabled["monitoring"].ShouldBeFalse();
        File.ReadAllText(Path.Combine(_root, "HardwareMonitoring.json")).ShouldBe(data);
    }

    [Theory]
    [InlineData("null")] [InlineData("{\"Version\":2}")] [InlineData("{\"Enabled\":null}")]
    public void InvalidPreferencesArePreserved(string data)
    {
        string path = Path.Combine(_root, "Plugins.json"); File.WriteAllText(path, data);
        Should.Throw<InvalidDataException>(() => FeaturePreferences.Load(path, new[] { Package() }, _root));
        File.ReadAllText(path).ShouldBe(data);
    }

    [Fact]
    public void DiscoveryReadsMetadataWithoutRequiringAssemblyAndIsolatesBadPackages()
    {
        string valid = Path.Combine(_root, "valid"); Directory.CreateDirectory(valid);
        File.WriteAllText(Path.Combine(valid, "plugin.json"), JsonConvert.SerializeObject(Package().Manifest));
        string broken = Path.Combine(_root, "broken"); Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken, "plugin.json"), "{\"ApiVersion\":999}");
        var errors = new List<string>();
        FeatureCatalog.Discover(_root, errors).ShouldHaveSingleItem().Manifest.Id.ShouldBe("monitoring");
        errors.ShouldHaveSingleItem(); Should.Throw<InvalidDataException>(() => FeatureCatalog.Discover(_root));
        FeatureCatalog.Discover(Path.Combine(_root, "absent")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("../bad.dll")] [InlineData("C:\\bad.dll")] [InlineData("bad.exe")] [InlineData("")]
    public void ManifestRejectsUnsafeAssemblyPaths(string assembly)
    {
        var manifest = Package().Manifest; manifest.Assembly = assembly;
        Should.Throw<InvalidDataException>(() => FeatureCatalog.Validate(manifest));
    }

    [Fact]
    public void DuplicateCommandAndFrameRegistrationsAreRejected()
    {
        var manifest = Package().Manifest; manifest.Commands = new() { "--sample-command", "--sample-command" };
        Should.Throw<InvalidDataException>(() => FeatureCatalog.Validate(manifest));
        manifest.Commands.Clear(); manifest.FrameTypes = new() { new() { Type = "Test", CreateLabel = "Test" }, new() { Type = "Test", CreateLabel = "Test" } };
        Should.Throw<InvalidDataException>(() => FeatureCatalog.Validate(manifest));
    }

    [Fact]
    public void HostHasNoStaticReferenceToMonitoringOrItsDependencies()
    {
        var names = typeof(IAppFeature).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
        names.ShouldNotContain("DesktopPossible.Monitoring");
        names.ShouldNotContain(n => n != null && (n.StartsWith("LiveCharts") || n.StartsWith("SkiaSharp") || n.StartsWith("LibreHardwareMonitor")));
    }

    [Fact]
    public void MissingPluginFramesRetainOwnershipAndRestoreDisablesProcessActions()
    {
        PluginManager.FrameFeature(JObject.Parse("{\"ItemsType\":\"Monitoring\"}")).ShouldBe("monitoring");
        PluginManager.FrameFeature(JObject.Parse("{\"FeatureId\":\"future\"}")).ShouldBe("future");
        string result = FeatureDataPolicy.PrepareMonitoringRestore("{\"Version\":1,\"Monitors\":[{\"Rules\":[{\"LaunchProcess\":true,\"Name\":\"keep\"}]}]}");
        var restored = JObject.Parse(result); restored.SelectToken("Monitors[0].Rules[0].LaunchProcess")!.Value<bool>().ShouldBeFalse();
        restored.SelectToken("Monitors[0].Rules[0].Name")!.Value<string>().ShouldBe("keep");
        Should.Throw<InvalidDataException>(() => FeatureDataPolicy.PrepareMonitoringRestore("{}"));
    }

    [Fact]
    public void ProtectedHelperFingerprintIncludesPluginNativeFilesAndHostButIgnoresDebugSymbols()
    {
        string plugin = Path.Combine(_root, "plugin"); Directory.CreateDirectory(plugin);
        string exe = Path.Combine(_root, "DesktopPossible.exe"); File.WriteAllText(exe, "host");
        File.WriteAllText(Path.Combine(plugin, "plugin.json"), "{}");
        File.WriteAllText(Path.Combine(plugin, "DesktopPossible.Monitoring.dll"), "plugin");
        string native = Path.Combine(plugin, "runtimes", "win-x64", "native"); Directory.CreateDirectory(native);
        string dll = Path.Combine(native, "chart.dll"); File.WriteAllText(dll, "native");
        string initial = MonitoringPluginPayload.Fingerprint(exe, plugin);
        File.WriteAllText(Path.Combine(plugin, "symbols.pdb"), "debug");
        MonitoringPluginPayload.Fingerprint(exe, plugin).ShouldBe(initial);
        File.WriteAllText(dll, "updated"); MonitoringPluginPayload.Fingerprint(exe, plugin).ShouldNotBe(initial);
        File.WriteAllText(dll, "native"); File.WriteAllText(exe, "updated host"); MonitoringPluginPayload.Fingerprint(exe, plugin).ShouldNotBe(initial);
        File.Delete(Path.Combine(plugin, "plugin.json")); Should.Throw<InvalidDataException>(() => MonitoringPluginPayload.Files(plugin));
    }
}
