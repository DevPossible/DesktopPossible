using System;
using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames.Widgets;

public sealed class WidgetsPlugin : IAppFeature
{
    public void Start() { }
    public void Stop() => WidgetFrameManager.Stop();
    public FrameworkElement CreateOptionsPage() => new WidgetOptionsControl();
    public void NavigateOptions(FrameworkElement page, string? section) { }
    public object CreateFrame(string frameType)
    {
        if (frameType != "WebWidget") throw new ArgumentException("Unsupported widget frame type.");
        return new Newtonsoft.Json.Linq.JObject(); // creation is committed only after the chooser is saved
    }
    public void EditFrame(object frame) => WidgetFrameManager.Edit(frame);
    public void CreateFrameContent(object frame, DockPanel parent) => WidgetFrameManager.CreateContent(frame, parent);
    public int RunCommand(string[] arguments) => 1;
}
