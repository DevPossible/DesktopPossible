using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Widgets;

public static class WidgetFrameManager
{
    private static readonly HashSet<WidgetView> Views = new();
    internal static void Register(WidgetView view) => Views.Add(view);
    internal static void Unregister(WidgetView view) => Views.Remove(view);
    public static void Stop() { foreach (var view in Views.ToArray()) view.Dispose(); Views.Clear(); }
    public static bool IsWidget(object frame) => (string?)Record(frame)["ItemsType"] == "WebWidget";
    private static JObject Record(object frame) => frame as JObject ?? JObject.FromObject(frame);
    public static JObject[] Frames() => FrameDataManager.FrameData.Where(f => IsWidget((object)f)).Select(f => Record((object)f)).ToArray();
    public static JObject Create(WidgetSettings? settings = null, string title = "Web Widget")
    {
        object created = FrameDataManager.CreateNewFrame("Web Widget", "WebWidget", 80, 80);
        var frame = Record(created); frame["Title"] = title; frame["FeatureId"] = "widgets";
        frame["Width"] = 480; frame["Height"] = 400; frame["UnrolledHeight"] = 400;
        frame["Widget"] = JObject.FromObject(settings ?? new WidgetSettings());
        int index = FrameDataManager.FrameData.IndexOf(created); FrameDataManager.FrameData[index] = frame;
        FrameDataManager.SaveFrameData(); Framemanager.CreateFrame(frame, Framemanager.GetOrCreateTargetChecker());
        return frame;
    }
    public static void CreateContent(object frame, DockPanel parent)
    {
        var record = Record(frame);
        WidgetSettings settings;
        try { settings = WidgetSettings.Read(record); }
        catch { parent.Children.Add(new TextBlock { Text = "This widget's settings could not be read. Use Configure widget to repair them.", TextWrapping = TextWrapping.Wrap }); return; }
        parent.Children.Add(new WidgetView((string?)record["Id"] ?? "", ProfileManager.CurrentProfileDir, settings, () => Edit(record)));
    }
    public static void Edit(object frame)
    {
        var original = Record(frame); string profile = ProfileManager.CurrentProfileName;
        string id = (string?)original["Id"] ?? "";
        var window = new Window { Title = "Choose and configure widget", Width = 860, Height = 720, MinWidth = 700, MinHeight = 570,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = System.Windows.Media.Brushes.White };
        var editor = new WidgetEditor(original, (name, settings) =>
        {
            if (ProfileManager.CurrentProfileName != profile) throw new InvalidOperationException("The profile changed. Reopen this widget from its profile.");
            if (string.IsNullOrEmpty(id)) { Create(settings, name); window.Close(); return; }
            var live = Frames().SingleOrDefault(f => (string?)f["Id"] == id) ?? throw new InvalidOperationException("This widget no longer exists.");
            settings.Apply(live, name); FrameDataManager.SaveFrameData(); Framemanager.RefreshFrameTitle(id);
            foreach (var view in Views.Where(v => v.FrameId == id).ToArray()) view.Apply(settings);
            window.Close();
        }, () => window.Close());
        window.Content = editor; window.Closed += (_, _) => editor.Dispose(); window.ShowDialog();
    }
    public static void Reload(string id) { foreach (var view in Views.Where(v => v.FrameId == id).ToArray()) view.Reload(); }
}
