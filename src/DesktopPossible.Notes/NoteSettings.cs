using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Notes;

public enum NoteColor { Butter, Rose, Mint, Sky, Lavender, Paper }
public sealed class NoteSettings
{
    public int Version { get; set; } = 1;
    public string Text { get; set; } = "";
    public NoteColor Color { get; set; } = NoteColor.Butter;
    public string Font { get; set; } = "Segoe UI";
    public int FontSize { get; set; } = 16;
    public bool Checklist { get; set; }
    public DateTimeOffset? Reminder { get; set; }
    public DateTimeOffset? DismissedReminder { get; set; }
    public void Validate()
    {
        if (Version != 1) throw new ArgumentException("This note uses an unsupported version.");
        if (Text == null || Text.Length > 100_000) throw new ArgumentException("Notes can contain up to 100,000 characters.");
        if (!Enum.IsDefined(Color)) throw new ArgumentException("Choose a note color.");
        if (FontSize is < 10 or > 48 || string.IsNullOrWhiteSpace(Font) || Font.Length > 100) throw new ArgumentException("Choose a font and size between 10 and 48.");
    }
    public bool IsDue(DateTimeOffset now) => Reminder is { } due && due <= now && DismissedReminder != Reminder;
    public static NoteSettings Read(JObject frame)
    {
        var note = frame["Note"]?.ToObject<NoteSettings>() ?? new(); note.Validate(); return note;
    }
    public void Apply(JObject frame, string title)
    {
        Validate(); if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 120) throw new ArgumentException("Name your note using 1–120 characters.");
        frame["Title"] = title.Trim(); frame["Note"] = JObject.FromObject(this); frame["FeatureId"] = "sticky-notes"; frame["ItemsType"] = "StickyNote";
    }
    public IEnumerable<(string Text, bool Done)> Lines() => Text.Replace("\r\n", "\n").Split('\n').Select(line =>
        (line.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase) || line.StartsWith("[ ] ", StringComparison.Ordinal) ? line[4..] : line,
         line.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase)));
    public void Check(int index, bool done)
    {
        var lines = Lines().ToArray(); if (index < 0 || index >= lines.Length) throw new ArgumentOutOfRangeException(nameof(index));
        Text = string.Join("\n", lines.Select((line, i) => (i == index ? done : line.Done) ? "[x] " + line.Text : "[ ] " + line.Text));
    }
    public static string Hex(NoteColor color) => color switch
    { NoteColor.Butter => "#FFF0AF", NoteColor.Rose => "#FADCE5", NoteColor.Mint => "#D8EFE1", NoteColor.Sky => "#DBECFA", NoteColor.Lavender => "#E9E0FA", _ => "#FAFAF5" };
}
