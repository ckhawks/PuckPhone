using System;
using PuckPhone;
using Xunit;

public class PhotoMathTests
{
    [Fact]
    public void ZoomOneKeepsFov()
    {
        Assert.Equal(60f, PhotoMath.ZoomedFov(60f, 1f), 3);
    }

    [Fact]
    public void ZoomTwoHalvesViewWidth()
    {
        float fov = PhotoMath.ZoomedFov(60f, 2f);
        double ratio = Math.Tan(fov * Math.PI / 360.0) / Math.Tan(30.0 * Math.PI / 180.0);
        Assert.Equal(0.5, ratio, 3);
    }

    [Fact]
    public void WideZoomIsCapped()
    {
        Assert.True(PhotoMath.ZoomedFov(100f, 0.5f) <= 130f);
    }

    [Theory]
    [InlineData(1f, "1x")]
    [InlineData(2f, "2x")]
    [InlineData(2.74f, "2.7x")]
    [InlineData(0.5f, ".5")]
    [InlineData(8f, "8x")]
    public void ZoomLabels(float zoom, string expected)
    {
        Assert.Equal(expected, PhotoMath.ZoomLabel(zoom));
    }

    [Fact]
    public void ClampsZoom()
    {
        Assert.Equal(PhotoMath.MIN_ZOOM, PhotoMath.ClampZoom(0.1f));
        Assert.Equal(PhotoMath.MAX_ZOOM, PhotoMath.ClampZoom(40f));
    }

    [Fact]
    public void PhotoNamesSortByTime()
    {
        string earlier = PhotoMath.PhotoName(new DateTime(2026, 1, 2, 3, 4, 5, 6));
        string later = PhotoMath.PhotoName(new DateTime(2026, 1, 2, 3, 4, 5, 7));
        Assert.Equal("IMG_20260102_030405_006.jpg", earlier);
        Assert.True(string.CompareOrdinal(earlier, later) < 0);
    }

    [Fact]
    public void MonoMakesGray()
    {
        byte[] pixel = { 200, 100, 50, 255 };
        PhotoMath.ApplyFilter(pixel, PhotoFilter.Mono);
        Assert.Equal(pixel[0], pixel[1]);
        Assert.Equal(pixel[1], pixel[2]);
        Assert.Equal(255, pixel[3]);
    }

    [Fact]
    public void WarmRaisesRedLowersBlue()
    {
        byte[] pixel = { 100, 100, 100, 255 };
        PhotoMath.ApplyFilter(pixel, PhotoFilter.Warm);
        Assert.True(pixel[0] > 100);
        Assert.True(pixel[2] < 100);
    }

    [Fact]
    public void FiltersClampToByteRange()
    {
        byte[] pixel = { 255, 0, 255, 255 };
        PhotoMath.ApplyFilter(pixel, PhotoFilter.Vivid);
        Assert.Equal(255, pixel[0]);
        Assert.Equal(0, pixel[1]);
    }

    [Fact]
    public void DownscaleAverages()
    {
        // 2x2 to 1x1: the average of four pixels.
        byte[] source =
        {
            0, 0, 0, 255,
            100, 100, 100, 255,
            200, 200, 200, 255,
            100, 100, 100, 255,
        };
        byte[] result = PhotoMath.Downscale(source, 2, 2, 1, 1);
        Assert.Equal(4, result.Length);
        Assert.Equal(100, result[0]);
        Assert.Equal(255, result[3]);
    }

    [Theory]
    // A camera photo fills a story exactly.
    [InlineData(960, 1280, 360, 480)]
    // A wide screenshot keeps its shape.
    [InlineData(1920, 1080, 360, 202)]
    // Small images are not enlarged.
    [InlineData(100, 50, 100, 50)]
    // Extreme shapes never round to nothing.
    [InlineData(4000, 2, 360, 1)]
    public void FitInsideKeepsShape(int width, int height, int toWidth, int toHeight)
    {
        Assert.Equal((toWidth, toHeight), PhotoMath.FitInside(width, height, 360, 480));
    }
}
