using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Notes;

public sealed class NotesPage : FeatureOptionsPage
{
    private readonly WrapPanel _cards = new();
    private readonly TextBox _search;
    public NotesPage()
    {
        var page = FeatureUi.Page("Sticky Notes", "A place for thoughts, checklists and reminders. Notes belong to the current desktop profile."); Content = page;
        var actions = new WrapPanel(); page.Children.Add(actions); FeatureUi.Button(actions, "+ New note", () => { NoteFrames.Edit(new JObject()); Refresh(); }, true);
        _search = FeatureUi.Field(page, "Find a note", "", "Search titles and note contents."); _search.TextChanged += (_, _) => Refresh();
        page.Children.Add(_cards); Loaded += (_, _) => { NoteFrames.Changed -= Refresh; NoteFrames.Changed += Refresh; Refresh(); };
        Unloaded += (_, _) => NoteFrames.Changed -= Refresh;
    }
    public void Refresh()
    {
        _cards.Children.Clear();
        foreach (var frame in NoteFrames.Frames())
        {
            NoteSettings note; try { note = NoteSettings.Read(frame); } catch { _cards.Children.Add(FeatureUi.Text("A saved note could not be read; its data is preserved.")); continue; }
            string title = (string?)frame["Title"] ?? "Note";
            if (!(title + " " + note.Text).Contains(_search.Text, StringComparison.OrdinalIgnoreCase)) continue;
            var body = new StackPanel(); body.Children.Add(new TextBlock { Text = note.Text.Length > 180 ? note.Text[..180] + "…" : note.Text, TextWrapping = TextWrapping.Wrap, Height = 95, Foreground = FeatureUi.Ink });
            var buttons = new WrapPanel(); body.Children.Add(buttons);
            FeatureUi.Button(buttons, "Edit", () => NoteFrames.Edit(frame));
            FeatureUi.Button(buttons, "Delete", () =>
            {
                if (MessageBox.Show("Delete this note? A deleted-frame backup will be kept.", "Delete note", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                BackupManager.BackupDeletedFrame(frame); Framemanager.DetachFrame((string)frame["Id"]!); Refresh();
            });
            var card = FeatureUi.Card(title, note.Checklist ? "CHECKLIST" : "NOTE", body); card.Width = 280; card.Margin = new Thickness(0, 8, 12, 8);
            card.Background = (Brush)new BrushConverter().ConvertFromString(NoteSettings.Hex(note.Color))!; _cards.Children.Add(card);
        }
        if (_cards.Children.Count == 0) _cards.Children.Add(FeatureUi.Card("Room for your next idea", "Create a note or try another search.", FeatureUi.Text("Use a checklist for tasks, or a reminder for something you want to revisit.")));
    }
}

public sealed class NoteEditor : DockPanel
{
    public Action Close { get; set; } = () => { };
    public NoteEditor(JObject frame, string profile)
    {
        Margin = new Thickness(22); var note = NoteSettings.Read(frame);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); Children.Add(footer);
        var status = FeatureUi.Text("Changes are saved only when you choose Save note.", 13, FeatureUi.Muted); footer.Children.Add(status);
        var buttons = new WrapPanel(); footer.Children.Add(buttons);
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); Children.Add(grid);
        var writing = new StackPanel { Margin = new Thickness(0, 0, 22, 0) }; grid.Children.Add(new ScrollViewer { Content = writing, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        writing.Children.Add(FeatureUi.Text("Your note", 25)); var title = FeatureUi.Field(writing, "Title", (string?)frame["Title"] ?? "New note");
        var text = FeatureUi.Field(writing, "Contents", note.Text, "For checklists, put one item on each line. Completed items use [x].", true); text.Height = 280;
        var settings = new StackPanel(); var scroll = new ScrollViewer { Content = settings, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetColumn(scroll, 1); grid.Children.Add(scroll);
        settings.Children.Add(FeatureUi.Text("Appearance", 20));
        var color = FeatureUi.Choice(settings, "Paper color", Enum.GetValues<NoteColor>(), note.Color);
        var preview = new Border { Height = 65, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 16), Child = FeatureUi.Text("A little space to think", 16) };
        void Preview() => preview.Background = (Brush)new BrushConverter().ConvertFromString(NoteSettings.Hex((NoteColor)color.SelectedItem))!;
        color.SelectionChanged += (_, _) => Preview(); Preview(); settings.Children.Add(preview);
        var font = FeatureUi.Choice(settings, "Typeface", Fonts.SystemFontFamilies.Select(f => f.Source).Order().ToArray(), note.Font);
        var size = FeatureUi.Choice(settings, "Text size", new[] { 10, 12, 14, 16, 18, 20, 24, 28, 32, 40, 48 }, note.FontSize);
        var checklist = FeatureUi.Toggle(settings, "Show as checklist", note.Checklist);
        settings.Children.Add(FeatureUi.Text("Reminder", 20)); var date = new DatePicker { SelectedDate = note.Reminder?.LocalDateTime.Date, Margin = new Thickness(0, 0, 0, 10) }; settings.Children.Add(date);
        var time = FeatureUi.Field(settings, "Time (24-hour)", note.Reminder?.LocalDateTime.ToString("HH:mm") ?? "09:00", "Leave the date empty for no reminder. Reminders run while this profile is open.");
        FeatureUi.Button(buttons, "Save note", () => FeatureUi.Run(status, () =>
        {
            DateTimeOffset? reminder = null;
            if (date.SelectedDate is { } day)
            {
                if (!TimeSpan.TryParseExact(time.Text, "hh\\:mm", CultureInfo.InvariantCulture, out var clock)) throw new ArgumentException("Enter a reminder time such as 09:30.");
                reminder = new DateTimeOffset(DateTime.SpecifyKind(day + clock, DateTimeKind.Local));
            }
            var changed = new NoteSettings
            {
                Text = text.Text,
                Color = (NoteColor)color.SelectedItem,
                Font = (string?)font.SelectedItem ?? note.Font,
                FontSize = (int?)size.SelectedItem ?? note.FontSize,
                Checklist = checklist.IsChecked == true,
                Reminder = reminder,
                DismissedReminder = reminder == note.Reminder ? note.DismissedReminder : null
            };
            NoteFrames.Save(frame, changed, title.Text, profile); Close();
        }), true);
        FeatureUi.Button(buttons, "Cancel", () => Close());
    }
}
