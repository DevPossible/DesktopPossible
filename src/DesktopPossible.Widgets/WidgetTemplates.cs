using System;
using System.IO;

namespace Desktop_Frames.Widgets;

public static class WidgetTemplates
{
    public static readonly string[] Names = { "Web address", "HTML / JavaScript", "Calculator", "Calendar", "Contact card", "Map" };
    public static WidgetSettings Create(string name)
    {
        if (name == "Web address") return new();
        if (name == "Map") return new() { Address = "https://www.openstreetmap.org", ZoomPercent = 80 };
        string file = name switch { "HTML / JavaScript" => "blank.html", "Calculator" => "calculator.html", "Calendar" => "calendar.html", "Contact card" => "contact.html", _ => throw new ArgumentException("Unknown widget starter.") };
        return new() { Source = WidgetSource.Html, Html = File.ReadAllText(Path.Combine(Path.GetDirectoryName(typeof(WidgetTemplates).Assembly.Location)!, "Templates", file)) };
    }
}
