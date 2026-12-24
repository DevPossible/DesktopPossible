using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Desktop_Frames;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class FrameTitleBarTests
{
    [Theory]
    [InlineData("Data", FrameTitleBarMode.Show)] [InlineData("Portal", FrameTitleBarMode.Show)]
    [InlineData("Image", FrameTitleBarMode.Show)] [InlineData("Monitoring", FrameTitleBarMode.Show)]
    [InlineData("Text", FrameTitleBarMode.Hide)]
    public void LegacyAndInvalidSettingsPreserveEachFrameTypesAppearance(string type, FrameTitleBarMode expected)
    {
        var frame = new JObject { ["ItemsType"] = type };
        FrameTitleBar.GetMode(frame).ShouldBe(expected);
        frame[FrameTitleBar.Property] = "999"; FrameTitleBar.GetMode(frame).ShouldBe(expected);
        frame[FrameTitleBar.Property] = "Unknown"; FrameTitleBar.GetMode(frame).ShouldBe(expected);
        FrameTitleBar.GetMode(new Dictionary<string, object> { ["ItemsType"] = type }).ShouldBe(expected);
    }

    [Theory]
    [InlineData(FrameTitleBarMode.Show)] [InlineData(FrameTitleBarMode.ShowOnHover)] [InlineData(FrameTitleBarMode.Hide)]
    public void PersistedModeOverridesTypeDefaults(FrameTitleBarMode mode)
    {
        foreach (string type in new[] { "Data", "Portal", "Image", "Monitoring", "Text" })
        {
            var frame = new JObject { ["ItemsType"] = type, [FrameTitleBar.Property] = mode.ToString() };
            FrameTitleBar.GetMode(JObject.Parse(frame.ToString())).ShouldBe(mode);
            FrameTitleBar.GetMode(new Dictionary<string, object> { ["ItemsType"] = type, [FrameTitleBar.Property] = mode.ToString() }).ShouldBe(mode);
        }
        FrameTitleBar.GetMode(null).ShouldBe(FrameTitleBarMode.Show);
        FrameTitleBar.Label(mode).ShouldBe(mode == FrameTitleBarMode.ShowOnHover ? "Show on hover" : mode.ToString());
    }

    [Theory]
    [InlineData(FrameTitleBarMode.Show, 32)] [InlineData(FrameTitleBarMode.ShowOnHover, 0)] [InlineData(FrameTitleBarMode.Hide, 0)]
    public Task ModesReserveOnlyTheExpectedHeaderSpaceAndNeverChangeBorders(FrameTitleBarMode mode, double offset) => OnSta(() =>
    {
        var title = new Border { Height = 32, Background = Brushes.Gray };
        var content = new Border { Background = Brushes.Blue };
        var dock = new DockPanel(); DockPanel.SetDock(title, Dock.Top); dock.Children.Add(title); dock.Children.Add(content);
        var border = new Border { BorderThickness = new Thickness(3), BorderBrush = Brushes.Red, Child = dock };
        var window = new Window { Width = 200, Height = 140, Content = border };
        try
        {
            FrameTitleBar.Attach(window, title, mode);
            void Layout() { border.Measure(new Size(200, 140)); border.Arrange(new Rect(0, 0, 200, 140)); border.UpdateLayout(); }
            Layout();
            content.TranslatePoint(new Point(), dock).Y.ShouldBe(offset);
            var before = content.RenderSize;
            window.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent }); Layout();
            content.RenderSize.ShouldBe(before); content.TranslatePoint(new Point(), dock).Y.ShouldBe(offset);
            title.Opacity.ShouldBe(mode == FrameTitleBarMode.Hide ? 0 : 1);
            window.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
            title.Opacity.ShouldBe(mode == FrameTitleBarMode.Show ? 1 : 0);
            title.IsHitTestVisible.ShouldBe(mode == FrameTitleBarMode.Show);
            border.BorderThickness.ShouldBe(new Thickness(3)); border.BorderBrush.ShouldBeSameAs(Brushes.Red);
            FrameTitleBar.SetMode(window, FrameTitleBarMode.Hide); border.BorderThickness = new Thickness(0); Layout();
            title.Visibility.ShouldBe(Visibility.Collapsed); content.RenderSize.ShouldBe(new Size(200, 140));
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task HoverHeaderRemainsUsableWhileItsContextMenuIsOpenAndModeChangesApplyLive() => OnSta(() =>
    {
        var title = new Border { Height = 32 };
        var menu = new ContextMenu(); var window = new Window { Width = 200, ContextMenu = menu, Content = title };
        try
        {
            FrameTitleBar.Attach(window, title, FrameTitleBarMode.ShowOnHover);
            menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            window.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
            title.Opacity.ShouldBe(1);
            menu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent)); title.Opacity.ShouldBe(0);
            FrameTitleBar.SetMode(window, FrameTitleBarMode.Show); title.Opacity.ShouldBe(1); title.Margin.Bottom.ShouldBe(0);
            FrameTitleBar.SetMode(window, FrameTitleBarMode.Hide); title.Visibility.ShouldBe(Visibility.Collapsed);
            FrameTitleBar.Attach(window, title, FrameTitleBarMode.ShowOnHover); title.Margin.Bottom.ShouldBe(-32);
            FrameTitleBar.Attach(window, title, FrameTitleBarMode.ShowOnHover); title.Margin.Bottom.ShouldBe(-32);
            Should.Throw<ArgumentOutOfRangeException>(() => FrameTitleBar.SetMode(window, (FrameTitleBarMode)99));
            Should.Throw<ArgumentOutOfRangeException>(() => FrameTitleBar.Attach(window, title, (FrameTitleBarMode)99));
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(FrameTitleBarMode.Show)] [InlineData(FrameTitleBarMode.ShowOnHover)] [InlineData(FrameTitleBarMode.Hide)]
    public Task RolledUpFrameShowsItsTitleInsteadOfCutOffContent(FrameTitleBarMode mode) => OnSta(() =>
    {
        var title = new Border { Height = 28 }; var content = new Border();
        var dock = new DockPanel(); DockPanel.SetDock(title, Dock.Top); dock.Children.Add(title); dock.Children.Add(content);
        var window = new Window { Width = 200, Content = dock };
        void Layout(double height) { dock.Measure(new Size(200, height)); dock.Arrange(new Rect(0, 0, 200, height)); dock.UpdateLayout(); }
        void ShouldShowOnlyTheTitle()
        {
            Layout(28);
            title.Visibility.ShouldBe(Visibility.Visible); title.Opacity.ShouldBe(1); title.IsHitTestVisible.ShouldBeTrue();
            content.RenderSize.Height.ShouldBe(0);
        }
        try
        {
            FrameTitleBar.Attach(window, title, mode);
            FrameTitleBar.SetRolled(window, true); ShouldShowOnlyTheTitle();
            FrameTitleBar.SetMode(window, FrameTitleBarMode.Show); FrameTitleBar.SetMode(window, mode); ShouldShowOnlyTheTitle();
            FrameTitleBar.SetRolled(window, false); Layout(140);
            title.Visibility.ShouldBe(mode == FrameTitleBarMode.Hide ? Visibility.Collapsed : Visibility.Visible);
            title.Opacity.ShouldBe(mode == FrameTitleBarMode.Show ? 1 : 0);
            content.RenderSize.Height.ShouldBe(mode == FrameTitleBarMode.Show ? 112 : 140);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(false, 0)] [InlineData(true, 0)] [InlineData(false, 3)] [InlineData(true, 3)]
    public Task TextFrameEditModeHonorsConfiguredBorderAndTitle(bool editing, int thickness) => OnSta(() =>
    {
        var title = new Grid { Height = 32 }; var dock = new DockPanel(); DockPanel.SetDock(title, Dock.Top); dock.Children.Add(title);
        var border = new Border { Child = dock }; var window = new NonActivatingWindow { Content = border, Width = 240 };
        var frame = new JObject { ["Id"] = "test", ["ItemsType"] = "Text", [FrameTitleBar.Property] = "Show", ["FrameBorderThickness"] = thickness, ["FrameBorderColor"] = "Red" };
        try
        {
            FrameTitleBar.Attach(window, title, FrameTitleBarMode.Hide);
            TextFramemanager.ApplyEditMode(window, frame, editing);
            title.Visibility.ShouldBe(Visibility.Visible); title.Opacity.ShouldBe(1);
            border.BorderThickness.ShouldBe(new Thickness(thickness));
            ((SolidColorBrush)border.BorderBrush).Color.ShouldBe(Utility.GetColorFromName("Red"));
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData("Data", 0)] [InlineData("Portal", 0)] [InlineData("Image", 0)]
    [InlineData("Monitoring", 0)] [InlineData("Text", 2)]
    public Task EveryFrameCustomizeDialogExposesThreeTitleModes(string type, int initial) => OnSta(() =>
    {
        var frame = new JObject { ["Id"] = "mode-test", ["ItemsType"] = type, ["Title"] = "Test" };
        var dialog = new CustomizeFrameFormManager(frame);
        try
        {
            var modes = Find<ComboBox>(dialog).Single(c => c.Name == "TitleBarMode");
            modes.Items.Cast<string>().ShouldBe(new[] { "Show", "Show on hover", "Hide" });
            modes.SelectedIndex.ShouldBe(initial); modes.SelectedIndex = 1;
            frame[FrameTitleBar.Property].ShouldBeNull(); // Cancel must not apply a preview.
        }
        finally { dialog.Close(); }
    });

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T item) yield return item;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var match in Find<T>(child)) yield return match;
    }
    private static async Task OnSta(Action test)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { test(); done.SetResult(); } catch (Exception ex) { done.SetException(ex); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); await done.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
