using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Desktop_Frames.Capture;

public sealed record CaptureWindow(IntPtr Handle, string Title) { public override string ToString() => Title; }
public static class CaptureService
{
    public static Int32Rect CropBounds(double x1, double y1, double x2, double y2, double width, double height, int pixelsWide, int pixelsHigh)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0 || pixelsWide <= 0 || pixelsHigh <= 0 ||
            !double.IsFinite(x1) || !double.IsFinite(x2) || !double.IsFinite(y1) || !double.IsFinite(y2)) throw new ArgumentException("Invalid capture dimensions.");
        int left = (int)Math.Floor(Math.Clamp(Math.Min(x1, x2) / width, 0, 1) * pixelsWide);
        int top = (int)Math.Floor(Math.Clamp(Math.Min(y1, y2) / height, 0, 1) * pixelsHigh);
        int right = (int)Math.Ceiling(Math.Clamp(Math.Max(x1, x2) / width, 0, 1) * pixelsWide);
        int bottom = (int)Math.Ceiling(Math.Clamp(Math.Max(y1, y2) / height, 0, 1) * pixelsHigh);
        if (right - left < 2 || bottom - top < 2) throw new ArgumentException("Drag an area at least two pixels wide and high.");
        return new Int32Rect(left, top, right - left, bottom - top);
    }
    public static BitmapSource Screen(Rectangle rectangle)
    {
        ValidateSize(rectangle.Width, rectangle.Height);
        using var bitmap = new Bitmap(rectangle.Width, rectangle.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(rectangle.Location, System.Drawing.Point.Empty, rectangle.Size, CopyPixelOperation.SourceCopy);
        return ToSource(bitmap);
    }
    public static BitmapSource Window(IntPtr handle)
    {
        if (!IsWindowVisible(handle) || IsIconic(handle) || !GetWindowRect(handle, out var rect)) throw new InvalidOperationException("That window is no longer visible. Refresh the window list.");
        ValidateSize(rect.Right - rect.Left, rect.Bottom - rect.Top);
        using var bitmap = new Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            IntPtr dc = graphics.GetHdc();
            try { if (!PrintWindow(handle, dc, 2)) throw new InvalidOperationException("This application does not support window capture. Use Region instead."); }
            finally { graphics.ReleaseHdc(dc); }
        }
        return ToSource(bitmap);
    }
    public static CaptureWindow[] Windows()
    {
        var result = new List<CaptureWindow>();
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out uint pid);
            if (pid == Environment.ProcessId || !IsWindowVisible(handle) || IsIconic(handle)) return true;
            var title = new StringBuilder(512); GetWindowText(handle, title, title.Capacity);
            if (title.Length > 0) result.Add(new(handle, title.ToString())); return true;
        }, IntPtr.Zero); return result.ToArray();
    }
    public static void SavePng(BitmapSource image, string path)
    {
        if (!Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Choose a .png file.");
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { using (var stream = File.Create(temp)) encoder.Save(stream); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private static void ValidateSize(int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 100_000_000) throw new ArgumentException("The capture area is empty or exceeds 100 megapixels.");
    }
    private static BitmapSource ToSource(Bitmap bitmap)
    {
        IntPtr handle = bitmap.GetHbitmap();
        try { var image = Imaging.CreateBitmapSourceFromHBitmap(handle, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); image.Freeze(); return image; }
        finally { DeleteObject(handle); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool EnumWindow(IntPtr handle, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindow callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out Rect rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr handle, IntPtr dc, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr handle, StringBuilder text, int count);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint id);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
}
