using System;
using System.Windows;

namespace Desktop_Frames;

/// <summary>Borderless frames cannot resize; locks and text autosizing take precedence.</summary>
public static class FrameResizePolicy
{
    public static ResizeMode Resolve(bool editing, bool locked, string? frameType, Thickness border)
    {
        if (!editing || locked || string.Equals(frameType, "Text", StringComparison.OrdinalIgnoreCase))
            return ResizeMode.NoResize;
        return border.Left > 0 || border.Top > 0 || border.Right > 0 || border.Bottom > 0
            ? ResizeMode.CanResizeWithGrip : ResizeMode.NoResize;
    }
}
