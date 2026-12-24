using System.Windows;
using Desktop_Frames;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class FrameResizePolicyTests
{
    [Theory]
    [InlineData("Data")] [InlineData("Portal")] [InlineData("Monitoring")] [InlineData(null)]
    public void RemovingBorderDisablesResizingAndRestoringItRestoresTheGrip(string? type)
    {
        FrameResizePolicy.Resolve(true, false, type, new Thickness(2)).ShouldBe(ResizeMode.CanResizeWithGrip);
        FrameResizePolicy.Resolve(true, false, type, new Thickness(0)).ShouldBe(ResizeMode.NoResize);
        FrameResizePolicy.Resolve(true, false, type, new Thickness(1)).ShouldBe(ResizeMode.CanResizeWithGrip);
    }

    [Theory]
    [InlineData(false, false, "Monitoring", 0)] [InlineData(false, false, "Data", 2)]
    [InlineData(true, true, "Monitoring", 0)] [InlineData(true, true, "Portal", 2)]
    [InlineData(true, false, "Text", 0)] [InlineData(true, false, "Text", 2)]
    public void BorderChangesNeverOverrideLocksOrTextAutosizing(bool editing, bool locked, string type, double thickness) =>
        FrameResizePolicy.Resolve(editing, locked, type, new Thickness(thickness)).ShouldBe(ResizeMode.NoResize);

    [Theory]
    [InlineData(1, 0, 0, 0)] [InlineData(0, 1, 0, 0)] [InlineData(0, 0, 1, 0)] [InlineData(0, 0, 0, 1)]
    public void AVisibleBorderOnAnySideAllowsTheGrip(double left, double top, double right, double bottom) =>
        FrameResizePolicy.Resolve(true, false, "Monitoring", new Thickness(left, top, right, bottom)).ShouldBe(ResizeMode.CanResizeWithGrip);
}
