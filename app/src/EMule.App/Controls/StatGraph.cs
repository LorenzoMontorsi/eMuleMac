using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using EMule.App.ViewModels;

namespace EMule.App.Controls;

/// <summary>eMule's statistics graph: black background, green grid, one coloured line per series.</summary>
public sealed class StatGraph : Control
{
    public static readonly StyledProperty<GraphData?> DataProperty =
        AvaloniaProperty.Register<StatGraph, GraphData?>(nameof(Data));

    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<StatGraph, string>(nameof(Title), "");

    public GraphData? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public string Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    static StatGraph() => AffectsRender<StatGraph>(DataProperty, TitleProperty);

    private GraphData? _subscribed;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DataProperty)
        {
            if (_subscribed is not null) _subscribed.Changed -= OnChanged;
            _subscribed = Data;
            if (_subscribed is not null) _subscribed.Changed += OnChanged;
        }
    }

    private void OnChanged() => InvalidateVisual();

    private static readonly IBrush Back = Brushes.Black;
    private static readonly Pen Grid = new(new SolidColorBrush(Color.FromRgb(0, 96, 0)), 1);
    private static readonly IBrush Label = new SolidColorBrush(Color.FromRgb(0, 255, 0));

    public override void Render(DrawingContext ctx)
    {
        var all = new Rect(Bounds.Size);
        ctx.FillRectangle(Back, all);
        var d = Data;
        const double left = 44, top = 18, bottom = 18, right = 8;
        var plot = new Rect(left, top, Math.Max(1, all.Width - left - right), Math.Max(1, all.Height - top - bottom));

        var max = Math.Max(d?.Max() ?? 0, d?.MinScale ?? 1);
        max = NiceCeiling(max);

        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Bottom - plot.Height * i / 4;
            ctx.DrawLine(Grid, new Point(plot.Left, y), new Point(plot.Right, y));
            Text(ctx, (max * i / 4).ToString(max >= 10 ? "0" : "0.0", CultureInfo.CurrentCulture), 4, y - 7, Label);
        }
        for (var i = 0; i <= 10; i++)
        {
            var x = plot.Left + plot.Width * i / 10;
            ctx.DrawLine(Grid, new Point(x, plot.Top), new Point(x, plot.Bottom));
        }
        Text(ctx, Title + (d is null ? "" : $" ({d.Unit})"), left, 2, Label);
        if (d is null) return;

        var legendX = left + 4;
        foreach (var s in d.Series)
        {
            var pen = new Pen(new SolidColorBrush(s.Color), 1.5);
            var pts = s.Values;
            if (pts.Count >= 2)
            {
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    var n = d.Capacity;
                    for (var i = 0; i < pts.Count; i++)
                    {
                        var x = plot.Right - plot.Width * (pts.Count - 1 - i) / Math.Max(1, n - 1);
                        var y = plot.Bottom - plot.Height * Math.Min(1, pts[i] / max);
                        if (i == 0) g.BeginFigure(new Point(x, y), false);
                        else g.LineTo(new Point(x, y));
                    }
                }
                ctx.DrawGeometry(null, pen, geo);
            }
            var label = $"{s.Name}: {(pts.Count > 0 ? pts[^1] : 0).ToString("0.0", CultureInfo.CurrentCulture)}";
            ctx.FillRectangle(new SolidColorBrush(s.Color), new Rect(legendX, all.Height - 12, 10, 8));
            var w = Text(ctx, label, legendX + 14, all.Height - 16, Label);
            legendX += w + 30;
        }
    }

    private static double NiceCeiling(double v)
    {
        if (v <= 0) return 1;
        var mag = Math.Pow(10, Math.Floor(Math.Log10(v)));
        foreach (var m in new[] { 1, 2, 2.5, 5, 10 })
            if (m * mag >= v) return m * mag;
        return 10 * mag;
    }

    private static double Text(DrawingContext ctx, string s, double x, double y, IBrush brush)
    {
        var ft = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 10, brush);
        ctx.DrawText(ft, new Point(x, y));
        return ft.Width;
    }
}
