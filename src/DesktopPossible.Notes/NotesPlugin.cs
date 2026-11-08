using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Notes;

public sealed class NotesPlugin : OptionsFeature
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    public override void Start() { _timer.Tick += Reminders; _timer.Start(); }
    public override void Stop() { _timer.Stop(); _timer.Tick -= Reminders; }
    public override FrameworkElement CreateOptionsPage() => new NotesPage();
    public override object CreateFrame(string frameType) => frameType == "StickyNote" ? new JObject() : base.CreateFrame(frameType);
    public override void EditFrame(object frame) => NoteFrames.Edit(NoteFrames.Record(frame));
    public override void CreateFrameContent(object frame, DockPanel parent) => parent.Children.Add(new NoteView(NoteFrames.Record(frame)));
    private void Reminders(object? sender, EventArgs e)
    {
        foreach (var frame in NoteFrames.Frames())
        {
            try
            {
                var note = NoteSettings.Read(frame); if (!note.IsDue(DateTimeOffset.Now)) continue;
                note.DismissedReminder = note.Reminder; frame["Note"] = JObject.FromObject(note); FrameDataManager.SaveFrameData();
                var panel = FeatureUi.Page((string?)frame["Title"] ?? "Note reminder", "A reminder from your current desktop profile.");
                panel.Children.Add(FeatureUi.Text(note.Text)); var actions = new WrapPanel(); panel.Children.Add(actions);
                var window = FeatureUi.Dialog("Sticky note reminder", new ScrollViewer { Content = panel }, 520, 420);
                FeatureUi.Button(actions, "Open note", () => { window.Close(); NoteFrames.Edit(frame); }, true);
                FeatureUi.Button(actions, "Dismiss", window.Close); window.Show();
            }
            catch { /* Preserve unreadable notes; their cards show repair guidance. */ }
        }
    }
}

public static class NoteFrames
{
    public static event Action? Changed;
    public static JObject Record(object frame) => frame as JObject ?? JObject.FromObject(frame);
    public static JObject[] Frames() => FrameDataManager.FrameData?.Select(f => Record((object)f)).Where(f => (string?)f["ItemsType"] == "StickyNote").ToArray() ?? Array.Empty<JObject>();
    public static void Save(JObject original, NoteSettings note, string title, string profile)
    {
        if (profile != ProfileManager.CurrentProfileName) throw new InvalidOperationException("The profile changed. Reopen the note in its original profile.");
        note.Validate(); var draft = new JObject(); note.Apply(draft, title);
        string? id = (string?)original["Id"];
        if (id == null)
        {
            object created = FrameDataManager.CreateNewFrame("Sticky Note", "StickyNote", 100, 100); var frame = Record(created);
            note.Apply(frame, title); frame["Width"] = 320; frame["Height"] = 300; frame["UnrolledHeight"] = 300;
            FrameDataManager.FrameData[FrameDataManager.FrameData.IndexOf(created)] = frame; FrameDataManager.SaveFrameData();
            Framemanager.CreateFrame(frame, Framemanager.GetOrCreateTargetChecker());
        }
        else
        {
            var live = Frames().SingleOrDefault(f => (string?)f["Id"] == id) ?? throw new InvalidOperationException("This note no longer exists.");
            note.Apply(live, title); FrameDataManager.SaveFrameData(); Framemanager.RefreshFrameTitle(id);
        }
        Changed?.Invoke();
    }
    public static void Edit(JObject frame)
    {
        try
        {
            var editor = new NoteEditor(frame, ProfileManager.CurrentProfileName); var window = FeatureUi.Dialog("Edit sticky note", editor, 900, 740);
            editor.Close = window.Close; window.ShowDialog();
        }
        catch { MessageBox.Show("This note's settings could not be read. Its saved contents have been preserved.", "Sticky Notes"); }
    }
}

public sealed class NoteView : Border
{
    private readonly string _id;
    private readonly string _profile = ProfileManager.CurrentProfileName;
    private readonly JObject _initial;
    public NoteView(JObject frame)
    {
        _id = (string?)frame["Id"] ?? ""; _initial = frame; Padding = new Thickness(14);
        Loaded += (_, _) => { NoteFrames.Changed -= Refresh; NoteFrames.Changed += Refresh; Refresh(); };
        Unloaded += (_, _) => NoteFrames.Changed -= Refresh; Refresh();
    }
    private void Refresh()
    {
        try
        {
            var frame = _profile == ProfileManager.CurrentProfileName ? NoteFrames.Frames().FirstOrDefault(f => (string?)f["Id"] == _id) ?? _initial : _initial;
            var note = NoteSettings.Read(frame); Background = (Brush)new BrushConverter().ConvertFromString(NoteSettings.Hex(note.Color))!;
            var dock = new DockPanel(); var actions = new WrapPanel(); DockPanel.SetDock(actions, Dock.Bottom); dock.Children.Add(actions);
            FeatureUi.Button(actions, "Edit note…", () => NoteFrames.Edit(frame));
            var body = new StackPanel();
            if (note.Checklist)
            {
                int index = 0;
                foreach (var line in note.Lines())
                {
                    int row = index++; var box = new CheckBox { Content = new TextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap, FontSize = note.FontSize, FontFamily = new FontFamily(note.Font) }, IsChecked = line.Done, Margin = new Thickness(0, 5, 0, 5) };
                    box.Click += (_, _) => { try { note.Check(row, box.IsChecked == true); NoteFrames.Save(frame, note, (string?)frame["Title"] ?? "Note", _profile); } catch { Refresh(); } }; body.Children.Add(box);
                }
            }
            else body.Children.Add(new TextBlock { Text = note.Text, FontSize = note.FontSize, FontFamily = new FontFamily(note.Font), TextWrapping = TextWrapping.Wrap, Foreground = FeatureUi.Ink });
            dock.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); Child = dock;
        }
        catch { Child = FeatureUi.Text("This note needs repair. Its saved contents have been preserved."); }
    }
}
