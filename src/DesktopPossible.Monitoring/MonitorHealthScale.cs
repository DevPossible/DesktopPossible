using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Desktop_Frames;

public sealed record MonitorHealthBand(double Start, double End, MonitorHealthLevel Level);

public static class MonitorHealthPresentation
{
    public static MonitorHealthBand[] Bands(MonitorHealthRange range, double minimum, double maximum)
    {
        double span = maximum - minimum;
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || !double.IsFinite(span) || span <= 0) return Array.Empty<MonitorHealthBand>();
        if (!range.HasBands) return new[] { new MonitorHealthBand(0, 1, range.Activity ? MonitorHealthLevel.Busy : MonitorHealthLevel.Unknown) };
        var edges = new[] { 0d, 1d, Math.Clamp((range.Warning!.Value - minimum) / span, 0, 1), Math.Clamp((range.Critical!.Value - minimum) / span, 0, 1) }.Distinct().Order().ToArray();
        var bands = new List<MonitorHealthBand>();
        for (int i = 1; i < edges.Length; i++)
        {
            double value = minimum + (edges[i - 1] + edges[i]) / 2 * span;
            bool Bad(double threshold) => range.Direction == MonitorRangeDirection.HighIsBad ? value >= threshold : value <= threshold;
            bands.Add(new(edges[i - 1], edges[i], Bad(range.Critical.Value) ? MonitorHealthLevel.Critical : Bad(range.Warning.Value) ? MonitorHealthLevel.Warning : MonitorHealthLevel.Normal));
        }
        return bands.ToArray();
    }

    public static Color Color(MonitorHealthLevel level) => level switch
    {
        MonitorHealthLevel.Normal => System.Windows.Media.Color.FromRgb(29, 112, 79),
        MonitorHealthLevel.Busy => System.Windows.Media.Color.FromRgb(37, 99, 170),
        MonitorHealthLevel.Warning => System.Windows.Media.Color.FromRgb(153, 94, 0),
        MonitorHealthLevel.Critical => System.Windows.Media.Color.FromRgb(180, 35, 45),
        _ => System.Windows.Media.Color.FromRgb(91, 100, 112)
    };
}

/// <summary>A bounded WPF range scale with a current-reading marker; no additional sampling.</summary>
internal sealed class MonitorHealthScale : FrameworkElement
{
    private MonitorPlacement? _placement;
    private MonitorHealthStatus? _health;
    private double? _value;
    public void Set(MonitorPlacement placement, MonitorHealthStatus health, double? value)
    {
        _placement = placement; _health = health; _value = value;
        Height = placement.Visualization == MonitorVisualization.Gauge ? 112 : 32;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        if (_placement == null || _health == null || ActualWidth <= 10) return;
        var bands = MonitorHealthPresentation.Bands(_health.Range, _placement.Minimum, _placement.Maximum);
        bool gauge = _placement.Visualization == MonitorVisualization.Gauge;
        double radius = Math.Max(1, Math.Min((ActualWidth - 24) / 2, ActualHeight - 16));
        var center = new Point(ActualWidth / 2, ActualHeight - 8);
        Point Arc(double fraction) => new(center.X + radius * Math.Cos(Math.PI * (1 + fraction)), center.Y + radius * Math.Sin(Math.PI * (1 + fraction)));
        foreach (var band in bands)
        {
            var brush = new SolidColorBrush(MonitorHealthPresentation.Color(_health.Level == MonitorHealthLevel.Unknown ? MonitorHealthLevel.Unknown : band.Level));
            if (!gauge) context.DrawRectangle(brush, null, new Rect(5 + band.Start * (ActualWidth - 10), 8, (band.End - band.Start) * (ActualWidth - 10), 16));
            else
            {
                var geometry = new StreamGeometry();
                using (var drawing = geometry.Open())
                {
                    drawing.BeginFigure(Arc(band.Start), false, false);
                    drawing.ArcTo(Arc(band.End), new Size(radius, radius), 0, band.End - band.Start > 1, SweepDirection.Clockwise, true, false);
                }
                context.DrawGeometry(null, new Pen(brush, 10), geometry);
            }
        }
        if (_value is not double value || !double.IsFinite(value) || bands.Length == 0) return;
        double position = Math.Clamp((value - _placement.Minimum) / (_placement.Maximum - _placement.Minimum), 0, 1);
        if (gauge) { context.DrawLine(new Pen(Brushes.Black, 2), center, Arc(position)); context.DrawEllipse(Brushes.Black, null, center, 4, 4); }
        else
        {
            double x = 5 + position * (ActualWidth - 10);
            context.DrawLine(new Pen(Brushes.White, 5), new Point(x, 4), new Point(x, 28));
            context.DrawLine(new Pen(Brushes.Black, 2), new Point(x, 4), new Point(x, 28));
        }
    }
}
