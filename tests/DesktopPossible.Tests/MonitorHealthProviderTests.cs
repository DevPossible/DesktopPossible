using System;
using System.Reflection;
using Desktop_Frames;
using LibreHardwareMonitor.Hardware;
using NSubstitute;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class MonitorHealthProviderTests
{
    private static ISensor Sensor(string name, params float[] limits)
    {
        var sensor = Substitute.For<ISensor>(); sensor.Name.Returns(name); sensor.SensorType.Returns(SensorType.Temperature);
        var parameters = Array.ConvertAll(limits, value => { var parameter = Substitute.For<IParameter>(); parameter.Name.Returns("TjMax [°C]"); parameter.Value.Returns(value); return parameter; });
        sensor.Parameters.Returns(parameters); sensor.Min.Returns(30); sensor.Max.Returns(70);
        return sensor;
    }
    private static double? Limit(ISensor sensor, params ISensor[] siblings)
    {
        var hardware = Substitute.For<IHardware>(); hardware.Sensors.Returns(siblings);
        return (double?)typeof(HardwareSensor).Assembly.GetType("Desktop_Frames.HardwareSensorHost")!
            .GetMethod("TemperatureLimit", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { hardware, sensor });
    }
    [Fact]
    public void ProviderMetadataUsesTjMaxAndNeverObservedExtrema()
    {
        Limit(Sensor("CPU Package", 100)).ShouldBe(100);
        Limit(Sensor("GPU Core")).ShouldBeNull();
        Limit(Sensor("Core #1 Distance to TjMax", 100)).ShouldBeNull();
        Limit(Sensor("Core Max"), Sensor("Core #1", 100), Sensor("Core #2", 95)).ShouldBe(95);
        Limit(Sensor("Core Average"), Sensor("Core #1", 100)).ShouldBe(100);
        Limit(Sensor("CPU Package", float.NaN, 0, 200)).ShouldBeNull();
        var load = Sensor("CPU Load", 100); load.SensorType.Returns(SensorType.Load);
        Limit(load).ShouldBeNull();
    }
}
