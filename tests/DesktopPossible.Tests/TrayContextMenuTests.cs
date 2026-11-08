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
        protected override Point ReadAnchor() => anchor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
}
