using Orbit.Core.Bridge;
using Orbit.Core.Input;
using Orbit.Core.Presets;
using Orbit.Core.Wheel;
using Xunit;

namespace Orbit.Core.Tests;

public class WheelGeometryTests
{
    [Theory]
    [InlineData(0, -100, 0)]   // straight up
    [InlineData(100, 0, 2)]    // right
    [InlineData(0, 100, 4)]    // down
    [InlineData(-100, 0, 6)]   // left
    [InlineData(70, -70, 1)]   // up-right diagonal
    [InlineData(-70, -70, 7)]  // up-left diagonal
    public void EightSlices_MapCompassDirections(double dx, double dy, int expected)
        => Assert.Equal(expected, WheelGeometry.HitTest(dx, dy, 8, 20));

    [Fact]
    public void InsideDeadZone_ReturnsNull()
        => Assert.Null(WheelGeometry.HitTest(5, 5, 8, 20));

    [Fact]
    public void FarOutsideRim_StillSelects()
        => Assert.Equal(2, WheelGeometry.HitTest(5000, 3, 8, 20));

    [Fact]
    public void SliceBoundary_JustLeftOfUp_IsSliceZero()
    {
        // 8 slices -> slice 0 spans -22.5..22.5 degrees.
        var (x, y) = WheelGeometry.PointOnCircle(-22.0, 100);
        Assert.Equal(0, WheelGeometry.HitTest(x, y, 8, 20));
        (x, y) = WheelGeometry.PointOnCircle(-23.0, 100);
        Assert.Equal(7, WheelGeometry.HitTest(x, y, 8, 20));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(12)]
    public void EverySliceCentre_HitsItself(int count)
    {
        for (var i = 0; i < count; i++)
        {
            var (start, sweep) = WheelGeometry.SliceArc(i, count);
            var (x, y) = WheelGeometry.PointOnCircle(start + sweep / 2, 100);
            Assert.Equal(i, WheelGeometry.HitTest(x, y, count, 20));
        }
    }

    [Fact]
    public void ClampCentre_PushesWheelInsideScreen()
    {
        var (x, y) = WheelGeometry.ClampCentre(5, 1075, 150, 0, 0, 1920, 1080);
        Assert.Equal(150, x);
        Assert.Equal(930, y);
    }
}
