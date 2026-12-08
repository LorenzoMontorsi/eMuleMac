using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using EMule.App.ViewModels;

namespace EMule.App.Controls;

/// <summary>
/// eMule's download progress bar: black for what we already have, blue where sources have the
/// rest, red where nobody has it, yellow for the part being received, and the thin green line
/// on top with the percentage.
/// </summary>
public sealed class PartBar : Control
{
    public static readonly StyledProperty<double> PercentProperty =
        AvaloniaProperty.Register<PartBar, double>(nameof(Percent));

    public static readonly StyledProperty<PartBarState> StateProperty =
        AvaloniaProperty.Register<PartBar, PartBarState>(nameof(State));

    public double Percent { get => GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public PartBarState State { get => GetValue(StateProperty); set => SetValue(StateProperty, value); }

    static PartBar() => AffectsRender<PartBar>(PercentProperty, StateProperty);

    private static readonly IBrush Have = new SolidColorBrush(Color.FromRgb(0, 0, 0));
    private static readonly IBrush Available = new SolidColorBrush(Color.FromRgb(0, 120, 255));
    private static readonly IBrush Missing = new SolidColorBrush(Color.FromRgb(255, 0, 0));
    private static readonly IBrush Receiving = new SolidColorBrush(Color.FromRgb(255, 208, 0));
    private static readonly IBrush Done = new SolidColorBrush(Color.FromRgb(0, 224, 0));
    private static readonly IBrush PausedHave = new SolidColorBrush(Color.FromRgb(96, 96, 96));
    private static readonly IBrush PausedRest = new SolidColorBrush(Color.FromRgb(192, 192, 192));
    private static readonly IBrush Frame = new SolidColorBrush(Color.FromRgb(128, 128, 128));

    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size).Deflate(new Thickness(1, 2));
        if (r.Width <= 2 || r.Height <= 4) return;
        var pct = Math.Clamp(Percent, 0, 100) / 100;
        var haveW = Math.Round(r.Width * pct);
        var paused = State == PartBarState.Paused;

        if (State == PartBarState.Complete)
        {
            ctx.FillRectangle(Have, r);
        }
        else
        {
            var rest = paused ? PausedRest : State == PartBarState.NoSources ? Missing : Available;
            ctx.FillRectangle(rest, r);
            ctx.FillRectangle(paused ? PausedHave : Have, new Rect(r.X, r.Y, haveW, r.Height));
            if (State == PartBarState.Downloading)
                ctx.FillRectangle(Receiving, new Rect(r.X + haveW, r.Y, Math.Min(4, r.Width - haveW), r.Height));
        }
        // the green "done" line along the top edge
        ctx.FillRectangle(Done, new Rect(r.X, r.Y, State == PartBarState.Complete ? r.Width : haveW, 3));
        ctx.DrawRectangle(new Pen(Frame, 1), r);

        var label = (State == PartBarState.Complete ? 100 : Percent).ToString("0.0", CultureInfo.CurrentCulture) + "%";
        var text = new FormattedText(label,
            CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 10, Brushes.White);
        var pos = new Point(r.X + (r.Width - text.Width) / 2, r.Y + (r.Height - text.Height) / 2 + 1);
        var outline = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            Typeface.Default, 10, Brushes.Black);
        foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
            ctx.DrawText(outline, pos + new Point(dx, dy));
        ctx.DrawText(text, pos);
    }
}
