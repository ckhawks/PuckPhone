using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Painter2D path helpers shared by the games. Each one starts a new path; the caller fills or strokes.
public static class Paint
{
    // Bezier handle length for a quarter circle.
    const float KAPPA = 0.5523f;

    public static void Circle(Painter2D p, Vector2 center, float radius)
    {
        p.BeginPath();
        p.Arc(center, radius, Angle.Degrees(0), Angle.Degrees(360));
        p.ClosePath();
    }

    public static void Ellipse(Painter2D p, Vector2 c, float rx, float ry)
    {
        float kx = rx * KAPPA;
        float ky = ry * KAPPA;
        p.BeginPath();
        p.MoveTo(new Vector2(c.x - rx, c.y));
        p.BezierCurveTo(new Vector2(c.x - rx, c.y - ky), new Vector2(c.x - kx, c.y - ry), new Vector2(c.x, c.y - ry));
        p.BezierCurveTo(new Vector2(c.x + kx, c.y - ry), new Vector2(c.x + rx, c.y - ky), new Vector2(c.x + rx, c.y));
        p.BezierCurveTo(new Vector2(c.x + rx, c.y + ky), new Vector2(c.x + kx, c.y + ry), new Vector2(c.x, c.y + ry));
        p.BezierCurveTo(new Vector2(c.x - kx, c.y + ry), new Vector2(c.x - rx, c.y + ky), new Vector2(c.x - rx, c.y));
        p.ClosePath();
    }

    public static void Quad(Painter2D p, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        p.BeginPath();
        p.MoveTo(a);
        p.LineTo(b);
        p.LineTo(c);
        p.LineTo(d);
        p.ClosePath();
    }

    public static void FillQuad(Painter2D p, Color color, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        p.fillColor = color;
        Quad(p, a, b, c, d);
        p.Fill();
    }

    public static void RoundRect(Painter2D p, float x, float y, float w, float h, float r)
    {
        r = Mathf.Min(r, Mathf.Min(w, h) / 2);
        p.BeginPath();
        if (r <= 0.5f)
        {
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + w, y));
            p.LineTo(new Vector2(x + w, y + h));
            p.LineTo(new Vector2(x, y + h));
            p.ClosePath();
            return;
        }
        p.MoveTo(new Vector2(x + r, y));
        p.LineTo(new Vector2(x + w - r, y));
        p.ArcTo(new Vector2(x + w, y), new Vector2(x + w, y + r), r);
        p.LineTo(new Vector2(x + w, y + h - r));
        p.ArcTo(new Vector2(x + w, y + h), new Vector2(x + w - r, y + h), r);
        p.LineTo(new Vector2(x + r, y + h));
        p.ArcTo(new Vector2(x, y + h), new Vector2(x, y + h - r), r);
        p.LineTo(new Vector2(x, y + r));
        p.ArcTo(new Vector2(x, y), new Vector2(x + r, y), r);
        p.ClosePath();
    }

    public static Color Alpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    // Floating "+10" style text that rises and fades, then removes itself.
    public static void Popup(VisualElement parent, string text, Vector2 at, Color color, float size = 15)
    {
        Label label = Ui.Label(text, size, color, FontStyle.Bold);
        label.style.position = Position.Absolute;
        label.style.left = at.x - 20;
        label.style.top = at.y - 10;
        label.style.width = 40;
        label.style.unityTextAlign = TextAnchor.MiddleCenter;
        label.style.overflow = Overflow.Visible;
        parent.Add(label);
        var animation = label.experimental.animation.Start(0f, 1f, 650, (target, t) =>
        {
            float ease = 1f - (1f - t) * (1f - t);
            target.style.translate = new Translate(0, -34f * ease);
            float scale = t < 0.15f ? Mathf.Lerp(0.6f, 1.25f, t / 0.15f) : Mathf.Lerp(1.25f, 1f, (t - 0.15f) / 0.85f);
            target.style.scale = new Scale(new Vector2(scale, scale));
            target.style.opacity = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
        });
        animation.easingCurve = x => x;
        animation.OnCompleted(() => label.RemoveFromHierarchy());
    }

    // A quick scale bump, for a score label that just changed.
    public static void Bump(VisualElement element, float amount = 0.25f)
    {
        var animation = element.experimental.animation.Start(0f, 1f, 220, (target, t) =>
        {
            float scale = 1f + amount * Mathf.Sin(Mathf.PI * t);
            target.style.scale = new Scale(new Vector2(scale, scale));
        });
        animation.easingCurve = x => x;
    }
}
