namespace Orbit.Spikes.Core;

/// <summary>
/// Pure math for the radial wheel. Slice 0 is centred at 12 o'clock and slices
/// run clockwise. Coordinates are screen-style: +x right, +y down.
/// </summary>
public static class WheelGeometry
{
    /// <summary>Angle in degrees, clockwise from straight up, in [0, 360).</summary>
    public static double AngleFromUp(double dx, double dy)
    {
        var deg = Math.Atan2(dx, -dy) * 180.0 / Math.PI;
        return deg < 0 ? deg + 360.0 : deg;
    }

    /// <summary>
    /// Returns the slice under the offset (dx, dy) from the wheel centre, or
    /// null when the pointer is inside the dead zone (which means "cancel").
    /// There is no outer limit: flicking past the rim still selects the slice.
    /// </summary>
    public static int? HitTest(double dx, double dy, int sliceCount, double deadZoneRadius)
    {
        if (sliceCount < 1) throw new ArgumentOutOfRangeException(nameof(sliceCount));
        if (Math.Sqrt(dx * dx + dy * dy) < deadZoneRadius) return null;

        var sliceAngle = 360.0 / sliceCount;
        var shifted = AngleFromUp(dx, dy) + sliceAngle / 2.0;
        return (int)Math.Floor(shifted / sliceAngle) % sliceCount;
    }

    /// <summary>Start and sweep (degrees, clockwise from up) of a slice, for drawing.</summary>
    public static (double Start, double Sweep) SliceArc(int index, int sliceCount)
    {
        var sweep = 360.0 / sliceCount;
        var start = index * sweep - sweep / 2.0;
        if (start < 0) start += 360.0;
        return (start, sweep);
    }

    /// <summary>Converts an angle (clockwise from up) and radius to an offset from centre.</summary>
    public static (double X, double Y) PointOnCircle(double angleFromUpDeg, double radius)
    {
        var rad = angleFromUpDeg * Math.PI / 180.0;
        return (Math.Sin(rad) * radius, -Math.Cos(rad) * radius);
    }

    /// <summary>
    /// Keeps a wheel of the given radius fully inside a screen rectangle by
    /// moving its centre inwards. All values are in the same unit (pixels).
    /// </summary>
    public static (double X, double Y) ClampCentre(
        double x, double y, double radius,
        double left, double top, double right, double bottom)
    {
        var cx = Math.Clamp(x, left + radius, Math.Max(left + radius, right - radius));
        var cy = Math.Clamp(y, top + radius, Math.Max(top + radius, bottom - radius));
        return (cx, cy);
    }
}
