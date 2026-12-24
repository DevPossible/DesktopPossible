using System;
using System.IO;
using Desktop_Frames;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class HardwareMonitoringTests
{
    private static readonly DateTimeOffset Epoch = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static HardwareMonitorDefinition Monitor(string key = "cpu/temperature") => new()
    {
        Name = "CPU", Sensor = new HardwareSensor(key, "CPU", "°C", "test")
    };

    [Fact]
    [Trait("Scenario", "F-001-02")]
    public void Configuration_RejectsDuplicateReadingsEvenWhenDisabled()
    {
        var first = Monitor();
        var second = Monitor();
        second.Enabled = false;
        Should.Throw<ArgumentException>(() => new HardwareMonitoringConfiguration { Monitors = { first, second } }.Validate());
        second.Sensor = second.Sensor with { Key = "cpu/usage" };
        new HardwareMonitoringConfiguration { Monitors = { first, second } }.Validate();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3601)]
    public void Configuration_RejectsInvalidInterval(int seconds)
    {
        var definition = Monitor();
        definition.IntervalSeconds = seconds;
        Should.Throw<ArgumentException>(() => definition.Validate());
    }

    [Fact]
    [Trait("Scenario", "F-001-06")]
    public void History_RollsEachPointOnceAndPreservesExtremaAndMissingCount()
    {
        var history = new MonitorHistory();
        history.Add(Epoch, 10);
        history.Add(Epoch.AddSeconds(1), 100);
        history.Add(Epoch.AddSeconds(2), null);
        history.Add(Epoch.AddSeconds(3), 40);
        history.Prune(Epoch.AddHours(8).AddMinutes(1));
        history.Prune(Epoch.AddHours(8).AddMinutes(2));
        history.Samples().ShouldBeEmpty();
        var hour = history.Hours().ShouldHaveSingleItem();
        hour.Count.ShouldBe(3);
        hour.Average.ShouldBe(50);
        hour.Minimum.ShouldBe(10);
        hour.Maximum.ShouldBe(100);
        hour.MissingCount.ShouldBe(1);
        history.Prune(Epoch.AddHours(177));
        history.Hours().ShouldBeEmpty();
    }

    [Fact]
    public void History_KeepsExactEightHourBoundaryAndRejectsOutOfOrderValues()
    {
        var history = new MonitorHistory();
        history.Add(Epoch, 0);
        history.Prune(Epoch.AddHours(8));
        history.Samples().ShouldHaveSingleItem().Value.ShouldBe(0);
        Should.Throw<ArgumentException>(() => history.Add(Epoch, 1));
        Should.Throw<ArgumentException>(() => history.Add(Epoch.AddSeconds(-1), 1));
        history.Add(Epoch.AddSeconds(1), double.NaN);
        history.Samples()[1].Value.ShouldBeNull();
    }

    [Fact]
    [Trait("Scenario", "F-001-07")]
    [Trait("Scenario", "F-001-08")]
    [Trait("Scenario", "F-001-09")]
    public void Rules_DelayLatchRepeatAndRecoverWithoutTreatingMissingAsRecovery()
    {
        var rule = new MonitorRule { Threshold = 90, RecoveryThreshold = 85, DurationSeconds = 5, RepeatSeconds = 10 };
        var state = new MonitorAlertEvaluator();
        MonitorEventKind? Read(double? value, int seconds) => state.Evaluate(rule, new MonitorReading(value), TimeSpan.FromSeconds(seconds));
        Read(91, 0).ShouldBeNull();
        Read(89, 4).ShouldBeNull();
        Read(91, 5).ShouldBeNull();
        Read(91, 10).ShouldBe(MonitorEventKind.Triggered);
        Read(88, 11).ShouldBeNull();
        Read(null, 30).ShouldBeNull();
        state.Active.ShouldBeTrue();
        Read(88, 31).ShouldBe(MonitorEventKind.Reminder);
        Read(85, 32).ShouldBeNull();
        Read(84, 33).ShouldBe(MonitorEventKind.Recovered);
        state.Active.ShouldBeFalse();
        Read(91, 34).ShouldBeNull();
        Read(91, 39).ShouldBe(MonitorEventKind.Triggered);
        state.Episode.ShouldBe(2);
    }

    [Fact]
    public void Rules_MissingBreaksPendingEvidenceAndBelowUsesInverseHysteresis()
    {
        var rule = new MonitorRule { Condition = MonitorCondition.Below, Threshold = 500, RecoveryThreshold = 600, DurationSeconds = 5 };
        var state = new MonitorAlertEvaluator();
        state.Evaluate(rule, new MonitorReading(0), TimeSpan.Zero).ShouldBeNull();
        state.Evaluate(rule, new MonitorReading(null), TimeSpan.FromSeconds(4)).ShouldBeNull();
        state.Evaluate(rule, new MonitorReading(0), TimeSpan.FromSeconds(5)).ShouldBeNull();
        state.Evaluate(rule, new MonitorReading(0), TimeSpan.FromSeconds(10)).ShouldBe(MonitorEventKind.Triggered);
        state.Evaluate(rule, new MonitorReading(550), TimeSpan.FromSeconds(11)).ShouldBeNull();
        state.Evaluate(rule, new MonitorReading(601), TimeSpan.FromSeconds(12)).ShouldBe(MonitorEventKind.Recovered);
    }

    [Fact]
    public void NoData_UsesLastValidReadingAndHasIndependentRecovery()
    {
        var rule = new MonitorRule { Condition = MonitorCondition.NoData, DurationSeconds = 5 };
        var state = new MonitorAlertEvaluator();
        state.Evaluate(rule, new MonitorReading(30), TimeSpan.Zero).ShouldBeNull();
        state.Evaluate(rule, new MonitorReading(null), TimeSpan.FromSeconds(4)).ShouldBeNull();
        state.Evaluate(rule, new MonitorReading(null), TimeSpan.FromSeconds(5)).ShouldBe(MonitorEventKind.Triggered);
        state.Evaluate(rule, new MonitorReading(0), TimeSpan.FromSeconds(6)).ShouldBe(MonitorEventKind.Recovered);
    }

    [Fact]
    public void Store_RoundTripsDefinitionsAndDoesNotOverwriteCorruptOrFutureData()
    {
        var directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "monitors.json");
            var store = new HardwareMonitoringStore(path);
            store.Load().Monitors.ShouldBeEmpty();
            var definition = Monitor();
            store.Save(new HardwareMonitoringConfiguration { Monitors = { definition } });
            store.Load().Monitors.ShouldHaveSingleItem().Id.ShouldBe(definition.Id);
            File.WriteAllText(path, "{ invalid");
            Should.Throw<Newtonsoft.Json.JsonException>(() => store.Load());
            File.ReadAllText(path).ShouldBe("{ invalid");
            File.WriteAllText(path, "{\"Version\":99}");
            Should.Throw<ArgumentException>(() => store.Load());
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void ValidationRejectsMalformedRulesAndUnsafeHysteresis()
    {
        var rule = new MonitorRule { RecoveryThreshold = 100, Threshold = 90 };
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.Condition = MonitorCondition.Below; rule.RecoveryThreshold = 80;
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.RecoveryThreshold = 100; rule.DurationSeconds = -1;
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.DurationSeconds = 0; rule.RepeatSeconds = -1;
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.RepeatSeconds = 0; rule.Threshold = double.PositiveInfinity;
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.Threshold = 90; rule.Condition = (MonitorCondition)999;
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.Condition = MonitorCondition.NoData;
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.DurationSeconds = 1; rule.Actions.Pushbullet = true; rule.Actions.AllDevices = false;
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.Actions.DeviceIds.Add("phone"); rule.Validate();
        rule.Actions.LaunchProcess = true; rule.Actions.Executable = "relative.exe";
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.Actions.Executable = @"C:\Tools\script.bat";
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.Actions.Executable = @"C:\Tools\program.exe"; rule.Actions.Arguments.Add("{unknown}");
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.Actions.Arguments.Clear(); rule.Actions.WorkingDirectory = "relative";
        Should.Throw<ArgumentException>(() => rule.Validate());
        rule.Actions.WorkingDirectory = @"C:\Tools"; rule.Validate();
    }

    [Fact]
    public void ConfigurationRejectsMissingIdentityAndDuplicateRuleIds()
    {
        var monitor = Monitor(); monitor.Name = "";
        Should.Throw<ArgumentException>(() => monitor.Validate());
        monitor.Name = "CPU";
        monitor.Rules.Add(new MonitorRule { Id = "same" });
        monitor.Rules.Add(new MonitorRule { Id = "same" });
        Should.Throw<ArgumentException>(() => monitor.Validate());
        Should.Throw<ArgumentException>(() => new HardwareMonitoringConfiguration { Monitors = null! }.Validate());
        Should.Throw<ArgumentException>(() => new HardwareMonitoringConfiguration { Version = 2 }.Validate());
        Should.Throw<ArgumentException>(() => new MonitorRule { Actions = null! }.Validate());
    }

    [Fact]
    public void AllMissingHoursRemainGapsAndTimezoneIsNormalized()
    {
        var history = new MonitorHistory();
        var local = Epoch.ToOffset(TimeSpan.FromHours(-6));
        history.Add(local, null);
        history.Add(local.AddSeconds(1), double.NegativeInfinity);
        history.Prune(Epoch.AddHours(9));
        var hour = history.Hours().ShouldHaveSingleItem();
        hour.Start.ShouldBe(Epoch);
        hour.Average.ShouldBeNull(); hour.Minimum.ShouldBeNull(); hour.Maximum.ShouldBeNull();
        hour.Count.ShouldBe(0); hour.MissingCount.ShouldBe(2);
    }

    [Fact]
    public void DisabledRulesRearmAndRejectBackwardsTime()
    {
        var rule = new MonitorRule { Threshold = 10, RecoveryThreshold = 9 };
        var state = new MonitorAlertEvaluator();
        state.Evaluate(rule, new MonitorReading(11), TimeSpan.Zero).ShouldBe(MonitorEventKind.Triggered);
        rule.Enabled = false;
        state.Evaluate(rule, new MonitorReading(11), TimeSpan.FromSeconds(1)).ShouldBeNull();
        state.Active.ShouldBeFalse();
        rule.Enabled = true;
        state.Evaluate(rule, new MonitorReading(11), TimeSpan.FromSeconds(2)).ShouldBe(MonitorEventKind.Triggered);
        Should.Throw<ArgumentException>(() => state.Evaluate(rule, new MonitorReading(11), TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void BackupRestorePreservesCredentialAndDisablesImportedProcessActions()
    {
        var directory = Path.Combine(Path.GetTempPath(), "monitor-restore-" + Guid.NewGuid().ToString("N"));
        string source = Path.Combine(directory, "source"), destination = Path.Combine(directory, "destination");
        Directory.CreateDirectory(source); Directory.CreateDirectory(destination);
        try
        {
            var monitor = Monitor();
            monitor.Rules.Add(new MonitorRule { Actions = new MonitorActions { LaunchProcess = true, Executable = @"C:\Tools\program.exe" } });
            var configuration = new HardwareMonitoringConfiguration { Monitors = { monitor } };
            new HardwareMonitoringStore(Path.Combine(source, "HardwareMonitoring.json")).Save(configuration);
            File.WriteAllText(Path.Combine(source, "HardwareMonitoring.credential"), "foreign-protected-token");
            File.WriteAllText(Path.Combine(destination, "HardwareMonitoring.credential"), "local-protected-token");
            BackupManager.CopyDirectory(source, destination, restoreMonitoringSettings: true);
            File.ReadAllText(Path.Combine(destination, "HardwareMonitoring.credential")).ShouldBe("local-protected-token");
            new HardwareMonitoringStore(Path.Combine(destination, "HardwareMonitoring.json")).Load().Monitors[0].Rules[0].Actions.LaunchProcess.ShouldBeFalse();
            new HardwareMonitoringStore(Path.Combine(source, "HardwareMonitoring.json")).Load().Monitors[0].Rules[0].Actions.LaunchProcess.ShouldBeTrue();
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void FullBackupIncludesDefinitionsButExcludesProtectedCredentialAndTemporaryFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "monitor-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "HardwareMonitoring.json"), "{}");
            File.WriteAllText(Path.Combine(directory, "HardwareMonitoring.credential"), "protected-token");
            File.WriteAllText(Path.Combine(directory, "HardwareMonitoring.credential.tmp"), "protected-token");
            using var stream = new MemoryStream();
            using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                typeof(BackupManager).GetMethod("AddTreeToZip", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                    .Invoke(null, new object[] { archive, directory, "Data" });
            }
            stream.Position = 0;
            using var restored = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read);
            restored.Entries.ShouldHaveSingleItem().FullName.ShouldBe("Data/HardwareMonitoring.json");
        }
        finally { Directory.Delete(directory, true); }
    }
}
