using System;
using Desktop_Frames;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class HardwareMonitoringEngineTests
{
    private static readonly DateTimeOffset Epoch = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static HardwareMonitorDefinition Definition(string key, int interval) => new()
    {
        Name = key, Sensor = new HardwareSensor(key, key, "%", "fake"), IntervalSeconds = interval,
        Rules = { new MonitorRule { Threshold = 90, RecoveryThreshold = 80 } }
    };

    [Fact]
    [Trait("Scenario", "F-001-02")]
    [Trait("Scenario", "F-001-03")]
    [Trait("Scenario", "F-001-05")]
    public void IndependentSchedulesDoNotNeedViewsOrCatchUpAfterDelays()
    {
        var fast = Definition("cpu", 1);
        var slow = Definition("memory", 10);
        var configuration = new HardwareMonitoringConfiguration { Monitors = { fast, slow } };
        var engine = new HardwareMonitoringEngine();
        engine.Configure(configuration, TimeSpan.Zero);
        engine.TakeDue(TimeSpan.Zero).Length.ShouldBe(2);
        engine.TakeDue(TimeSpan.Zero).ShouldBeEmpty();
        engine.TakeDue(TimeSpan.FromSeconds(1)).ShouldHaveSingleItem().Id.ShouldBe(fast.Id);
        engine.TakeDue(TimeSpan.FromSeconds(100)).Length.ShouldBe(2);
        engine.TakeDue(TimeSpan.FromSeconds(100)).ShouldBeEmpty();
        engine.Observe(fast.Id, new MonitorReading(95), Epoch.AddSeconds(100), TimeSpan.FromSeconds(100));
        engine.DrainEvents().ShouldHaveSingleItem().Kind.ShouldBe(MonitorEventKind.Triggered);
        engine.Snapshot().Length.ShouldBe(2);
        engine.Snapshot().Length.ShouldBe(2); // extra consumers neither sample nor dispatch
        engine.DrainEvents().ShouldBeEmpty();
    }

    [Fact]
    public void UnchangedConfigurationKeepsHistoryAndAlarmAndCopiesExternalObjects()
    {
        var definition = Definition("cpu", 1);
        var configuration = new HardwareMonitoringConfiguration { Monitors = { definition } };
        var engine = new HardwareMonitoringEngine();
        engine.Configure(configuration, TimeSpan.Zero);
        engine.Observe(definition.Id, new MonitorReading(95), Epoch, TimeSpan.Zero);
        engine.DrainEvents().Length.ShouldBe(1);
        engine.Configure(configuration, TimeSpan.FromSeconds(1));
        engine.Observe(definition.Id, new MonitorReading(95), Epoch.AddSeconds(1), TimeSpan.FromSeconds(1));
        engine.DrainEvents().ShouldBeEmpty();
        var snapshot = engine.Snapshot().ShouldHaveSingleItem();
        snapshot.Alarm.ShouldBeTrue();
        snapshot.Samples.Length.ShouldBe(2);
        definition.Name = "external mutation";
        snapshot.Definition.Rules.Clear();
        engine.Snapshot().ShouldHaveSingleItem().Definition.Name.ShouldBe("cpu");
        engine.Snapshot().ShouldHaveSingleItem().Definition.Rules.Count.ShouldBe(1);
    }

    [Fact]
    public void PermissionRefreshSamplesOnlyAddedEnabledMonitorsAndPreservesHistoryAndAlerts()
    {
        var enabled = Definition("temperature", 3600);
        var disabled = Definition("disabled", 5); disabled.Enabled = false;
        var engine = new HardwareMonitoringEngine();
        engine.Configure(new HardwareMonitoringConfiguration { Monitors = { enabled, disabled } }, TimeSpan.Zero);
        engine.TakeDue(TimeSpan.Zero).ShouldHaveSingleItem();
        engine.Observe(enabled.Id, new MonitorReading(95), Epoch, TimeSpan.Zero);
        engine.DrainEvents().ShouldHaveSingleItem();
        engine.TakeDue(TimeSpan.FromSeconds(1)).ShouldBeEmpty();
        var refresh = engine.TakeRefresh(TimeSpan.FromSeconds(2)).ShouldHaveSingleItem();
        refresh.Id.ShouldBe(enabled.Id);
        refresh.Name = "external change";
        engine.SnapshotMonitor(enabled.Id)!.Definition.Name.ShouldBe("temperature");
        engine.SnapshotMonitor(enabled.Id)!.Samples.ShouldHaveSingleItem();
        engine.SnapshotMonitor(enabled.Id)!.Alarm.ShouldBeTrue();
        engine.DrainEvents().ShouldBeEmpty();
        engine.Observe(enabled.Id, new MonitorReading(70), Epoch.AddSeconds(2), TimeSpan.FromSeconds(2));
        engine.SnapshotMonitor(enabled.Id)!.Reading.Value.ShouldBe(70);
        engine.SnapshotMonitor(enabled.Id)!.Samples.Length.ShouldBe(2);
        engine.TakeDue(TimeSpan.FromSeconds(3601)).ShouldBeEmpty();
        engine.TakeDue(TimeSpan.FromSeconds(3602)).ShouldHaveSingleItem();
        Should.Throw<ArgumentException>(() => engine.TakeRefresh(TimeSpan.Zero));
    }

    [Fact]
    public void NoDataTimeoutRunsEvenWhenNoProviderReturnsAReading()
    {
        var definition = Definition("cpu", 60);
        definition.Rules.Clear();
        definition.Rules.Add(new MonitorRule { Condition = MonitorCondition.NoData, DurationSeconds = 5 });
        var engine = new HardwareMonitoringEngine();
        engine.Configure(new HardwareMonitoringConfiguration { Monitors = { definition } }, TimeSpan.Zero);
        engine.Maintain(Epoch.AddSeconds(5), TimeSpan.FromSeconds(5));
        engine.DrainEvents().ShouldHaveSingleItem().Kind.ShouldBe(MonitorEventKind.Triggered);
    }

    [Fact]
    public void DisableStopsCollectionAndActionsWhileHistoryStillExpires()
    {
        var definition = Definition("cpu", 1);
        var configuration = new HardwareMonitoringConfiguration { Monitors = { definition } };
        var engine = new HardwareMonitoringEngine();
        engine.Configure(configuration, TimeSpan.Zero);
        engine.Observe(definition.Id, new MonitorReading(5), Epoch, TimeSpan.Zero);
        definition.Enabled = false;
        engine.Configure(configuration, TimeSpan.FromSeconds(1));
        engine.TakeDue(TimeSpan.FromSeconds(2)).ShouldBeEmpty();
        engine.Observe(definition.Id, new MonitorReading(100), Epoch.AddSeconds(2), TimeSpan.FromSeconds(2));
        engine.DrainEvents().ShouldBeEmpty();
        engine.Maintain(Epoch.AddDays(8), TimeSpan.FromDays(8));
        engine.Snapshot().ShouldHaveSingleItem().Samples.ShouldBeEmpty();
        engine.Snapshot().ShouldHaveSingleItem().Hours.ShouldBeEmpty();
        configuration.Monitors.Clear();
        engine.Configure(configuration, TimeSpan.FromDays(8));
        engine.Snapshot().ShouldBeEmpty();
    }

    [Fact]
    public void MissedIntervalsBreakPendingEvidenceAndLeaveAHistoricalGap()
    {
        var monitor = Definition("cpu", 1);
        monitor.Rules[0].DurationSeconds = 5;
        var engine = new HardwareMonitoringEngine();
        engine.Configure(new HardwareMonitoringConfiguration { Monitors = { monitor } }, TimeSpan.Zero);
        engine.Observe(monitor.Id, new MonitorReading(95), Epoch, TimeSpan.Zero);
        engine.Observe(monitor.Id, new MonitorReading(95), Epoch.AddHours(1), TimeSpan.FromHours(1));
        engine.DrainEvents().ShouldBeEmpty();
        var snapshot = engine.SnapshotMonitor(monitor.Id)!;
        snapshot.Samples.Length.ShouldBe(3);
        snapshot.Samples[1].Value.ShouldBeNull();
        engine.SnapshotMonitor("deleted").ShouldBeNull();
        Should.Throw<ArgumentException>(() => engine.TakeDue(TimeSpan.Zero));
    }

    [Fact]
    public void RateChangesKeepHistoryAndEditsRearmOnlyChangedRules()
    {
        var monitor = Definition("cpu", 1);
        var configuration = new HardwareMonitoringConfiguration { Monitors = { monitor } };
        var engine = new HardwareMonitoringEngine();
        engine.Configure(configuration, TimeSpan.Zero);
        engine.Observe(monitor.Id, new MonitorReading(95), Epoch, TimeSpan.Zero);
        engine.DrainEvents().Length.ShouldBe(1);
        monitor.IntervalSeconds = 10;
        engine.Configure(configuration, TimeSpan.FromSeconds(1));
        engine.TakeDue(TimeSpan.FromSeconds(1)).ShouldHaveSingleItem();
        engine.SnapshotMonitor(monitor.Id)!.Samples.Length.ShouldBe(1);
        monitor.Rules[0].Threshold = 99;
        engine.Configure(configuration, TimeSpan.FromSeconds(2));
        engine.Observe(monitor.Id, new MonitorReading(95), Epoch.AddSeconds(2), TimeSpan.FromSeconds(2));
        engine.SnapshotMonitor(monitor.Id)!.Alarm.ShouldBeFalse();
    }

    [Fact]
    public void OverdueReadingBecomesUnavailableWithoutClearingAnActiveAlarm()
    {
        var monitor = Definition("cpu", 1);
        var engine = new HardwareMonitoringEngine();
        engine.Configure(new HardwareMonitoringConfiguration { Monitors = { monitor } }, TimeSpan.Zero);
        engine.Observe(monitor.Id, new MonitorReading(95), Epoch, TimeSpan.Zero);
        engine.DrainEvents().ShouldHaveSingleItem();
        engine.Maintain(Epoch.AddSeconds(3), TimeSpan.FromSeconds(3));
        var snapshot = engine.SnapshotMonitor(monitor.Id, false)!;
        snapshot.Reading.IsValid.ShouldBeFalse();
        snapshot.Reading.Status.ShouldBe("Reading overdue");
        snapshot.Alarm.ShouldBeTrue();
        snapshot.Samples.ShouldBeEmpty();
        engine.DrainEvents().ShouldBeEmpty();
        engine.Observe(monitor.Id, new MonitorReading(70), Epoch.AddSeconds(4), TimeSpan.FromSeconds(4));
        engine.SnapshotMonitor(monitor.Id)!.Alarm.ShouldBeFalse();
    }

    [Fact]
    public void ClockRollbackUpdatesCurrentReadingWithoutCorruptingHistory()
    {
        var monitor = Definition("cpu", 1);
        var engine = new HardwareMonitoringEngine();
        engine.Configure(new HardwareMonitoringConfiguration { Monitors = { monitor } }, TimeSpan.Zero);
        engine.Observe(monitor.Id, new MonitorReading(20), Epoch, TimeSpan.Zero);
        engine.Observe(monitor.Id, new MonitorReading(30), Epoch.AddSeconds(-10), TimeSpan.FromSeconds(1));
        var snapshot = engine.SnapshotMonitor(monitor.Id)!;
        snapshot.Reading.Value.ShouldBe(30);
        snapshot.Samples.ShouldHaveSingleItem().Value.ShouldBe(20);
        engine.Observe(monitor.Id, new MonitorReading(40), Epoch.AddSeconds(1), TimeSpan.FromSeconds(2));
        engine.SnapshotMonitor(monitor.Id)!.Samples.Length.ShouldBe(2);
    }
}
