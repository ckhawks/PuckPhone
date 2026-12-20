using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Small generated textures for gradients, since inline UI Toolkit styles have no gradient support.
// Cached by key and kept for the session.
public static class Textures
{
    static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

    public static void Reset()
    {
        Cleanup.DestroyTextures(cache);
    }

    public static StyleBackground Vertical(Color top, Color bottom)
    {
        string key = "v" + top + bottom;
        if (!cache.TryGetValue(key, out Texture2D texture))
        {
            texture = Make(4, 64);
            for (int y = 0; y < 64; y++)
            {
                Color c = Color.Lerp(bottom, top, y / 63f);
                for (int x = 0; x < 4; x++)
                {
                    texture.SetPixel(x, y, c);
                }
            }
            texture.Apply();
            cache[key] = texture;
        }
        return new StyleBackground(texture);
    }

    // Dark base with two soft colored glows, like a phone lock screen.
    public static StyleBackground Wallpaper(Color baseColor, Color glowA, Vector2 posA, Color glowB, Vector2 posB)
    {
        string key = "w" + baseColor + glowA + posA + glowB + posB;
        if (!cache.TryGetValue(key, out Texture2D texture))
        {
            const int w = 96;
            const int h = 192;
            texture = Make(w, h);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // posA and posB are in 0..1 with y down.
                    Vector2 p = new Vector2(x / (float)w, 1f - y / (float)h);
                    Vector2 aspect = new Vector2(1f, 2f);
                    float a = Glow(Vector2.Scale(p - posA, aspect).magnitude);
                    float b = Glow(Vector2.Scale(p - posB, aspect).magnitude);
                    Color c = baseColor;
                    c = Color.Lerp(c, glowA, a);
                    c = Color.Lerp(c, glowB, b);
                    c.a = 1f;
                    texture.SetPixel(x, y, c);
                }
            }
            texture.Apply();
            cache[key] = texture;
        }
        return new StyleBackground(texture);
    }

    static float Glow(float distance)
    {
        float t = Mathf.Clamp01(1f - distance / 1.1f);
        return t * t * (3f - 2f * t) * 0.9f;
    }

    static Texture2D Make(int width, int height)
    {
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        texture.hideFlags = HideFlags.HideAndDontSave;
        return texture;
    }
}
