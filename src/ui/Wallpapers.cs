using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Procedural home screen wallpapers for the themes. Each is drawn once per session.
// Shapes are worked out per pixel in a 1 x 2 space (x across, y down), like a portrait screen.
public static class Wallpapers
{
    const int W = 160;
    const int H = 320;
    static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

    public static void Reset()
    {
        Cleanup.DestroyTextures(cache);
    }

    static StyleBackground Draw(string key, Func<float, float, Color> shade)
    {
        if (!cache.TryGetValue(key, out Texture2D texture))
        {
            texture = new Texture2D(W, H, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.hideFlags = HideFlags.HideAndDontSave;
            Color32[] pixels = new Color32[W * H];
            for (int py = 0; py < H; py++)
            {
                for (int px = 0; px < W; px++)
                {
                    float x = (px + 0.5f) / W;
                    float y = (py + 0.5f) / H * 2f;
                    Color c = shade(x, y);
                    c.a = 1f;
                    // Texture rows start at the bottom.
                    pixels[(H - 1 - py) * W + px] = c;
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            cache[key] = texture;
        }
        return new StyleBackground(texture);
    }

    // Antialiased coverage of a band of the given half width around distance zero.
    static float Line(float distance, float halfWidth)
    {
        const float soft = 1f / W;
        return Mathf.Clamp01((halfWidth - Mathf.Abs(distance)) / soft + 0.5f);
    }

    static float Fill(float signedDistance)
    {
        const float soft = 1f / W;
        return Mathf.Clamp01(-signedDistance / soft + 0.5f);
    }

    static float Circle(float x, float y, float cx, float cy)
    {
        return Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
    }

    // Top-down hockey rink: red center and goal lines, blue lines, faceoff circles and creases.
    public static StyleBackground Rink()
    {
        Color ice = Ui.Hex("#eef4f9");
        Color red = Ui.Hex("#d62839");
        Color blue = Ui.Hex("#1f4fbf");
        Color crease = Ui.Hex("#8fc3ff");
        Color boards = Ui.Hex("#f6c945");
        Color outside = Ui.Hex("#2a2f38");
        float[] goals = { 0.16f, 1.84f };
        float[] sides = { 0.25f, 0.75f };
        float[] endZones = { 0.42f, 1.58f };
        float[] neutral = { 0.8f, 1.2f };
        return Draw("rink", (x, y) =>
        {
            // Skate scratches keep the ice from looking like a sheet of paper.
            float grain = Mathf.PerlinNoise(x * 40f, y * 6f) * 0.05f;
            Color c = Color.Lerp(ice, Ui.Hex("#c9dbea"), grain * 2f);
            // Rounded boards around the edge.
            float inset = 0.035f;
            float corner = 0.28f;
            float dx = Mathf.Max(Mathf.Abs(x - 0.5f) - (0.5f - inset - corner), 0f);
            float dy = Mathf.Max(Mathf.Abs(y - 1f) - (1f - inset - corner), 0f);
            float board = Mathf.Sqrt(dx * dx + dy * dy) - corner;
            if (board > 0.024f)
            {
                return outside;
            }

            // Creases sit inside the goal lines and open toward center ice.
            foreach (float goal in goals)
            {
                float inward = goal < 1f ? y - goal : goal - y;
                float r = Circle(x, y, 0.5f, goal);
                if (inward > 0f)
                {
                    c = Color.Lerp(c, crease, Fill(r - 0.1f) * 0.8f);
                    c = Color.Lerp(c, red, Line(r - 0.1f, 0.004f));
                }
                c = Color.Lerp(c, red, Line(y - goal, 0.004f) * Fill(Mathf.Abs(x - 0.5f) - 0.44f));
            }

            // Blue lines, then the center line on top.
            c = Color.Lerp(c, blue, Line(y - 0.68f, 0.014f));
            c = Color.Lerp(c, blue, Line(y - 1.32f, 0.014f));
            c = Color.Lerp(c, red, Line(y - 1f, 0.011f));

            // Center faceoff circle and dot.
            float center = Circle(x, y, 0.5f, 1f);
            c = Color.Lerp(c, blue, Line(center - 0.2f, 0.005f));
            c = Color.Lerp(c, blue, Fill(center - 0.018f));

            // End zone circles and the neutral zone dots.
            foreach (float cy in endZones)
            {
                foreach (float cx in sides)
                {
                    float d = Circle(x, y, cx, cy);
                    c = Color.Lerp(c, red, Line(d - 0.14f, 0.004f));
                    c = Color.Lerp(c, red, Fill(d - 0.016f));
                }
            }
            foreach (float cy in neutral)
            {
                foreach (float cx in sides)
                {
                    c = Color.Lerp(c, red, Fill(Circle(x, y, cx, cy) - 0.014f));
                }
            }
            // Boards last, so the lines stop at them.
            return Color.Lerp(c, boards, Fill(-board) * Line(board - 0.012f, 0.012f));
        });
    }

    // Referee jersey: black and white vertical stripes with an orange armband.
    public static StyleBackground Stripes()
    {
        Color black = Ui.Hex("#151515");
        Color white = Ui.Hex("#ececec");
        Color band = Ui.Hex("#ff6a00");
        return Draw("stripes", (x, y) =>
        {
            float stripe = Mathf.Repeat(x * 6f, 1f);
            // Soft edges so the stripes don't shimmer when scaled.
            float t = Mathf.Clamp01((Mathf.Abs(stripe - 0.5f) - 0.25f) * 40f + 0.5f);
            Color c = Color.Lerp(white, black, t);
            // Cloth folds.
            float fold = Mathf.PerlinNoise(x * 3f, y * 1.5f);
            c = Color.Lerp(c, Color.black, (fold - 0.4f) * 0.25f);
            c = Color.Lerp(c, band, Fill(Mathf.Abs(y - 1.45f) - 0.07f));
            return c;
        });
    }

    // A slice of toast with a pat of butter on a warm kitchen background.
    public static StyleBackground Toast()
    {
        Color top = Ui.Hex("#ffb347");
        Color bottom = Ui.Hex("#d9480f");
        Color crust = Ui.Hex("#8a4a1c");
        Color bread = Ui.Hex("#e9b86a");
        Color toasted = Ui.Hex("#c9853c");
        Color butter = Ui.Hex("#fff1a1");
        return Draw("toast", (x, y) =>
        {
            Color c = Color.Lerp(top, bottom, y / 2f);
            // Drop shadow, then the slice over it.
            c = Color.Lerp(c, Color.black, Fill(Slice(x - 0.02f, y - 0.035f)) * 0.25f);
            float slice = Slice(x, y);
            if (slice > 0.01f)
            {
                return c;
            }
            float brown = Mathf.PerlinNoise(x * 9f, y * 9f);
            Color middle = Color.Lerp(bread, toasted, brown * 0.9f);
            Color toast = Color.Lerp(crust, middle, Fill(slice + 0.04f));
            // Butter on a tilted square.
            float bx = x - 0.52f;
            float by = y - 1.22f;
            float rx = bx * 0.92f - by * 0.39f;
            float ry = bx * 0.39f + by * 0.92f;
            float pat = RoundBox(rx, ry, 0.08f, 0.08f, 0.02f);
            toast = Color.Lerp(toast, Color.Lerp(butter, Color.white, Fill(pat + 0.05f) * 0.4f), Fill(pat));
            return Color.Lerp(c, toast, Fill(slice));
        });
    }

    // Dot matrix display, lit pixels in a slow diagonal wave.
    public static StyleBackground Lcd()
    {
        Color dark = Ui.Hex("#306230");
        Color mid = Ui.Hex("#8bac0f");
        Color light = Ui.Hex("#9bbc0f");
        return Draw("lcd", (x, y) =>
        {
            const float cell = 1f / 40f;
            float cx = Mathf.Repeat(x, cell) / cell;
            float cy = Mathf.Repeat(y, cell) / cell;
            bool gap = cx > 0.85f || cy > 0.85f;
            float wave = Mathf.Sin((x + y * 0.5f) * 9f) * 0.5f + 0.5f;
            float col = Mathf.Floor(x / cell);
            float row = Mathf.Floor(y / cell);
            float noise = Mathf.PerlinNoise(col * 0.3f, row * 0.3f);
            Color dot = Color.Lerp(light, mid, Mathf.Clamp01(wave * 0.6f + noise * 0.4f));
            // A big puck in the middle, drawn in dark pixels.
            float puck = RoundBox(Mathf.Floor(x / cell) * cell - 0.5f, Mathf.Floor(y / cell) * cell - 1.1f, 0.2f, 0.07f, 0.07f);
            if (puck < 0f)
            {
                dot = dark;
            }
            return gap ? Color.Lerp(dot, light, 0.6f) : dot;
        });
    }

    // Pink with floating bubbles.
    public static StyleBackground Bubbles()
    {
        Color top = Ui.Hex("#ff8cc6");
        Color bottom = Ui.Hex("#7b2cbf");
        Vector3[] bubbles =
        {
            new Vector3(0.2f, 0.3f, 0.12f),
            new Vector3(0.78f, 0.55f, 0.18f),
            new Vector3(0.35f, 1.05f, 0.09f),
            new Vector3(0.7f, 1.4f, 0.14f),
            new Vector3(0.18f, 1.75f, 0.16f),
            new Vector3(0.88f, 1.9f, 0.07f),
            new Vector3(0.55f, 0.15f, 0.05f),
        };
        return Draw("bubbles", (x, y) =>
        {
            Color c = Color.Lerp(top, bottom, y / 2f);
            foreach (Vector3 b in bubbles)
            {
                float d = Circle(x, y, b.x, b.y) - b.z;
                c = Color.Lerp(c, Color.white, Fill(d) * 0.18f);
                c = Color.Lerp(c, Color.white, Line(d + 0.006f, 0.005f) * 0.5f);
                // Shine in the upper left.
                float shine = Circle(x, y, b.x - b.z * 0.4f, b.y - b.z * 0.4f) - b.z * 0.22f;
                c = Color.Lerp(c, Color.white, Fill(shine) * 0.55f);
            }
            return c;
        });
    }

    // Bread outline: a rounded body with two bumps on top.
    static float Slice(float x, float y)
    {
        float body = RoundBox(x - 0.5f, y - 1.3f, 0.3f, 0.3f, 0.06f);
        float bumpA = Circle(x, y, 0.34f, 0.98f) - 0.17f;
        float bumpB = Circle(x, y, 0.66f, 0.98f) - 0.17f;
        return Mathf.Min(body, Mathf.Min(bumpA, bumpB));
    }

    static float RoundBox(float x, float y, float halfW, float halfH, float radius)
    {
        float qx = Mathf.Abs(x) - halfW + radius;
        float qy = Mathf.Abs(y) - halfH + radius;
        float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
        return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
    }
}
