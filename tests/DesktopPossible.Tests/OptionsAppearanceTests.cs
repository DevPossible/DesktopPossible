using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Desktop_Frames;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

[Collection("Plugin options")]
public class OptionsAppearanceTests
{
    [Fact]
    public Task StylesAreScopedAndApplyingTwiceDoesNotDuplicateResources() => WidgetViewTests.OnSta(() =>
    {
        var panel = new StackPanel(); OptionsAppearance.Apply(panel); OptionsAppearance.Apply(panel);
        panel.Resources.MergedDictionaries.Count.ShouldBe(1);
        var field = new TextBox { Text = "Options" }; panel.Children.Add(field); Layout(panel);
        field.Template.FindName("FieldSurface", field).ShouldBeOfType<Border>();
        var frameField = new TextBox(); Layout(frameField);
        frameField.TryFindResource("OptionsAccent").ShouldBeNull();
        frameField.Template?.FindName("FieldSurface", frameField).ShouldBeNull();
        return Task.CompletedTask;
    });

    [Fact]
    public Task TextFieldsRetainEditingSelectionReadonlyAndValidation() => WidgetViewTests.OnSta(() =>
    {
        var panel = new StackPanel(); OptionsAppearance.Apply(panel);
        var field = new TextBox(); panel.Children.Add(field);
        var source = new FieldValue { Text = "CPU package" };
        field.SetBinding(TextBox.TextProperty, new Binding(nameof(FieldValue.Text)) { Source = source, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        Layout(panel);
        field.Template.FindName("PART_ContentHost", field).ShouldBeOfType<ScrollViewer>();
        field.Select(0, 3); field.SelectedText = "GPU"; source.Text.ShouldBe("GPU package");
        field.IsReadOnly = true; Layout(panel);
        var border = (Border)field.Template.FindName("FieldSurface", field);
        border.Background.ShouldBe(OptionsAppearance.Brush("OptionsCanvas"));
        var expression = field.GetBindingExpression(TextBox.TextProperty)!;
        Validation.MarkInvalid(expression, new ValidationError(new ExceptionValidationRule(), expression, "Required", null));
        Layout(panel); ((SolidColorBrush)border.BorderBrush).Color.ShouldBe(Color.FromRgb(186, 57, 57));
        Validation.ClearInvalid(expression); field.IsEnabled = false; Layout(panel); border.Opacity.ShouldBe(.5);
        var password = new PasswordBox { Password = "fixture" }; panel.Children.Add(password); Layout(panel);
        password.Template.FindName("PART_ContentHost", password).ShouldBeOfType<ScrollViewer>();
        password.Password.ShouldBe("fixture");
        field.AcceptsReturn = true; Layout(panel); field.VerticalContentAlignment.ShouldBe(VerticalAlignment.Top);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SwitchSupportsAutomationEventsAndDisabledState() => WidgetViewTests.OnSta(() =>
    {
        var control = new CheckBox { Content = "Keep frames visible", IsChecked = false, FontSize = 15 }; OptionsAppearance.Switch(control);
        control.FontSize.ShouldBe(15);
        int changes = 0; control.Checked += (_, _) => changes++; Layout(control);
        var peer = new CheckBoxAutomationPeer(control); peer.GetName().ShouldBe("Keep frames visible");
        var toggle = (IToggleProvider)peer.GetPattern(PatternInterface.Toggle)!;
        toggle.Toggle(); Layout(control); control.IsChecked.ShouldBe(true); changes.ShouldBe(1);
        ((FrameworkElement)control.Template.FindName("SwitchThumb", control)).HorizontalAlignment.ShouldBe(HorizontalAlignment.Right);
        toggle.Toggle(); control.IsChecked.ShouldBe(false);
        control.IsEnabled = false; Should.Throw<System.Windows.Automation.ElementNotEnabledException>(() => toggle.Toggle());
        return Task.CompletedTask;
    });

    [Fact]
    public Task DropdownPreservesSelectionEditableTextAndNativeToggleBinding() => WidgetViewTests.OnSta(() =>
    {
        var panel = new StackPanel(); OptionsAppearance.Apply(panel);
        var combo = new ComboBox { ItemsSource = new[] { "CPU", "GPU", "Memory" }, SelectedIndex = 0 };
        panel.Children.Add(combo); Layout(panel);
        var peer = new ComboBoxAutomationPeer(combo);
        peer.GetPattern(PatternInterface.ExpandCollapse).ShouldBeAssignableTo<IExpandCollapseProvider>();
        combo.SelectedIndex = 1; Layout(panel);
        ((ContentPresenter)combo.Template.FindName("Selection", combo)).Content.ShouldBe("GPU");
        var popup = (Popup)combo.Template.FindName("PART_Popup", combo);
        popup.ShouldNotBeNull(); popup.Placement.ShouldBe(PlacementMode.Bottom);
        var toggle = (ToggleButton)combo.Template.FindName("DropDownToggle", combo);
        BindingOperations.GetBindingExpression(toggle, ToggleButton.IsCheckedProperty)!.ParentBinding.Mode.ShouldBe(BindingMode.TwoWay);
        combo.IsEditable = true; Layout(panel);
        var edit = (TextBox)combo.Template.FindName("PART_EditableTextBox", combo);
        edit.Visibility.ShouldBe(Visibility.Visible); edit.Text = "Custom sensor"; combo.Text.ShouldBe("Custom sensor");
        combo.IsEnabled = false; Layout(panel); combo.Opacity.ShouldBe(.5);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ChoiceChipsTabsAndSliderRetainNativeSelectionAndCommands() => WidgetViewTests.OnSta(() =>
    {
        var panel = new StackPanel(); OptionsAppearance.Apply(panel);
        var first = new RadioButton { Content = "Image", GroupName = "Background", IsChecked = true };
        var second = new RadioButton { Content = "Video", GroupName = "Background" }; panel.Children.Add(first); panel.Children.Add(second);
        var content = new TextBlock { Text = "Two" };
        var tabs = new TabControl(); tabs.Items.Add(new TabItem { Header = "General", Content = "One" }); tabs.Items.Add(new TabItem { Header = "Advanced", Content = content }); panel.Children.Add(tabs);
        var slider = new Slider { Minimum = 0, Maximum = 100, Value = 20, LargeChange = 10 }; panel.Children.Add(slider); Layout(panel);
        second.IsChecked = true; first.IsChecked.ShouldBe(false);
        tabs.SelectedIndex = 1; Layout(panel); tabs.SelectedContent.ShouldBe(content);
        ((ContentPresenter)tabs.Template.FindName("PART_SelectedContentHost", tabs)).Content.ShouldBe(content);
        content.FontWeight.ShouldBe(FontWeights.Normal); content.Foreground.ShouldBe(OptionsAppearance.Brush("OptionsInk"));
        Slider.IncreaseLarge.Execute(null, slider); slider.Value.ShouldBe(30);
        var track = (Track)slider.Template.FindName("PART_Track", slider); track.Value.ShouldBe(30);
        track.Value = 65; slider.Value.ShouldBe(65);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(Orientation.Vertical)]
    [InlineData(Orientation.Horizontal)]
    public Task ScrollbarUsesTheCorrectAxisAndCommands(Orientation orientation) => WidgetViewTests.OnSta(() =>
    {
        var scroll = new ScrollBar { Orientation = orientation, Minimum = 0, Maximum = 100, Value = 25, ViewportSize = 20 };
        OptionsAppearance.Apply(scroll); Layout(scroll);
        var track = (Track)scroll.Template.FindName("PART_Track", scroll);
        track.Orientation.ShouldBe(orientation); track.Value.ShouldBe(25);
        track.IsDirectionReversed.ShouldBe(orientation == Orientation.Vertical);
        track.DecreaseRepeatButton.Command.ShouldBe(orientation == Orientation.Vertical ? ScrollBar.PageUpCommand : ScrollBar.PageLeftCommand);
        track.IncreaseRepeatButton.Command.ShouldBe(orientation == Orientation.Vertical ? ScrollBar.PageDownCommand : ScrollBar.PageRightCommand);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ExpanderRetainsToggleBindingAndDoesNotReserveCollapsedContentSpace() => WidgetViewTests.OnSta(() =>
    {
        var content = new TextBlock { Text = "Advanced settings", Height = 80 };
        var control = new Expander { Header = "Startup", Content = content };
        OptionsAppearance.Apply(control); Layout(control);
        var presenter = (ContentPresenter)control.Template.FindName("ExpandedContent", control);
        presenter.Visibility.ShouldBe(Visibility.Collapsed);
        var toggle = (ToggleButton)control.Template.FindName("HeaderToggle", control);
        toggle.IsChecked = true; Layout(control);
        control.IsExpanded.ShouldBeTrue(); presenter.Visibility.ShouldBe(Visibility.Visible);
        presenter.Content.ShouldBe(content); content.ActualHeight.ShouldBe(80);
        toggle.IsChecked = false; control.IsExpanded.ShouldBeFalse();
        return Task.CompletedTask;
    });

    [Fact]
    public Task HotkeyChoicesWrapInsideANarrowPage() => WidgetViewTests.OnSta(() =>
    {
        var panel = new StackPanel(); OptionsAppearance.Apply(panel);
        var grid = (Grid)typeof(OptionsFormManager).GetMethod("CreateHotkeyEditor", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(null, new object[] { panel, "Next profile", "NextFixture", "ctrl+alt", 190, true })!;
        panel.Measure(new Size(460, 400)); panel.Arrange(new Rect(0, 0, 460, 400)); panel.UpdateLayout();
        var choices = grid.Children.OfType<WrapPanel>().Single();
        var combo = choices.Children.OfType<ComboBox>().Single();
        var edge = combo.TransformToAncestor(panel).Transform(new Point(combo.ActualWidth, combo.ActualHeight));
        edge.X.ShouldBeLessThanOrEqualTo(460); edge.Y.ShouldBeLessThanOrEqualTo(400);
        combo.SelectedItem.ShouldNotBeNull();
        choices.Children.OfType<CheckBox>().Count(c => c.IsChecked == true).ShouldBe(2);
        return Task.CompletedTask;
    });

    [Fact]
    public Task PrimaryActionAndResizableShellUseScopedResources() => WidgetViewTests.OnSta(() =>
    {
        var button = new Button { Content = "Save" }; OptionsAppearance.Primary(button); Layout(button);
        button.Background.ShouldBe(OptionsAppearance.Brush("OptionsAccent"));
        ((SolidColorBrush)button.Foreground).Color.ShouldBe(Colors.White);
        var window = OptionsAppearance.CreateOptionsWindow();
        window.ResizeMode.ShouldBe(ResizeMode.CanResize); window.AllowsTransparency.ShouldBeFalse();
        window.Width.ShouldBeGreaterThanOrEqualTo(window.MinWidth);
        window.Height.ShouldBeGreaterThanOrEqualTo(window.MinHeight);
        window.TryFindResource(typeof(ComboBox)).ShouldBeOfType<Style>();
        window.Close(); return Task.CompletedTask;
    });

    private static void Layout(FrameworkElement element) { element.Measure(new Size(600, 600)); element.Arrange(new Rect(0, 0, 600, 600)); element.UpdateLayout(); }
    private sealed class FieldValue { public string Text { get; set; } = ""; }
}
