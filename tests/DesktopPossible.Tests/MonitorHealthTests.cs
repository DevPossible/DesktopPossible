using System;
using System.IO;
using System.Linq;
using Desktop_Frames;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class MonitorHealthTests
{
    private static HardwareMonitorDefinition Monitor() => new()
    {
        Id = "cpu", Name = "CPU temperature", Sensor = new("cpu", "CPU package", "°C", "Hardware"),
        Health = new() { Mode = MonitorHealthMode.Custom, Warning = 85, Critical = 95, RecoveryMargin = 2 }
    };

    [Fact]
    public void LegacySettingsStayPlainAndHealthChoiceBelongsToEachPlacement()
    {
        JsonConvert.DeserializeObject<MonitorPlacement>("{\"MonitorId\":\"cpu\"}")!.ShowHealth.ShouldBeFalse();
        new MonitorPlacement().ShowHealth.ShouldBeFalse();
        var legacy = JsonConvert.DeserializeObject<HardwareMonitorDefinition>("{\"Id\":\"cpu\",\"Name\":\"CPU\",\"Sensor\":{\"Key\":\"cpu\",\"Name\":\"CPU\",\"Unit\":\"°C\",\"Provider\":\"Hardware\"}}")!;
        legacy.Validate(); legacy.Health.Mode.ShouldBe(MonitorHealthMode.Automatic);
        var frame = new JObject { ["Id"] = "f", ["Title"] = "CPU", ["ItemsType"] = "Monitoring", ["MonitorPlacements"] = JArray.FromObject(new[]
        { new MonitorPlacement { MonitorId = "cpu" }, new MonitorPlacement { MonitorId = "cpu", ShowHealth = true } }) };
        var draft = new MonitoringFrameDraft(frame);
        draft.Placements.Select(p => p.ShowHealth).ShouldBe(new[] { false, true });
        draft.ApplyTo(frame);
        new MonitoringFrameDraft(JObject.Parse(frame.ToString())).Placements.Select(p => p.ShowHealth).ShouldBe(new[] { false, true });
        var other = new MonitoringFrameDraft(frame); other.Placements[0].ShowHealth = true;
        frame["MonitorPlacements"]![0]!["ShowHealth"]!.Value<bool>().ShouldBeFalse();
    }

    [Theory]
    [InlineData(84.9, MonitorHealthLevel.Normal)] [InlineData(85, MonitorHealthLevel.Warning)]
    [InlineData(94.9, MonitorHealthLevel.Warning)] [InlineData(95, MonitorHealthLevel.Critical)]
    [InlineData(0, MonitorHealthLevel.Normal)]
    public void ThresholdBoundariesAreInclusive(double value, MonitorHealthLevel expected) =>
        new MonitorHealthEvaluator().Evaluate(Monitor(), new(value)).Level.ShouldBe(expected);

    [Fact]
    public void HysteresisIsSharedAndCriticalEscalatesImmediately()
    {
        var monitor = Monitor(); var evaluator = new MonitorHealthEvaluator();
        evaluator.Evaluate(monitor, new(85)).Level.ShouldBe(MonitorHealthLevel.Warning);
        evaluator.Evaluate(monitor, new(84)).Level.ShouldBe(MonitorHealthLevel.Warning);
        evaluator.Evaluate(monitor, new(95)).Level.ShouldBe(MonitorHealthLevel.Critical);
        evaluator.Evaluate(monitor, new(93)).Level.ShouldBe(MonitorHealthLevel.Critical);
        evaluator.Evaluate(monitor, new(92)).Level.ShouldBe(MonitorHealthLevel.Warning);
        evaluator.Evaluate(monitor, new(83)).Level.ShouldBe(MonitorHealthLevel.Warning);
        evaluator.Evaluate(monitor, new(82.9)).Level.ShouldBe(MonitorHealthLevel.Normal);
        evaluator.Evaluate(monitor, new(100));
        evaluator.Evaluate(monitor, new(null)).Level.ShouldBe(MonitorHealthLevel.Unknown);
        evaluator.Evaluate(monitor, new(84)).Level.ShouldBe(MonitorHealthLevel.Normal);
        monitor.Enabled = false;
        evaluator.Evaluate(monitor, new(100)).Label.ShouldContain("Disabled");
    }

    [Fact]
    public void LowIsBadAndChangedRangesReevaluateCurrentReading()
    {
        var monitor = Monitor(); monitor.Health.Direction = MonitorRangeDirection.LowIsBad;
        monitor.Health.Warning = 10; monitor.Health.Critical = 5;
        monitor.Validate();
        var evaluator = new MonitorHealthEvaluator();
        evaluator.Evaluate(monitor, new(5)).Level.ShouldBe(MonitorHealthLevel.Critical);
        evaluator.Evaluate(monitor, new(7)).Level.ShouldBe(MonitorHealthLevel.Critical);
        evaluator.Evaluate(monitor, new(8)).Level.ShouldBe(MonitorHealthLevel.Warning);
        evaluator.Evaluate(monitor, new(12)).Level.ShouldBe(MonitorHealthLevel.Warning);
        evaluator.Evaluate(monitor, new(13)).Level.ShouldBe(MonitorHealthLevel.Normal);
        evaluator.Evaluate(monitor, new(5));
        monitor.Health.Warning = 3; monitor.Health.Critical = 0;
        evaluator.Evaluate(monitor, new(5)).Level.ShouldBe(MonitorHealthLevel.Normal);
    }

    [Fact]
    public void AutomaticRangesExplainProviderProvenanceAndNeverGuessFromObservedValues()
    {
        var monitor = Monitor(); monitor.Health.Mode = MonitorHealthMode.Automatic;
        var evaluator = new MonitorHealthEvaluator();
        var fallback = evaluator.Evaluate(monitor, new(60));
        fallback.Level.ShouldBe(MonitorHealthLevel.Normal); fallback.Range.IsFallback.ShouldBeTrue();
        var guided = evaluator.Evaluate(monitor, new(89) { ProviderTemperatureLimit = 100 });
        guided.Level.ShouldBe(MonitorHealthLevel.Warning);
        guided.Range.Warning.ShouldBe(85); guided.Range.Critical.ShouldBe(95);
        guided.Range.Source.ShouldContain("Suggested"); guided.Detail.ShouldContain("may estimate");
        guided.Range.Caption("°C").ShouldContain("Normal < 85");
        monitor.Sensor = monitor.Sensor with { ReadingName = "Core #1 Distance to TjMax" };
        var distance = evaluator.Evaluate(monitor, new(4));
        distance.Level.ShouldBe(MonitorHealthLevel.Critical);
        distance.Range.Direction.ShouldBe(MonitorRangeDirection.LowIsBad);
        distance.Range.Caption("°C").ShouldContain("Normal > 10");
    }

    [Theory]
    [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(0)] [InlineData(200)]
    public void InvalidProviderLimitsUseExplicitFallbackInsteadOfProviderBands(double limit)
    {
        var monitor = Monitor(); monitor.Health.Mode = MonitorHealthMode.Automatic;
        var health = new MonitorHealthEvaluator().Evaluate(monitor, new(70) { ProviderTemperatureLimit = limit });
        health.Range.IsFallback.ShouldBeTrue(); health.Range.ProviderLimit.ShouldBeNull();
        health.Range.Warning.ShouldBe(70); health.Range.Critical.ShouldBe(85);
    }

    [Theory]
    [InlineData(double.NaN)] [InlineData(double.NegativeInfinity)]
    public void NonFiniteReadingsCannotBeHealthy(double value) =>
        new MonitorHealthEvaluator().Evaluate(Monitor(), new(value)).Level.ShouldBe(MonitorHealthLevel.Unknown);

    [Fact]
    public void HighCpuUsageIsActivityNotCriticalHealth()
    {
        var monitor = Monitor(); monitor.Health.Mode = MonitorHealthMode.Automatic;
        monitor.Sensor = new("windows/cpu/total", "CPU", "%", "Windows");
        var evaluator = new MonitorHealthEvaluator();
        evaluator.Evaluate(monitor, new(100)).Level.ShouldBe(MonitorHealthLevel.Busy);
        evaluator.Evaluate(monitor, new(89)).Level.ShouldBe(MonitorHealthLevel.Busy);
        evaluator.Evaluate(monitor, new(87)).Level.ShouldBe(MonitorHealthLevel.Normal);
        monitor.Sensor = new("lhm/cpu/1", "CPU", "%", "Hardware") { DeviceKind = "Cpu", Metric = "Load" };
        evaluator.Evaluate(monitor, new(100)).Label.ShouldContain("Busy");
        monitor.Health.Mode = MonitorHealthMode.Custom;
        evaluator.Evaluate(monitor, new(100)).Level.ShouldBe(MonitorHealthLevel.Critical);
    }

    [Theory]
    [InlineData("nan")] [InlineData("critical")] [InlineData("equal")] [InlineData("reversed")]
    [InlineData("margin")] [InlineData("negative-margin")] [InlineData("margin-nan")]
    [InlineData("overflow")] [InlineData("mode")] [InlineData("direction")]
    public void InvalidHealthSettingsCannotBeSaved(string error)
    {
        var monitor = Monitor();
        switch (error)
        {
            case "nan": monitor.Health.Warning = double.NaN; break;
            case "critical": monitor.Health.Critical = double.PositiveInfinity; break;
            case "equal": monitor.Health.Critical = 85; break;
            case "reversed": monitor.Health.Critical = 80; break;
            case "margin": monitor.Health.RecoveryMargin = 10; break;
            case "negative-margin": monitor.Health.RecoveryMargin = -1; break;
            case "margin-nan": monitor.Health.RecoveryMargin = double.NaN; break;
            case "overflow": monitor.Health.Warning = -double.MaxValue; monitor.Health.Critical = double.MaxValue; break;
            case "mode": monitor.Health.Mode = (MonitorHealthMode)99; break;
            case "direction": monitor.Health.Direction = (MonitorRangeDirection)99; break;
        }
        Should.Throw<ArgumentException>(monitor.Validate);
    }

    [Fact]
    public void HealthWithoutAlertsSharesStatePreservesHistoryAndBecomesUnknownWhenOverdue()
    {
        var monitor = Monitor(); monitor.IntervalSeconds = 1;
        var config = new HardwareMonitoringConfiguration { Monitors = { monitor } };
        var engine = new HardwareMonitoringEngine();
        engine.Configure(config, TimeSpan.Zero);
        engine.Observe(monitor.Id, new(95), DateTimeOffset.UnixEpoch, TimeSpan.Zero);
        engine.SnapshotMonitor(monitor.Id)!.Health!.Level.ShouldBe(MonitorHealthLevel.Critical);
        engine.Snapshot().Single().Health.ShouldBe(engine.SnapshotMonitor(monitor.Id)!.Health);
        engine.SnapshotMonitor(monitor.Id)!.Alarm.ShouldBeFalse(); engine.DrainEvents().ShouldBeEmpty();
        monitor.Health.Warning = 100; monitor.Health.Critical = 110;
        engine.Configure(config, TimeSpan.FromSeconds(1));
        engine.SnapshotMonitor(monitor.Id)!.Health!.Level.ShouldBe(MonitorHealthLevel.Normal);
        engine.SnapshotMonitor(monitor.Id)!.Samples.ShouldHaveSingleItem();
        engine.Maintain(DateTimeOffset.UnixEpoch.AddSeconds(4), TimeSpan.FromSeconds(4));
        engine.SnapshotMonitor(monitor.Id)!.Health!.Level.ShouldBe(MonitorHealthLevel.Unknown);
        engine.DrainEvents().ShouldBeEmpty();
        monitor.Enabled = false; engine.Configure(config, TimeSpan.FromSeconds(4));
        engine.SnapshotMonitor(monitor.Id)!.Health!.Label.ShouldContain("Disabled");
    }

    [Fact]
    public void RangesRoundTripThroughStoreAndRestoreWithoutCreatingAlertActions()
    {
        string path = Path.GetTempFileName();
        try
        {
            var store = new HardwareMonitoringStore(path);
            store.Save(new HardwareMonitoringConfiguration { Monitors = { Monitor() } });
            var restored = HardwareMonitoringStore.PrepareRestore(store.Load());
            restored.Monitors[0].Health.Critical.ShouldBe(95);
            restored.Monitors[0].Rules.ShouldBeEmpty();
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void BandsClipToTheScaleAndReverseForLowReadings()
    {
        var range = MonitorHealthEvaluator.Resolve(Monitor(), new(90));
        var bands = MonitorHealthPresentation.Bands(range, 0, 100);
        bands.Select(b => b.Level).ShouldBe(new[] { MonitorHealthLevel.Normal, MonitorHealthLevel.Warning, MonitorHealthLevel.Critical });
        bands[1].Start.ShouldBe(.85); bands[2].End.ShouldBe(1);
        MonitorHealthPresentation.Bands(range, 96, 100).ShouldHaveSingleItem().Level.ShouldBe(MonitorHealthLevel.Critical);
        MonitorHealthPresentation.Bands(range with { Warning = 10, Critical = 5, Direction = MonitorRangeDirection.LowIsBad }, 0, 20)
            .Select(b => b.Level).ShouldBe(new[] { MonitorHealthLevel.Critical, MonitorHealthLevel.Warning, MonitorHealthLevel.Normal });
        MonitorHealthPresentation.Bands(range, 1, 1).ShouldBeEmpty();
        MonitorHealthPresentation.Bands(range, double.NaN, 100).ShouldBeEmpty();
        MonitorHealthPresentation.Bands(range with { Warning = null, Critical = null }, 0, 100).Single().Level.ShouldBe(MonitorHealthLevel.Unknown);
        MonitorHealthPresentation.Bands(range with { Critical = null, Activity = true }, 0, 100).Single().Level.ShouldBe(MonitorHealthLevel.Busy);
    }
}
