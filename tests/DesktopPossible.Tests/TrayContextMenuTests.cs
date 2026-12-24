using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Desktop_Frames;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class TrayContextMenuTests
{
    [Theory]
    [InlineData(-1, -1)]
    [InlineData(-1, -4)]
    [InlineData(-4, -1)]
    [InlineData(-4, -4)]
    [InlineData(-2, -2)]
    public Task ReusedMenuRemainsAnchoredAfterQueuedLayout(int creationContext, int showContext) => WidgetViewTests.OnSta(async () =>
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            var screens = Screen.AllScreens;
            foreach (var screen in screens)
            {
                var anchor = new Point(screen.Bounds.Right - 60, screen.Bounds.Bottom - 60);
                SetThreadDpiAwarenessContext(new IntPtr(creationContext));
                using var menu = new FixtureMenu(anchor);
                menu.Items.Add("Options"); menu.Items.Add("Exit");
                _ = menu.Handle;
                for (int opening = 0; opening < 2; opening++)
                {
                    SetThreadDpiAwarenessContext(new IntPtr(showContext));
                    menu.CursorAnchor = anchor;
                    typeof(ContextMenuStrip).GetMethod("ShowInTaskbar", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(menu, new object[] { anchor.X * 2 / 3, anchor.Y * 2 / 3 });
                    menu.CursorAnchor = new Point(anchor.X - 200, anchor.Y - 200); // cursor moves into the menu
                    menu.BeginInvoke(new Action(() => menu.Items.Add("A live menu update which changes its final width and height")));
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    SetThreadDpiAwarenessContext(new IntPtr(-4));
                    GetWindowRect(menu.Handle, out var rect).ShouldBeTrue();
                    Math.Abs(rect.Right - anchor.X).ShouldBeLessThanOrEqualTo(1);
                    Math.Abs(rect.Bottom - anchor.Y).ShouldBeLessThanOrEqualTo(1);
                    menu.AnchorReads.ShouldBe(opening + 1); // opening anchor must not follow the cursor
                    menu.Close();
                }
            }
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    });

    [Theory]
    [InlineData(-1)]
    [InlineData(-4)]
    public Task LaterMovesCannotDetachTheMenuAndSubmenusStillOpen(int context) => WidgetViewTests.OnSta(() =>
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            var screen = Screen.PrimaryScreen!.Bounds;
            var anchor = new Point(screen.Right - 60, screen.Bottom - 60);
            SetThreadDpiAwarenessContext(new IntPtr(context));
            using var menu = new FixtureMenu(anchor);
            var parent = new ToolStripMenuItem("Profiles"); parent.DropDownItems.Add("Personal"); parent.DropDownItems.Add("Work"); menu.Items.Add(parent);
            menu.Items.Add("Options");
            typeof(ContextMenuStrip).GetMethod("ShowInTaskbar", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(menu, new object[] { anchor.X * 2 / 3, anchor.Y * 2 / 3 });
            var beforeMove = GetThreadDpiAwarenessContext();
            menu.Location = new Point(anchor.X / 2, anchor.Y / 2);
            AreDpiAwarenessContextsEqual(beforeMove, GetThreadDpiAwarenessContext()).ShouldBeTrue();
            parent.ShowDropDown(); parent.DropDown.Visible.ShouldBeTrue();
            SetThreadDpiAwarenessContext(new IntPtr(-4));
            GetWindowRect(menu.Handle, out var root).ShouldBeTrue(); GetWindowRect(parent.DropDown.Handle, out var child).ShouldBeTrue();
            Math.Abs(root.Right - anchor.X).ShouldBeLessThanOrEqualTo(1); Math.Abs(root.Bottom - anchor.Y).ShouldBeLessThanOrEqualTo(1);
            // Native submenu can open left or right, but it must touch its parent.
            Math.Min(Math.Abs(child.Right - root.Left), Math.Abs(child.Left - root.Right)).ShouldBeLessThanOrEqualTo(12);
            parent.HideDropDown(); menu.PressEscape(); menu.Visible.ShouldBeFalse();
        }
        finally { SetThreadDpiAwarenessContext(previous); }
        return Task.CompletedTask;
    });

    [Fact]
    public Task CancelledOpeningDoesNotLeaveAStaleAnchorForTheNextOpen() => WidgetViewTests.OnSta(() =>
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            var screen = Screen.PrimaryScreen!.Bounds;
            using var menu = new FixtureMenu(new Point(screen.Left + 60, screen.Top + 60)); menu.Items.Add("Options");
            bool cancel = true; menu.Opening += (_, e) => e.Cancel = cancel;
            var show = typeof(ContextMenuStrip).GetMethod("ShowInTaskbar", BindingFlags.Instance | BindingFlags.NonPublic)!;
            show.Invoke(menu, new object[] { 0, 0 }); menu.Visible.ShouldBeFalse();
            cancel = false; var anchor = new Point(screen.Right - 60, screen.Bottom - 60); menu.CursorAnchor = anchor;
            show.Invoke(menu, new object[] { 0, 0 }); menu.Visible.ShouldBeTrue();
            GetWindowRect(menu.Handle, out var rect).ShouldBeTrue();
            Math.Abs(rect.Right - anchor.X).ShouldBeLessThanOrEqualTo(1); Math.Abs(rect.Bottom - anchor.Y).ShouldBeLessThanOrEqualTo(1);
            menu.AnchorReads.ShouldBe(2); menu.Close();
        }
        finally { SetThreadDpiAwarenessContext(previous); }
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(-4, false)]
    [InlineData(-1, true)]
    public Task LiveMenuChangesKeepFinalBoundsAtPhysicalAnchor(int context, bool virtualizedInput) => WidgetViewTests.OnSta(() =>
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            var screen = Screen.PrimaryScreen!.Bounds;
            var anchor = new Point(screen.Right - 60, screen.Bottom - 60);
            SetThreadDpiAwarenessContext(new IntPtr(context));
            using var menu = new FixtureMenu(anchor);
            menu.Items.Add("A wide menu item which disappears when the menu opens");
            for (int i = 0; i < 10; i++) menu.Items.Add("Placeholder");
            menu.Opening += (_, _) => { menu.Items.Clear(); menu.Items.Add("Options"); menu.Items.Add("Exit"); };
            // The framework computes a location before Opening updates the contents.
            typeof(ContextMenuStrip).GetMethod("ShowInTaskbar", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(menu, new object[] { virtualizedInput ? anchor.X * 2 / 3 : anchor.X,
                    virtualizedInput ? anchor.Y * 2 / 3 : anchor.Y });
            try
            {
                SetThreadDpiAwarenessContext(new IntPtr(-4));
                GetWindowRect(menu.Handle, out var rect).ShouldBeTrue();
                // Windows rounds an unaware HWND's native bounds at fractional DPI.
                Math.Abs(rect.Right - anchor.X).ShouldBeLessThanOrEqualTo(1);
                Math.Abs(rect.Bottom - anchor.Y).ShouldBeLessThanOrEqualTo(1);
            }
            finally { menu.Close(); }
        }
        finally { SetThreadDpiAwarenessContext(previous); }
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(1900, 1060, 0, 0, 1920, 1080, 1600, 660)]
    [InlineData(20, 20, 0, 0, 1920, 1080, 20, 20)]
    [InlineData(-20, 1060, -1920, 0, 1920, 1080, -320, 660)]
    [InlineData(-1900, 20, -1920, 0, 1920, 1080, -1900, 20)]
    [InlineData(1900, -20, 0, -1080, 1920, 1080, 1600, -420)]
    [InlineData(200, 200, 0, 0, 200, 200, 0, 0)]
    public void PlacementStaysOnTheTrayMonitor(int x, int y, int left, int top, int width, int height, int expectedX, int expectedY) =>
        TrayContextMenu.CalculateLocation(new Point(x, y), new Size(300, 400), new Rectangle(left, top, width, height))
            .ShouldBe(new Point(expectedX, expectedY));

    private sealed class FixtureMenu(Point anchor) : TrayContextMenu
    {
        public Point CursorAnchor = anchor;
        public int AnchorReads { get; private set; }
        protected override Point ReadAnchor() { AnchorReads++; return CursorAnchor; }
        public void PressEscape() => ProcessDialogKey(Keys.Escape);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] private static extern bool AreDpiAwarenessContextsEqual(IntPtr first, IntPtr second);
}
