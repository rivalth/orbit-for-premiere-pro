using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Orbit.Core.Settings;
using Orbit.Core.Wheel;

namespace Orbit.Helper.Wheel;

/// <summary>Draws the wheel: slices, labels, highlight and the cancel hub.</summary>
public sealed class WheelControl : Control
{
    public const double OuterRadius = 150;
    public const double InnerRadius = 38;
    public const double DeadZone = 30;

    private static readonly IBrush Backdrop = new SolidColorBrush(Color.FromArgb(0xE6, 0x14, 0x17, 0x22));
    private static readonly IBrush SliceFill = new SolidColorBrush(Color.FromArgb(0xFF, 0x26, 0x2C, 0x3D));
    private static readonly IBrush SliceHot = new SolidColorBrush(Color.FromArgb(0xFF, 0x4C, 0x6E, 0xF5));
    private static readonly IBrush HubFill = new SolidColorBrush(Color.FromArgb(0xFF, 0x1B, 0x1F, 0x2C));
    private static readonly IPen Separator = new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0x14, 0x17, 0x22)), 3);
    private static readonly IPen Rim = new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0x8F, 0xA8, 0xFF)), 1.5);
    private static readonly Typeface Face = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    private WheelLayout? _layout;
    private int? _highlight;

    public WheelLayout? Layout
    {
        get => _layout;
        set { _layout = value; InvalidateVisual(); }
    }

    public int? Highlight
    {
        get => _highlight;
        set { if (_highlight != value) { _highlight = value; InvalidateVisual(); } }
    }

    public string Hint { get; set; } = "";

    /// <summary>Which layout of how many is shown (dots under the hub), so scrolling feels anchored.</summary>
    public (int Index, int Count) Page { get; set; } = (0, 1);

    protected override Size MeasureOverride(Size availableSize) => new(OuterRadius * 2 + 8, OuterRadius * 2 + 8);

    public override void Render(DrawingContext context)
    {
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        context.DrawEllipse(Backdrop, Rim, c, OuterRadius + 3, OuterRadius + 3);
        var layout = _layout;
        if (layout is null || layout.Tools.Count == 0) return;

        var n = layout.Tools.Count;
        for (var i = 0; i < n; i++)
        {
            var (start, sweep) = WheelGeometry.SliceArc(i, n);
            context.DrawGeometry(FillFor(layout.Tools[i], i == _highlight), Separator, Ring(c, start, sweep));
        }

        // Labels after all slices so no slice paints over a neighbour's text.
        var labelWidth = Math.Min(86, 2 * Math.PI * ((OuterRadius + InnerRadius) / 2) / n);
        for (var i = 0; i < n; i++)
        {
            var (start, sweep) = WheelGeometry.SliceArc(i, n);
            var (lx, ly) = WheelGeometry.PointOnCircle(start + sweep / 2, (OuterRadius + InnerRadius) / 2 + 4);
            var text = Text(layout.Tools[i].Label, 12.5, Brushes.White, labelWidth);
            context.DrawText(text, new Point(c.X + lx - labelWidth / 2, c.Y + ly - text.Height / 2));
        }

        context.DrawEllipse(HubFill, Rim, c, InnerRadius, InnerRadius);
        var hubWidth = InnerRadius * 1.8;
        var name = Text(layout.Name, 10, Brushes.LightGray, hubWidth);
        context.DrawText(name, new Point(c.X - hubWidth / 2, c.Y - name.Height - 1));
        var hint = Text(Hint, 8.5, Brushes.Gray, hubWidth);
        context.DrawText(hint, new Point(c.X - hubWidth / 2, c.Y + 1));

        var (page, pages) = Page;
        if (pages > 1)
        {
            const double gap = 7;
            var x0 = c.X - (pages - 1) * gap / 2;
            for (var p = 0; p < pages; p++)
                context.DrawEllipse(p == page ? Brushes.White : DotIdle, null, new Point(x0 + p * gap, c.Y + InnerRadius - 9), 2, 2);
        }
    }

    private static readonly IBrush DotIdle = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF));

    private static IBrush FillFor(WheelTool tool, bool hot)
    {
        if (tool.Color is not { } rgb) return hot ? SliceHot : SliceFill;
        var color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        // Custom colours: muted at rest, full when highlighted.
        return new SolidColorBrush(hot ? color : Color.FromArgb(0xFF, (byte)(color.R * 0.45 + 0x26 * 0.55), (byte)(color.G * 0.45 + 0x2C * 0.55), (byte)(color.B * 0.45 + 0x3D * 0.55)));
    }

    private static FormattedText Text(string s, double size, IBrush brush, double maxWidth) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, brush)
        {
            MaxTextWidth = maxWidth,
            TextAlignment = TextAlignment.Center,
        };

    // Ring segment approximated with short line segments: simple and exact enough at this size.
    private static StreamGeometry Ring(Point c, double startDeg, double sweepDeg)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        var steps = Math.Max(8, (int)(sweepDeg / 3));
        Point At(double deg, double r)
        {
            var (x, y) = WheelGeometry.PointOnCircle(deg, r);
            return new Point(c.X + x, c.Y + y);
        }
        ctx.BeginFigure(At(startDeg, InnerRadius), isFilled: true);
        for (var s = 0; s <= steps; s++) ctx.LineTo(At(startDeg + sweepDeg * s / steps, OuterRadius));
        for (var s = steps; s >= 0; s--) ctx.LineTo(At(startDeg + sweepDeg * s / steps, InnerRadius));
        ctx.EndFigure(isClosed: true);
        return g;
    }
}
