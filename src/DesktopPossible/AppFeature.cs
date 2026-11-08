using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Desktop_Frames;

/// <summary>Host API v1. Implementations are loaded only after enable; they remain resident until exit.</summary>
public interface IAppFeature
{
    void Start();
    void Stop();
    FrameworkElement CreateOptionsPage();
    void NavigateOptions(FrameworkElement page, string? section);
    object CreateFrame(string frameType);
    void EditFrame(object frame);
    void CreateFrameContent(object frame, DockPanel parent);
    int RunCommand(string[] arguments);
}

public sealed class FeatureFrameType
{
    public string Type { get; set; } = "";
    public string CreateLabel { get; set; } = "";
    public string EditLabel { get; set; } = "Configure feature…";
}

public sealed class FeatureManifest
{
    public int ApiVersion { get; set; } = 1;
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Assembly { get; set; } = "";
    public string EntryPoint { get; set; } = "";
    public List<FeatureFrameType> FrameTypes { get; set; } = new();
    public List<string> Commands { get; set; } = new();
    public List<string> ExistingDataFiles { get; set; } = new();
}
