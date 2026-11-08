using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Desktop_Frames;

/// <summary>A tray menu anchored after its live content has finished sizing.</summary>
public class TrayContextMenu : ContextMenuStrip
{
    private Point _anchor;

    protected virtual Point ReadAnchor() => GetPhysicalCursorPos(out var point) ? point : Cursor.Position;

    protected override void OnOpening(CancelEventArgs e)
    {
        _anchor = ReadAnchor();
        base.OnOpening(e);
    }

    protected override void OnOpened(EventArgs e)
    {
        // NotifyIcon calculates placement before Opening handlers update menu contents.
        // WPF/Forms can also enter this callback under different DPI contexts. Measure
        // the finished native window and place it using physical pixels throughout.
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4)); // PerMonitorAwareV2
        try
        {
            var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetWindowRect(Handle, out var rect) &&
                GetMonitorInfo(MonitorFromPoint(_anchor, 2), ref monitor))
            {
                var location = CalculateLocation(_anchor,
                    new Size(rect.Right - rect.Left, rect.Bottom - rect.Top), monitor.Bounds.ToRectangle());
                SetWindowPos(Handle, IntPtr.Zero, location.X, location.Y, 0, 0,
                    0x0001 | 0x0004 | 0x0010); // keep size, Z-order and normal menu activation
            }
        }
        finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
        base.OnOpened(e);
    }

    public static Point CalculateLocation(Point anchor, Size size, Rectangle screen)
    {
        int x = anchor.X - size.Width;
        int y = anchor.Y - size.Height;
        if (x < screen.Left) x = anchor.X;
        if (y < screen.Top) y = anchor.Y;
        return new Point(Math.Clamp(x, screen.Left, Math.Max(screen.Left, screen.Right - size.Width)),
            Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - size.Height)));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
        public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Bounds, WorkArea; public uint Flags; }
    [DllImport("user32.dll")] private static extern bool GetPhysicalCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
