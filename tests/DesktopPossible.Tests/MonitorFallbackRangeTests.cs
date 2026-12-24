using System;
using Desktop_Frames;
using Newtonsoft.Json;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class MonitorFallbackRangeTests
{
    private static HardwareMonitorDefinition Monitor(string kind = "Cpu", string key = "fixture", string name = "Core Max", string unit = "°C") =>
        new() { Id = "fixture", Name = name, Sensor = new(key, name, unit, "Hardware") { DeviceKind = kind, ReadingName = name } };

    [Theory]
    [InlineData("Cpu", "fixture", "Core Max", 85, 95)]
    [InlineData("GpuNvidia", "fixture", "GPU Core", 80, 90)]
    [InlineData("GpuAmd", "fixture", "GPU Hot Spot", 90, 100)]
    [InlineData("GpuIntel", "fixture", "GPU Hotspot", 90, 100)]
    [InlineData("GpuNvidia", "fixture", "GPU Memory Junction", 90, 100)]
    [InlineData("GpuNvidia", "fixture", "GPU Memory", 90, 100)]
    [InlineData("Storage", "fixture", "Composite", 60, 70)]
    [InlineData("Motherboard", "fixture", "Temperature #1", 70, 85)]
    [InlineData("", "lhm/intelcpu/0/temperature/0", "Core Max", 85, 95)]
    [InlineData("", "lhm/amdcpu/0/temperature/0", "Core", 85, 95)]
    [InlineData("", "lhm/gpu-nvidia/0/temperature/0", "GPU Core", 80, 90)]
    [InlineData("", "lhm/nvme/0/temperature/0", "Composite", 60, 70)]
    [InlineData("", "lhm/hdd/0/temperature/0", "Drive", 60, 70)]
    [InlineData("", "lhm/ssd/0/temperature/0", "Drive", 60, 70)]
    [InlineData("gpuamd", "fixture", "GPU HOTSPOT", 90, 100)]
    public void MissingLimitsUseDeviceSpecificSuggestions(string kind, string key, string name, double warning, double critical)
    {
        var monitor = Monitor(kind, key, name); var evaluator = new MonitorHealthEvaluator();
        var health = evaluator.Evaluate(monitor, new(warning));
        health.Range.Warning.ShouldBe(warning); health.Range.Critical.ShouldBe(critical);
        health.Range.RecoveryMargin.ShouldBe(2); health.Range.IsFallback.ShouldBeTrue(); health.Range.ProviderLimit.ShouldBeNull();
        health.Range.Source.ShouldStartWith("Suggested fallback"); health.Detail.ShouldContain("Override");
        health.Level.ShouldBe(MonitorHealthLevel.Warning);
        evaluator.Evaluate(monitor, new(critical)).Level.ShouldBe(MonitorHealthLevel.Critical);
        evaluator.Evaluate(monitor, new(critical - 1)).Level.ShouldBe(MonitorHealthLevel.Critical);
        evaluator.Evaluate(monitor, new(critical - 3)).Level.ShouldBe(MonitorHealthLevel.Warning);
        evaluator.Evaluate(monitor, new(warning - 3)).Level.ShouldBe(MonitorHealthLevel.Normal);
    }

    [Fact]
    public void CustomThenProviderThenFallbackPrecedenceAndMetadataChangesReevaluate()
    {
        var monitor = Monitor(); var evaluator = new MonitorHealthEvaluator();
        evaluator.Evaluate(monitor, new(96)).Level.ShouldBe(MonitorHealthLevel.Critical);
        var provider = evaluator.Evaluate(monitor, new(96) { ProviderTemperatureLimit = 110 });
        provider.Level.ShouldBe(MonitorHealthLevel.Warning); provider.Range.IsFallback.ShouldBeFalse();
        provider.Range.Warning.ShouldBe(95); provider.Range.Critical.ShouldBe(105);
        monitor.Health = new() { Mode = MonitorHealthMode.Custom, Warning = 97, Critical = 102 };
        var custom = evaluator.Evaluate(monitor, new(96) { ProviderTemperatureLimit = 100 });
        custom.Level.ShouldBe(MonitorHealthLevel.Normal); custom.Range.Warning.ShouldBe(97); custom.Range.IsFallback.ShouldBeFalse();
        monitor.Health.Mode = MonitorHealthMode.Automatic;
        evaluator.Evaluate(monitor, new(96)).Range.Warning.ShouldBe(85);
    }

    [Fact]
    public void HeadroomDoesNotTurnIntoHighTemperatureFallback()
    {
        var monitor = Monitor(name: "Core #1 Distance to TjMax");
        var health = new MonitorHealthEvaluator().Evaluate(monitor, new(4));
        health.Range.Direction.ShouldBe(MonitorRangeDirection.LowIsBad); health.Range.Warning.ShouldBe(10);
        health.Range.IsFallback.ShouldBeFalse(); health.Level.ShouldBe(MonitorHealthLevel.Critical);
    }

    [Theory]
    [InlineData("RPM")] [InlineData("V")] [InlineData("W")] [InlineData("MHz")] [InlineData("GB")]
    public void TemperatureFallbacksAreNeverAppliedToUnrelatedUnits(string unit)
    {
        var health = new MonitorHealthEvaluator().Evaluate(Monitor(unit: unit), new(100));
        health.Range.HasBands.ShouldBeFalse(); health.Range.IsFallback.ShouldBeFalse(); health.Level.ShouldBe(MonitorHealthLevel.Unknown);
    }

    [Fact]
    public void MissingSamplesStayUnavailableAndFallbacksDoNotCreateAlertsOrRewriteSettings()
    {
        var monitor = Monitor(); string original = JsonConvert.SerializeObject(monitor);
        var engine = new HardwareMonitoringEngine(); engine.Configure(new() { Monitors = { monitor } }, TimeSpan.Zero);
        engine.Observe(monitor.Id, new(99), DateTimeOffset.UnixEpoch, TimeSpan.Zero);
        engine.SnapshotMonitor(monitor.Id)!.Health!.Level.ShouldBe(MonitorHealthLevel.Critical);
        engine.SnapshotMonitor(monitor.Id)!.Alarm.ShouldBeFalse(); engine.DrainEvents().ShouldBeEmpty();
        engine.Observe(monitor.Id, new(null, "Unavailable"), DateTimeOffset.UnixEpoch.AddSeconds(1), TimeSpan.FromSeconds(1));
        var health = engine.SnapshotMonitor(monitor.Id)!.Health!;
        health.Level.ShouldBe(MonitorHealthLevel.Unknown); health.Label.ShouldContain("Unavailable"); health.Range.HasBands.ShouldBeTrue();
        JsonConvert.SerializeObject(monitor).ShouldBe(original);
    }
}
