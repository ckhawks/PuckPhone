using System;

namespace PuckPhone;

public enum PhotoFilter
{
    None,
    Mono,
    Noir,
    Warm,
    Cool,
    Vivid,
}

// Pure helpers for the Camera app (no Unity types, so they are unit tested).
// Pixel buffers are tightly packed RGBA bytes.
public static class PhotoMath
{
    public const float MIN_ZOOM = 0.5f;
    public const float MAX_ZOOM = 8f;

    // Field of view for a lens zoom: halves the view width at 2x, like a longer lens.
    public static float ZoomedFov(float fovDegrees, float zoom)
    {
        zoom = Math.Max(0.05f, zoom);
        double half = fovDegrees * Math.PI / 360.0;
        double zoomed = 2.0 * Math.Atan(Math.Tan(half) / zoom) * 180.0 / Math.PI;
        return (float)Math.Max(1.0, Math.Min(130.0, zoomed));
    }

    public static float ClampZoom(float zoom)
    {
        return Math.Max(MIN_ZOOM, Math.Min(MAX_ZOOM, zoom));
    }

    // "0.5", "1x", "2.7x": whole steps drop the decimal, like the iOS zoom pill.
    public static string ZoomLabel(float zoom)
    {
        float rounded = (float)Math.Round(zoom, 1);
        if (rounded < 1f)
        {
            return rounded.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).TrimStart('0');
        }
        if (Math.Abs(rounded - Math.Round(rounded)) < 0.05f)
        {
            return ((int)Math.Round(rounded)) + "x";
        }
        return rounded.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "x";
    }

    public static string FilterName(PhotoFilter filter)
    {
        return filter == PhotoFilter.None ? "Original" : filter.ToString();
    }

    // Timestamped and sortable, so newest-first is a reverse name sort.
    public static string PhotoName(DateTime local)
    {
        return "IMG_" + local.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture) + ".jpg";
    }

    public static void ApplyFilter(byte[] rgba, PhotoFilter filter)
    {
        if (filter == PhotoFilter.None)
        {
            return;
        }
        for (int i = 0; i + 3 < rgba.Length; i += 4)
        {
            float r = rgba[i];
            float g = rgba[i + 1];
            float b = rgba[i + 2];
            float luma = 0.299f * r + 0.587f * g + 0.114f * b;
            switch (filter)
            {
                case PhotoFilter.Mono:
                    r = g = b = luma;
                    break;
                case PhotoFilter.Noir:
                    // Gray with extra contrast around the midpoint.
                    float n = (luma - 128f) * 1.4f + 128f;
                    r = g = b = n;
                    break;
                case PhotoFilter.Warm:
                    r = r * 1.08f + 10f;
                    g = g * 1.02f + 3f;
                    b = b * 0.86f;
                    break;
                case PhotoFilter.Cool:
                    r = r * 0.9f;
                    g = g * 1.0f + 2f;
                    b = b * 1.08f + 10f;
                    break;
                case PhotoFilter.Vivid:
                    r = luma + (r - luma) * 1.4f;
                    g = luma + (g - luma) * 1.4f;
                    b = luma + (b - luma) * 1.4f;
                    break;
            }
            rgba[i] = ToByte(r);
            rgba[i + 1] = ToByte(g);
            rgba[i + 2] = ToByte(b);
        }
    }

    // The largest size with the same shape that fits the box, without enlarging.
    public static (int width, int height) FitInside(int width, int height, int maxWidth, int maxHeight)
    {
        double scale = Math.Min(1.0, Math.Min((double)maxWidth / width, (double)maxHeight / height));
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    // Box-filter downscale by averaging each destination pixel's source block.
    public static byte[] Downscale(byte[] rgba, int width, int height, int toWidth, int toHeight)
    {
        byte[] result = new byte[toWidth * toHeight * 4];
        for (int y = 0; y < toHeight; y++)
        {
            int y0 = y * height / toHeight;
            int y1 = Math.Max(y0 + 1, (y + 1) * height / toHeight);
            for (int x = 0; x < toWidth; x++)
            {
                int x0 = x * width / toWidth;
                int x1 = Math.Max(x0 + 1, (x + 1) * width / toWidth);
                int r = 0;
                int g = 0;
                int b = 0;
                int a = 0;
                int count = 0;
                for (int sy = y0; sy < y1; sy++)
                {
                    int row = sy * width;
                    for (int sx = x0; sx < x1; sx++)
                    {
                        int s = (row + sx) * 4;
                        r += rgba[s];
                        g += rgba[s + 1];
                        b += rgba[s + 2];
                        a += rgba[s + 3];
                        count++;
                    }
                }
                int d = (y * toWidth + x) * 4;
                result[d] = (byte)(r / count);
                result[d + 1] = (byte)(g / count);
                result[d + 2] = (byte)(b / count);
                result[d + 3] = (byte)(a / count);
            }
        }
        return result;
    }

    static byte ToByte(float value)
    {
        return (byte)(value < 0f ? 0 : value > 255f ? 255 : value + 0.5f);
    }
}
