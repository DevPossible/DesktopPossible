using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Desktop_Frames;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class BorderThicknessInputTests
{
    [Theory]
    [InlineData("Data")] [InlineData("Portal")] [InlineData("Image")]
    [InlineData("Monitoring")] [InlineData("Text")]
    public Task EveryFrameHasCompactTwoDigitInputAndLiveZeroHint(string type) => OnSta(() =>
    {
        var frame = new JObject { ["Id"] = "border-input-test", ["Title"] = "Test", ["ItemsType"] = type, ["FrameBorderThickness"] = "99" };
        var dialog = new CustomizeFrameFormManager(frame);
        try
        {
            var input = Find<NumericTextBox>(dialog).Single(n => n.Name == "FrameBorderThickness");
            var hint = Find<TextBlock>((Grid)input.Parent).Single(t => t.Text == "Frame hidden / sizing disabled");
            input.Minimum.ShouldBe(0); input.Maximum.ShouldBe(99); input.Value.ShouldBe(99);
            input.Width.ShouldBe(50); Find<TextBox>(input).Single().MaxLength.ShouldBe(2);
            hint.Visibility.ShouldBe(Visibility.Collapsed);
            input.Value = 0; hint.Visibility.ShouldBe(Visibility.Visible);
            input.Value = 1; hint.Visibility.ShouldBe(Visibility.Collapsed);
            frame["FrameBorderThickness"]!.Value<string>().ShouldBe("99"); // merely editing does not save
        }
        finally { dialog.Close(); }
    });

    [Theory]
    [InlineData(0, "-1", 0)] [InlineData(99, "100", 99)]
    [InlineData(25, "1000", 99)] [InlineData(25, "-5", 0)]
    [InlineData(25, "abc", 25)] [InlineData(25, "1.5", 25)]
    [InlineData(25, "999999999999999999999", 25)]
    [InlineData(0, "00", 0)] [InlineData(0, "99", 99)] [InlineData(99, "0", 0)]
    public Task TypedOrPastedValuesCannotLeaveInvalidTextAtEitherBoundary(int initial, string text, int expected) => OnSta(() =>
    {
        var input = new NumericTextBox { Minimum = 0, Maximum = 99, MaxLength = 2, Value = initial };
        var editor = Find<TextBox>(input).Single(); int changes = 0; input.ValueChanged += (_, _) => changes++;
        // Text assignment exercises the same validation used after a paste, including bypassing MaxLength.
        editor.Text = text;
        input.Value.ShouldBe(expected); editor.Text.ShouldBe(expected.ToString());
        changes.ShouldBe(initial == expected ? 0 : 1);
    });

    [Fact]
    public Task EmptyEditingRestoresOnBlurAndStepperAndProgrammaticChangesStayInRange() => OnSta(() =>
    {
        var input = new NumericTextBox { Minimum = 0, Maximum = 99, MaxLength = 2, Value = 42 };
        var editor = Find<TextBox>(input).Single();
        editor.Text = ""; input.Value.ShouldBe(42);
        editor.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, editor, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
        editor.Text.ShouldBe("42");
        input.Value = 100; input.Value.ShouldBe(99); editor.Text.ShouldBe("99");
        Find<Button>(input).Single(b => (string)b.Content == "▲").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        input.Value.ShouldBe(99);
        input.Value = -1; input.Value.ShouldBe(0); editor.Text.ShouldBe("0");
        Find<Button>(input).Single(b => (string)b.Content == "▼").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        input.Value.ShouldBe(0);
        editor.Text = ""; input.Value = 0; editor.Text.ShouldBe("0");
        new NumericTextBox { Maximum = 3600, Value = 3600 }.Value.ShouldBe(3600); // other numeric fields retain their ranges
    });

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T item) yield return item;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var match in Find<T>(child)) yield return match;
    }
    private static Task OnSta(Action test)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { test(); done.SetResult(); } catch (Exception ex) { done.SetException(ex); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
