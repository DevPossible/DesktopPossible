using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

public sealed class MonitoringPlugin : IAppFeature
{
    public void Start() => HardwareMonitoringManager.Start();
    public void Stop() => HardwareMonitoringManager.Stop();
    public FrameworkElement CreateOptionsPage() => HardwareMonitoringFormManager.CreateSetupContent();
    public void NavigateOptions(FrameworkElement page, string? section)
    {
        if (section == "advanced" && page is HardwareMonitoringSetupControl monitoring) monitoring.ShowAdvanced();
    }
    public object CreateFrame(string frameType)
    {
        JObject frame = MonitoringFrameManager.CreateNew();
        frame["FeatureId"] = "monitoring";
        FrameDataManager.SaveFrameData();
        return frame;
    }
    public void EditFrame(object frame) => MonitoringFrameManager.Edit(frame);
    public void CreateFrameContent(object frame, DockPanel parent) => MonitoringFrameManager.CreateContent(frame, parent);
    public int RunCommand(string[] arguments)
    {
        if (arguments.Length == 3 && arguments[0] == SensorElevationTask.SetupArgument)
            return SensorElevationTask.ConfigureElevated(arguments[1], arguments[2]);
        if (arguments.Length != 3 || arguments[0] != HardwareSensorHost.Argument || !int.TryParse(arguments[2], out int parentId)) return 1;
        try { Task.Run(() => HardwareSensorHost.RunAsync(arguments[1], parentId)).GetAwaiter().GetResult(); return 0; }
        catch { return 1; }
    }
}
