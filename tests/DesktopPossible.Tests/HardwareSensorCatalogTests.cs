using System;
using System.Linq;
using Desktop_Frames;
using Newtonsoft.Json;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class HardwareSensorCatalogTests
{
    private static HardwareSensor Sensor(string key, string device, string name, string kind, string metric, string reading, string unit = "°C") =>
        new(key, name + " · " + reading, unit, "Hardware")
        { DeviceId = device, DeviceName = name, DeviceKind = kind, Metric = metric, ReadingName = reading };

    [Fact]
    public void HundredsOfSensorsAreNarrowedByDeviceThenMetricWithoutLossOrDuplicates()
    {
        var sensors = Enumerable.Range(0, 400).Select(i => Sensor("key/" + i, "device/" + i / 100,
            "Device " + i / 100, i < 200 ? "Cpu" : "GpuNvidia", i % 2 == 0 ? "Temperature" : "Load", "Core " + i, i % 2 == 0 ? "°C" : "%")).ToArray();
        var categories = HardwareSensorCatalog.Build(sensors.Append(sensors[0]));
        categories.Select(c => c.Name).ShouldBe(new[] { "Processors", "Graphics" });
        categories.All(c => c.Devices.Length == 2).ShouldBeTrue();
        categories.SelectMany(c => c.Devices).All(d => d.Metrics.Length == 2).ShouldBeTrue();
        categories[0].Devices[0].Metrics[0].Readings.Length.ShouldBe(50);
        var flattened = categories.SelectMany(c => c.Devices).SelectMany(d => d.Metrics).SelectMany(m => m.Readings).ToArray();
        flattened.Select(s => s.Key).OrderBy(k => k).ShouldBe(sensors.Select(s => s.Key).OrderBy(k => k));
    }

    [Fact]
    public void WindowsUsageJoinsOnePhysicalProcessorAndPrioritizesWholeDeviceReading()
    {
        var physical = Sensor("lhm/cpu/0/temperature/0", "lhm/cpu/0", "AMD processor", "Cpu", "Temperature", "CPU Package");
        var total = new HardwareSensor("windows/cpu/total", "CPU · Total usage", "%", "Windows");
        var logical = new HardwareSensor("windows/cpu/0/0", "CPU · Logical processor 0:0", "%", "Windows");
        var device = HardwareSensorCatalog.Build(new[] { logical, physical, total }).ShouldHaveSingleItem().Devices.ShouldHaveSingleItem();
        device.Name.ShouldBe("AMD processor");
        device.Metrics.Select(m => m.Name).ShouldBe(new[] { "Temperature", "Usage" });
        device.Metrics[1].Readings[0].Key.ShouldBe(total.Key);
        device.Metrics[1].Readings[0].Provider.ShouldBe("Windows");
        total.DeviceId.ShouldBe(""); // catalog does not mutate discovery or saved definitions
    }

    [Fact]
    public void MultiSocketMachinesKeepWindowsAggregateSeparateAndSameNameDevicesDistinct()
    {
        var first = Sensor("a/temp", "cpu/a", "Identical processor", "Cpu", "Temperature", "Package");
        var second = Sensor("b/temp", "cpu/b", "Identical processor", "Cpu", "Temperature", "Package");
        var total = new HardwareSensor("windows/cpu/total", "CPU · Total usage", "%", "Windows");
        var devices = HardwareSensorCatalog.Build(new[] { first, second, total }).ShouldHaveSingleItem().Devices;
        devices.Length.ShouldBe(3);
        devices.Select(d => d.Name).Distinct().Count().ShouldBe(3);
        devices.Single(d => d.Id == "windows/cpu").Name.ShouldBe("All processors (Windows)");
        HardwareSensorCatalog.Build(new[] { total, second, first })[0].Devices.Select(d => (d.Id, d.Name))
            .ShouldBe(devices.Select(d => (d.Id, d.Name)));
    }

    [Fact]
    public void MemoryMergePreservesKeysAndUnknownMetricsRemainAvailable()
    {
        var windows = new HardwareSensor("windows/memory/load", "Memory · Usage", "%", "Windows");
        var ram = Sensor("ram/data", "ram", "Physical memory", "Memory", "Data", "Virtual memory used", "GB");
        var unknown = Sensor("new/sensor", "new", "New device", "FutureDevice", "FutureMetric", "New reading", "units");
        var catalog = HardwareSensorCatalog.Build(new[] { windows, ram, unknown });
        catalog[0].Devices.ShouldHaveSingleItem().Metrics.Length.ShouldBe(2);
        catalog[1].Name.ShouldBe("Other hardware");
        catalog[1].Devices[0].Metrics[0].Name.ShouldBe("FutureMetric");
        HardwareSensorCatalog.Build(Array.Empty<HardwareSensor>()).ShouldBeEmpty();
    }

    [Fact]
    public void UnavailableSensorsAreExplainedAndNeverHidden()
    {
        var sensor = Sensor("temp", "cpu", "CPU", "Cpu", "Temperature", "CPU Package") with { Available = false };
        var reading = HardwareSensorCatalog.Build(new[] { sensor })[0].Devices[0].Metrics[0].Readings.ShouldHaveSingleItem();
        HardwareSensorCatalog.ReadingGuidance(reading).ShouldContain("package temperature");
        HardwareSensorCatalog.ReadingGuidance(reading).ShouldContain("No value was available");
        HardwareSensorCatalog.ReadingGuidance(reading with { Available = true }).ShouldNotContain("No value was available");
    }

    [Fact]
    public void NetworkFiltersAreMarkedForOptionalExpansionButActualAndVpnAdaptersStayVisible()
    {
        var names = new[] { "Wi-Fi", "DockEthernet", "PIA OpenVPN Adapter", "Wi-Fi-QoS Packet Scheduler-0000", "Ethernet-WFP Native MAC Layer LightWeight Filter-0000", "Ethernet (Kernel Debugger)" };
        var devices = HardwareSensorCatalog.Build(names.Select((name, i) => Sensor("key" + i, "nic" + i, name, "Network", "Throughput", "Download speed", "B/s")))[0].Devices;
        devices.Where(d => !d.IsSystemInterface).Select(d => d.Name).ShouldBe(new[] { "DockEthernet", "PIA OpenVPN Adapter", "Wi-Fi" });
        devices.Count(d => d.IsSystemInterface).ShouldBe(3);
        devices.Length.ShouldBe(names.Length);
    }

    [Theory]
    [InlineData("windows/cpu/total", "Total usage", false)]
    [InlineData("windows/cpu/0/0", "Logical processor 0:0", true)]
    [InlineData("lhm/core/1", "CPU Core #1 Thread #2", true)]
    [InlineData("lhm/core/2", "P-Core #2", true)]
    [InlineData("lhm/core/3", "E-Core #3", true)]
    [InlineData("lhm/max", "Core Max", false)]
    [InlineData("lhm/avg", "Core Average", false)]
    [InlineData("lhm/package", "CPU Package", false)]
    public void IndividualCoresAreDistinctFromOverviewReadings(string key, string name, bool expected) =>
        HardwareSensorCatalog.IsDetailedReading(Sensor(key, "cpu", "CPU", "Cpu", "Temperature", name)).ShouldBe(expected);

    [Fact]
    public void NumberedCoresSortInHumanOrder()
    {
        var sensors = new[] { 10, 2, 1 }.Select(i => Sensor("core/" + i, "cpu", "CPU", "Cpu", "Temperature", "P-Core #" + i));
        HardwareSensorCatalog.Build(sensors)[0].Devices[0].Metrics[0].Readings.Select(r => r.ReadingName)
            .ShouldBe(new[] { "P-Core #1", "P-Core #2", "P-Core #10" });
    }

    [Theory]
    [InlineData("GpuAmd", "Graphics")]
    [InlineData("GpuIntel", "Graphics")]
    [InlineData("Storage", "Storage")]
    [InlineData("SuperIO", "Motherboard")]
    [InlineData("EmbeddedController", "Motherboard")]
    [InlineData("Motherboard", "Motherboard")]
    [InlineData("Network", "Network")]
    [InlineData("Cooler", "Cooling & controllers")]
    [InlineData("AquaComputer", "Cooling & controllers")]
    [InlineData("Psu", "Power supplies")]
    [InlineData("Battery", "Batteries")]
    public void HardwareKindsHaveRecognizableCategories(string kind, string expected) =>
        HardwareSensorCatalog.Build(new[] { Sensor("key", "device", "Device", kind, "Temperature", "Temperature") })[0].Name.ShouldBe(expected);

    [Theory]
    [InlineData("Fan", "Fan speed", "RPM")]
    [InlineData("Power", "Power", "W")]
    [InlineData("Clock", "Clock speed", "MHz")]
    [InlineData("Data", "Capacity & data", "GB")]
    [InlineData("SmallData", "Capacity & data", "MB")]
    [InlineData("Throughput", "Transfer speed", "B/s")]
    [InlineData("Voltage", "Voltage", "V")]
    [InlineData("Current", "Current", "A")]
    [InlineData("Control", "Control level", "%")]
    [InlineData("Level", "Level", "%")]
    [InlineData("Flow", "Flow rate", "L/h")]
    [InlineData("Energy", "Energy", "mWh")]
    [InlineData("Frequency", "Frequency", "Hz")]
    [InlineData("Humidity", "Humidity", "%")]
    [InlineData("TimeSpan", "Time", "s")]
    [InlineData("Factor", "Device statistics", "")]
    public void MetricCardsExplainWhatTheyMeasureWithoutDroppingUnits(string metric, string label, string unit)
    {
        var group = HardwareSensorCatalog.Build(new[] { Sensor("key", "device", "Device", "Cpu", metric, "Reading", unit) })[0].Devices[0].Metrics[0];
        group.Name.ShouldBe(label);
        group.Description.ShouldNotBeNullOrWhiteSpace();
        group.Readings[0].Unit.ShouldBe(unit);
        HardwareSensorCatalog.ReadingGuidance(group.Readings[0]).ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void DiscoveryMetadataRoundTripsAndOldSavedSensorsStillLoad()
    {
        var old = JsonConvert.DeserializeObject<HardwareSensor>("{\"Key\":\"old\",\"Name\":\"Device · Temp\",\"Unit\":\"°C\",\"Provider\":\"Hardware\"}")!;
        old.DeviceId.ShouldBe(""); old.Available.ShouldBeNull();
        var group = HardwareSensorCatalog.Build(new[] { old })[0].Devices[0].Metrics[0];
        group.Name.ShouldBe("Temperature"); group.Readings[0].ReadingName.ShouldBe("Temp");
        var current = Sensor("key", "device", "Device", "Cpu", "Temperature", "Package") with { Available = false };
        HardwareMonitoringStore.Copy(current).ShouldBe(current);
    }

    [Theory]
    [InlineData("windows/cpu/total", "Total usage", "Load", "Overall CPU")]
    [InlineData("windows/cpu/0/0", "Core 0", "Load", "logical processor")]
    [InlineData("windows/memory/load", "Memory", "Load", "physical memory")]
    [InlineData("gpu/hot", "GPU Hot Spot", "Temperature", "hot-spot")]
    [InlineData("cpu/core", "CPU Core #1", "Temperature", "this core")]
    [InlineData("cpu/avg", "Core Average", "Temperature", "average core")]
    [InlineData("cpu/max", "Core Max", "Temperature", "highest core")]
    public void ReadingHelpDistinguishesCommonSensorMeanings(string key, string reading, string metric, string expected) =>
        HardwareSensorCatalog.ReadingGuidance(Sensor(key, "device", "Device", "Cpu", metric, reading)).ShouldContain(expected);
}
