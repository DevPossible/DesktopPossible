using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Desktop_Frames.Themes;

public sealed record WallpaperMonitor(string Id, int X, int Y, int Width, int Height)
{
    public override string ToString() => $"{Width} × {Height} at ({X}, {Y})";
}
public sealed class WallpaperSnapshot
{
    public Dictionary<string, string> Images { get; set; } = new();
    public uint Color { get; set; }
    public WallpaperFit Fit { get; set; }
    public List<string> Slides { get; set; } = new();
    public uint SlideOptions { get; set; }
    public uint SlideMilliseconds { get; set; }
    public bool Enabled { get; set; }
}
public interface IWallpaper : IDisposable
{
    WallpaperMonitor[] Monitors();
    WallpaperSnapshot Capture();
    void Apply(BackgroundDefinition background);
    void Restore(WallpaperSnapshot snapshot);
}
public sealed class DesktopWallpaper : IWallpaper
{
    private readonly IDesktopWallpaper _wallpaper = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"))!)!;
    public WallpaperMonitor[] Monitors()
    {
        var result = new List<WallpaperMonitor>();
        for (uint i = 0; i < _wallpaper.GetMonitorDevicePathCount(); i++)
        {
            string id = _wallpaper.GetMonitorDevicePathAt(i); var rect = _wallpaper.GetMonitorRECT(id);
            result.Add(new(id, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top));
        }
        return result.ToArray();
    }
    public WallpaperSnapshot Capture()
    {
        var snapshot = new WallpaperSnapshot { Color = _wallpaper.GetBackgroundColor(), Fit = _wallpaper.GetPosition(), Enabled = (_wallpaper.GetStatus() & 1) != 0 };
        foreach (var monitor in Monitors()) snapshot.Images[monitor.Id] = _wallpaper.GetWallpaper(monitor.Id);
        _wallpaper.GetSlideshowOptions(out uint options, out uint milliseconds); snapshot.SlideOptions = options; snapshot.SlideMilliseconds = milliseconds;
        IShellItemArray? slides = null;
        try
        {
            slides = _wallpaper.GetSlideshow();
            if (slides != null)
                for (uint i = 0; i < slides.GetCount(); i++)
                {
                    var item = slides.GetItemAt(i); try { snapshot.Slides.Add(item.GetDisplayName(0x80058000)); } finally { Marshal.ReleaseComObject(item); }
                }
        }
        catch (COMException) { /* A desktop with no slideshow returns no shell item array. */ }
        finally { if (slides != null) Marshal.ReleaseComObject(slides); }
        return snapshot;
    }
    public void Apply(BackgroundDefinition background)
    {
        background.Validate(true);
        if (background.Monitor.Length > 0 && !Monitors().Any(m => m.Id == background.Monitor)) throw new InvalidOperationException("The selected display is disconnected. Choose another display.");
        _wallpaper.SetBackgroundColor(ColorRef(background.Color)); _wallpaper.SetPosition(background.Fit);
        if (background.Kind == BackgroundKind.Solid) { _wallpaper.Enable(false); return; }
        if (background.Kind == BackgroundKind.Image) { _wallpaper.Enable(true); _wallpaper.SetWallpaper(background.Monitor.Length == 0 ? null : background.Monitor, background.Source); }
        else if (background.Kind == BackgroundKind.Slideshow)
        {
            SetSlides(background.Slides); _wallpaper.SetSlideshowOptions(background.Shuffle ? 1u : 0u, checked((uint)background.IntervalSeconds * 1000)); _wallpaper.Enable(true);
        }
        // Live surfaces sit above the existing static wallpaper, which remains the fallback.
    }
    public void Restore(WallpaperSnapshot snapshot)
    {
        _wallpaper.SetBackgroundColor(snapshot.Color); _wallpaper.SetPosition(snapshot.Fit);
        foreach (var monitor in Monitors()) if (snapshot.Images.TryGetValue(monitor.Id, out string? image)) _wallpaper.SetWallpaper(monitor.Id, image);
        if (snapshot.Slides.Count > 0) { SetSlides(snapshot.Slides); _wallpaper.SetSlideshowOptions(snapshot.SlideOptions, snapshot.SlideMilliseconds); }
        _wallpaper.Enable(snapshot.Enabled);
    }
    private void SetSlides(IReadOnlyList<string> paths)
    {
        var pidls = new IntPtr[paths.Count]; IShellItemArray? array = null;
        try
        {
            for (int i = 0; i < paths.Count; i++) { pidls[i] = ILCreateFromPath(paths[i]); if (pidls[i] == IntPtr.Zero) throw new InvalidOperationException("A slideshow image is unavailable."); }
            Marshal.ThrowExceptionForHR(SHCreateShellItemArrayFromIDLists((uint)pidls.Length, pidls, out array)); _wallpaper.SetSlideshow(array);
        }
        finally { if (array != null) Marshal.ReleaseComObject(array); foreach (var pidl in pidls) if (pidl != IntPtr.Zero) ILFree(pidl); }
    }
    public static uint ColorRef(string hex) { ThemeDefinition.ValidateColor(hex); uint rgb = Convert.ToUInt32(hex[1..], 16); return ((rgb & 255) << 16) | (rgb & 0xff00) | (rgb >> 16); }
    public void Dispose() => Marshal.ReleaseComObject(_wallpaper);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr ILCreateFromPath(string path);
    [DllImport("shell32.dll")] private static extern void ILFree(IntPtr pidl);
    [DllImport("shell32.dll")] private static extern int SHCreateShellItemArrayFromIDLists(uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] pidls, out IShellItemArray array);
}

[StructLayout(LayoutKind.Sequential)] internal struct DesktopRect { public int Left, Top, Right, Bottom; }
[ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDesktopWallpaper
{
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
    uint GetMonitorDevicePathCount();
    DesktopRect GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor);
    void SetBackgroundColor(uint color);
    uint GetBackgroundColor();
    void SetPosition(WallpaperFit position);
    WallpaperFit GetPosition();
    void SetSlideshow(IShellItemArray items);
    IShellItemArray GetSlideshow();
    void SetSlideshowOptions(uint options, uint milliseconds);
    void GetSlideshowOptions(out uint options, out uint milliseconds);
    void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitor, uint direction);
    uint GetStatus();
    void Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
}
[ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemArray
{
    void BindToHandler(IntPtr pbc, ref Guid handler, ref Guid iid, out IntPtr result);
    void GetPropertyStore(int flags, ref Guid iid, out IntPtr result);
    void GetPropertyDescriptionList(IntPtr key, ref Guid iid, out IntPtr result);
    uint GetAttributes(uint flags, uint mask);
    uint GetCount();
    IShellItem GetItemAt(uint index);
    void EnumItems(out IntPtr items);
}
[ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    void BindToHandler(IntPtr pbc, ref Guid handler, ref Guid iid, out IntPtr result);
    IShellItem GetParent();
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetDisplayName(uint name);
    uint GetAttributes(uint mask);
    int Compare(IShellItem other, uint hint);
}
