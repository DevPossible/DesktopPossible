using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames;

public enum FrameTitleBarMode { Show, ShowOnHover, Hide }

/// <summary>Per-frame title visibility; border styling is deliberately independent.</summary>
public static class FrameTitleBar
{
    public const string Property = "TitleBarMode";
    private static readonly ConditionalWeakTable<Window, Controller> Controllers = new();

    public static FrameTitleBarMode GetMode(object? frame)
    {
        string? Read(string key) => frame switch
        {
            JObject json => json[key]?.ToString(),
            IDictionary<string, object> values => values.TryGetValue(key, out var value) ? value?.ToString() : null,
            _ => null
        };
        return Enum.TryParse(Read(Property), out FrameTitleBarMode mode) && Enum.IsDefined(mode)
            ? mode : Read("ItemsType") == TextFramemanager.Type ? FrameTitleBarMode.Hide : FrameTitleBarMode.Show;
    }

    public static string Label(FrameTitleBarMode mode) => mode == FrameTitleBarMode.ShowOnHover ? "Show on hover" : mode.ToString();

    public static void Attach(Window window, FrameworkElement title, FrameTitleBarMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (Controllers.TryGetValue(window, out var previous)) previous.Detach();
        Controllers.Remove(window);
        Controllers.Add(window, new Controller(window, title, mode));
    }

    public static void SetMode(Window window, FrameTitleBarMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (Controllers.TryGetValue(window, out var controller)) controller.SetMode(mode);
    }

    /// <summary>A rolled-up frame is only its title strip, so the title shows whatever the mode.</summary>
    public static void SetRolled(Window window, bool rolled)
    {
        if (Controllers.TryGetValue(window, out var controller)) controller.SetRolled(rolled);
    }

    public static void Refresh(string frameId)
    {
        if (Application.Current == null) return;
        object? frame = FrameDataManager.FindFrameById(frameId);
        if (frame == null) return;
        foreach (var window in Application.Current.Windows.OfType<NonActivatingWindow>().Where(w => w.Tag?.ToString() == frameId))
        {
            SetMode(window, GetMode(frame));
            if (TextFramemanager.IsTextFrame(frame))
            {
                TextFramemanager.ApplyEditMode(window, frame, SettingsManager.FrameEditMode);
                TextFramemanager.Refresh(frame);
            }
        }
    }

    private sealed class Controller
    {
        private readonly Window _window;
        private readonly FrameworkElement _title;
        private readonly Thickness _margin;
        private FrameTitleBarMode _mode;
        private bool _hovered;
        private bool _menuOpen;
        private bool _rolled;

        public Controller(Window window, FrameworkElement title, FrameTitleBarMode mode)
        {
            _window = window; _title = title; _margin = title.Margin; _hovered = window.IsMouseOver;
            window.MouseEnter += Enter; window.MouseLeave += Leave;
            title.IsKeyboardFocusWithinChanged += FocusChanged;
            window.Loaded += Loaded;
            window.Closed += Closed;
            if (window.ContextMenu != null) { window.ContextMenu.Opened += MenuOpened; window.ContextMenu.Closed += MenuClosed; }
            Panel.SetZIndex(title, 1000);
            SetMode(mode);
        }

        public void SetMode(FrameTitleBarMode mode)
        {
            _mode = mode; _title.Margin = _margin;
            _title.Visibility = EffectiveMode == FrameTitleBarMode.Hide ? Visibility.Collapsed : Visibility.Visible;
            if (EffectiveMode == FrameTitleBarMode.ShowOnHover)
            {
                _title.Measure(new Size(double.IsFinite(_window.Width) ? _window.Width : 1024, double.PositiveInfinity));
                // A negative bottom margin removes the docked header's reserved space. Z-order
                // makes the visible header an overlay, so hover never moves the content.
                _title.Margin = new Thickness(_margin.Left, _margin.Top, _margin.Right, _margin.Bottom - _title.DesiredSize.Height);
            }
            Update();
        }

        public void SetRolled(bool rolled) { _rolled = rolled; SetMode(_mode); }

        private FrameTitleBarMode EffectiveMode => _rolled ? FrameTitleBarMode.Show : _mode;

        private void Update()
        {
            bool visible = EffectiveMode == FrameTitleBarMode.Show || EffectiveMode == FrameTitleBarMode.ShowOnHover &&
                (_hovered || _menuOpen || _title.IsKeyboardFocusWithin);
            _title.Opacity = visible ? 1 : 0;
            _title.IsHitTestVisible = visible;
        }
        private void Enter(object sender, MouseEventArgs e) { _hovered = true; Update(); }
        private void Leave(object sender, MouseEventArgs e) { _hovered = false; Update(); }
        private void MenuOpened(object sender, RoutedEventArgs e) { _menuOpen = true; Update(); }
        private void MenuClosed(object sender, RoutedEventArgs e) { _menuOpen = false; _hovered = _window.IsMouseOver; Update(); }
        private void FocusChanged(object sender, DependencyPropertyChangedEventArgs e) => Update();
        private void Loaded(object sender, RoutedEventArgs e) => SetMode(_mode);
        private void Closed(object? sender, EventArgs e) { Detach(); Controllers.Remove(_window); }
        public void Detach()
        {
            _window.MouseEnter -= Enter; _window.MouseLeave -= Leave;
            _title.IsKeyboardFocusWithinChanged -= FocusChanged; _window.Loaded -= Loaded; _window.Closed -= Closed;
            if (_window.ContextMenu != null) { _window.ContextMenu.Opened -= MenuOpened; _window.ContextMenu.Closed -= MenuClosed; }
            _title.Margin = _margin;
        }
    }
}
