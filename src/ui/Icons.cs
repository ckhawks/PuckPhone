using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

public enum Glyph
{
    Chat,
    Video,
    Person,
    Camera,
    Pin,
    Gear,
    Clock,
    Plus,
    HangUp,
    Answer,
    Swap,
    Mic,
    Game,
    Moon,
    Bank,
    Piano,
    Smile,
    Heart,
    Cross,
    Cart,
    Zamboni,
    Trail,
    Chess,
    Bell,
    Speaker,
    Phone,
    Keyboard,
    Block,
    Photo,
    Palette,
    Wave,
    Send,
}

// Vector glyphs drawn with Painter2D in a 24x24 box, scaled to the element size.
public static class Icons
{
    public static VisualElement Make(Glyph glyph, float size, Color color)
    {
        VisualElement element = Ui.Box();
        Ui.Size(element, size, size);
        element.generateVisualContent += context => Draw(context.painter2D, glyph, size / 24f, color);
        return element;
    }

    static Vector2 P(float x, float y, float s) => new Vector2(x * s, y * s);

    static void Draw(Painter2D p, Glyph glyph, float s, Color color)
    {
        p.fillColor = color;
        p.strokeColor = color;
        p.lineWidth = 2f * s;
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;
        switch (glyph)
        {
            case Glyph.Chat:
                RoundRect(p, 2, 3.5f, 20, 14, 6, s);
                p.Fill();
                p.BeginPath();
                p.MoveTo(P(5, 15, s));
                p.LineTo(P(4, 21, s));
                p.LineTo(P(11, 16, s));
                p.ClosePath();
                p.Fill();
                break;
            case Glyph.Video:
                RoundRect(p, 2, 6, 14, 12, 3, s);
                p.Fill();
                p.BeginPath();
                p.MoveTo(P(17, 10.5f, s));
                p.LineTo(P(22, 7, s));
                p.LineTo(P(22, 17, s));
                p.LineTo(P(17, 13.5f, s));
                p.ClosePath();
                p.Fill();
                break;
            case Glyph.Person:
                Circle(p, 12, 8, 4.5f, s);
                p.Fill();
                p.BeginPath();
                p.MoveTo(P(3.5f, 21, s));
                p.BezierCurveTo(P(3.5f, 14, s), P(20.5f, 14, s), P(20.5f, 21, s));
                p.ClosePath();
                p.Fill();
                break;
            case Glyph.Camera:
                RoundRect(p, 2, 7, 20, 14, 3, s);
                p.Fill();
                RoundRect(p, 8, 4, 8, 5, 1.5f, s);
                p.Fill();
                p.fillColor = new Color(0.12f, 0.12f, 0.14f, 1f);
                Circle(p, 12, 14, 4, s);
                p.Fill();
                break;
            case Glyph.Pin:
                p.BeginPath();
                p.Arc(P(12, 9, s), 6.5f * s, Angle.Degrees(150), Angle.Degrees(390));
                p.LineTo(P(12, 22, s));
                p.ClosePath();
                p.Fill();
                p.fillColor = new Color(0.15f, 0.39f, 0.92f, 1f);
                Circle(p, 12, 9, 2.6f, s);
                p.Fill();
                break;
            case Glyph.Gear:
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    p.lineWidth = 3.4f * s;
                    p.BeginPath();
                    p.MoveTo(P(12 + dir.x * 6, 12 + dir.y * 6, s));
                    p.LineTo(P(12 + dir.x * 9.5f, 12 + dir.y * 9.5f, s));
                    p.Stroke();
                }
                Circle(p, 12, 12, 7, s);
                p.Fill();
                p.fillColor = new Color(0.36f, 0.39f, 0.45f, 1f);
                Circle(p, 12, 12, 3, s);
                p.Fill();
                break;
            case Glyph.Clock:
                p.lineWidth = 2.2f * s;
                Circle(p, 12, 12, 8.5f, s);
                p.Stroke();
                p.BeginPath();
                p.MoveTo(P(12, 7, s));
                p.LineTo(P(12, 12, s));
                p.LineTo(P(15.5f, 14, s));
                p.Stroke();
                break;
            case Glyph.Plus:
                p.lineWidth = 2.4f * s;
                p.BeginPath();
                p.MoveTo(P(12, 5, s));
                p.LineTo(P(12, 19, s));
                p.MoveTo(P(5, 12, s));
                p.LineTo(P(19, 12, s));
                p.Stroke();
                break;
            case Glyph.HangUp:
            case Glyph.Answer:
                Handset(p, s, glyph == Glyph.HangUp);
                break;
            case Glyph.Swap:
                RoundRect(p, 3, 7, 18, 13, 3, s);
                p.Fill();
                RoundRect(p, 8.5f, 4.5f, 7, 4, 1.2f, s);
                p.Fill();
                p.strokeColor = new Color(0.2f, 0.2f, 0.24f, 1f);
                p.lineWidth = 1.6f * s;
                p.BeginPath();
                p.Arc(P(12, 13.5f, s), 3.4f * s, Angle.Degrees(200), Angle.Degrees(500));
                p.Stroke();
                break;
            case Glyph.Game:
                // A controller: body, d-pad and two buttons.
                RoundRect(p, 2, 7, 20, 11, 5.5f, s);
                p.Fill();
                p.fillColor = new Color(0.12f, 0.12f, 0.16f, 1f);
                RoundRect(p, 5.5f, 11.5f, 6, 2, 0.8f, s);
                p.Fill();
                RoundRect(p, 7.5f, 9.5f, 2, 6, 0.8f, s);
                p.Fill();
                Circle(p, 16, 11, 1.4f, s);
                p.Fill();
                Circle(p, 18.5f, 13.8f, 1.4f, s);
                p.Fill();
                break;
            case Glyph.Smile:
                p.lineWidth = 2.2f * s;
                Circle(p, 12, 12, 9, s);
                p.Stroke();
                Circle(p, 9, 10, 1.4f, s);
                p.Fill();
                Circle(p, 15, 10, 1.4f, s);
                p.Fill();
                p.BeginPath();
                p.Arc(P(12, 12.5f, s), 5 * s, Angle.Degrees(25), Angle.Degrees(155));
                p.Stroke();
                break;
            case Glyph.Piano:
                // Keyboard: white body with three black keys.
                p.fillColor = new Color(0.15f, 0.15f, 0.18f, 1f);
                RoundRect(p, 2.5f, 5, 19, 14, 2, s);
                p.Fill();
                p.fillColor = Color.white;
                for (int i = 0; i < 4; i++)
                {
                    RoundRect(p, 3.5f + i * 4.4f, 6, 3.9f, 12, 0.8f, s);
                    p.Fill();
                }
                p.fillColor = new Color(0.15f, 0.15f, 0.18f, 1f);
                for (int i = 0; i < 3; i++)
                {
                    RoundRect(p, 6.6f + i * 4.4f, 6, 2.2f, 7, 0.5f, s);
                    p.Fill();
                }
                break;
            case Glyph.Heart:
                p.BeginPath();
                p.MoveTo(P(12, 20.5f, s));
                p.BezierCurveTo(P(5, 15.5f, s), P(2, 12, s), P(2, 8.2f, s));
                p.BezierCurveTo(P(2, 5, s), P(4.5f, 3, s), P(7.2f, 3, s));
                p.BezierCurveTo(P(9.2f, 3, s), P(11, 4.2f, s), P(12, 6, s));
                p.BezierCurveTo(P(13, 4.2f, s), P(14.8f, 3, s), P(16.8f, 3, s));
                p.BezierCurveTo(P(19.5f, 3, s), P(22, 5, s), P(22, 8.2f, s));
                p.BezierCurveTo(P(22, 12, s), P(19, 15.5f, s), P(12, 20.5f, s));
                p.ClosePath();
                p.Fill();
                break;
            case Glyph.Cross:
                p.lineWidth = 3f * s;
                p.BeginPath();
                p.MoveTo(P(5.5f, 5.5f, s));
                p.LineTo(P(18.5f, 18.5f, s));
                p.MoveTo(P(18.5f, 5.5f, s));
                p.LineTo(P(5.5f, 18.5f, s));
                p.Stroke();
                break;
            case Glyph.Bank:
                // Roof, three columns, base.
                p.BeginPath();
                p.MoveTo(P(12, 2.5f, s));
                p.LineTo(P(22, 8, s));
                p.LineTo(P(2, 8, s));
                p.ClosePath();
                p.Fill();
                for (int i = 0; i < 3; i++)
                {
                    RoundRect(p, 4.5f + i * 6, 9.5f, 3, 8.5f, 0.6f, s);
                    p.Fill();
                }
                RoundRect(p, 2, 19, 20, 2.5f, 0.8f, s);
                p.Fill();
                break;
            case Glyph.Moon:
                // Crescent: the outer circle's arc, then back along a smaller offset circle.
                p.BeginPath();
                p.Arc(P(12, 12, s), 9 * s, Angle.Degrees(5.7f), Angle.Degrees(264.3f));
                p.Arc(P(15.5f, 8.5f, s), 7 * s, Angle.Degrees(231.2f), Angle.Degrees(38.8f), ArcDirection.CounterClockwise);
                p.ClosePath();
                p.Fill();
                break;
            case Glyph.Bell:
                p.BeginPath();
                p.MoveTo(P(4, 17, s));
                p.BezierCurveTo(P(7, 14.5f, s), P(6, 11, s), P(6.5f, 9, s));
                p.BezierCurveTo(P(7.5f, 2.5f, s), P(16.5f, 2.5f, s), P(17.5f, 9, s));
                p.BezierCurveTo(P(18, 11, s), P(17, 14.5f, s), P(20, 17, s));
                p.ClosePath();
                p.Fill();
                Circle(p, 12, 19, 2.2f, s);
                p.Fill();
                break;
            case Glyph.Speaker:
                p.BeginPath();
                p.MoveTo(P(3, 9, s));
                p.LineTo(P(7, 9, s));
                p.LineTo(P(12, 4.5f, s));
                p.LineTo(P(12, 19.5f, s));
                p.LineTo(P(7, 15, s));
                p.LineTo(P(3, 15, s));
                p.ClosePath();
                p.Fill();
                foreach (float r in new[] { 4f, 8f })
                {
                    p.BeginPath();
                    p.Arc(P(12.5f, 12, s), r * s, Angle.Degrees(-42), Angle.Degrees(42));
                    p.Stroke();
                }
                break;
            case Glyph.Phone:
                RoundRect(p, 6.5f, 2.5f, 11, 19, 2.6f, s);
                p.Stroke();
                p.BeginPath();
                p.MoveTo(P(10.5f, 18, s));
                p.LineTo(P(13.5f, 18, s));
                p.Stroke();
                break;
            case Glyph.Keyboard:
                RoundRect(p, 2, 6, 20, 13, 2.5f, s);
                p.Stroke();
                foreach (float x in new[] { 6.5f, 10.2f, 13.9f, 17.5f })
                {
                    Circle(p, x, 10, 1.1f, s);
                    p.Fill();
                }
                p.BeginPath();
                p.MoveTo(P(8, 15, s));
                p.LineTo(P(16, 15, s));
                p.Stroke();
                break;
            case Glyph.Block:
                Circle(p, 12, 12, 8.5f, s);
                p.Stroke();
                p.BeginPath();
                p.MoveTo(P(6, 6, s));
                p.LineTo(P(18, 18, s));
                p.Stroke();
                break;
            case Glyph.Photo:
                RoundRect(p, 2.5f, 4.5f, 19, 15, 3, s);
                p.Stroke();
                Circle(p, 8, 9.5f, 1.8f, s);
                p.Fill();
                p.BeginPath();
                p.MoveTo(P(4, 18, s));
                p.LineTo(P(9.5f, 13, s));
                p.LineTo(P(12.5f, 15.5f, s));
                p.LineTo(P(16, 11, s));
                p.LineTo(P(20.5f, 16, s));
                p.LineTo(P(20.5f, 18, s));
                p.ClosePath();
                p.Fill();
                break;
            case Glyph.Palette:
                // A drop, half filled.
                p.BeginPath();
                p.MoveTo(P(12, 2.5f, s));
                p.BezierCurveTo(P(16, 7.5f, s), P(19, 11, s), P(19, 14.5f, s));
                p.BezierCurveTo(P(19, 23.5f, s), P(5, 23.5f, s), P(5, 14.5f, s));
                p.BezierCurveTo(P(5, 11, s), P(8, 7.5f, s), P(12, 2.5f, s));
                p.ClosePath();
                p.Stroke();
                p.BeginPath();
                p.MoveTo(P(12, 4, s));
                p.BezierCurveTo(P(8, 9, s), P(5.5f, 11.5f, s), P(5.5f, 14.5f, s));
                p.BezierCurveTo(P(5.5f, 18.5f, s), P(8.5f, 21, s), P(12, 21, s));
                p.ClosePath();
                p.Fill();
                break;
            case Glyph.Wave:
                foreach ((float x, float h) in new[] { (4f, 3f), (8f, 7f), (12f, 9f), (16f, 5.5f), (20f, 2.5f) })
                {
                    p.BeginPath();
                    p.MoveTo(P(x, 12 - h, s));
                    p.LineTo(P(x, 12 + h, s));
                    p.Stroke();
                }
                break;
            case Glyph.Send:
                p.lineWidth = 2.6f * s;
                p.BeginPath();
                p.MoveTo(P(12, 19, s));
                p.LineTo(P(12, 5.5f, s));
                p.MoveTo(P(6, 11.5f, s));
                p.LineTo(P(12, 5.5f, s));
                p.LineTo(P(18, 11.5f, s));
                p.Stroke();
                break;
            case Glyph.Zamboni:
                // Body, cab with a window, front blade and two wheels.
                RoundRect(p, 2, 9, 17, 8.5f, 2, s);
                p.Fill();
                RoundRect(p, 10, 3.5f, 8, 7, 1.5f, s);
                p.Fill();
                RoundRect(p, 19.5f, 12.5f, 2.5f, 5, 0.8f, s);
                p.Fill();
                p.fillColor = new Color(0, 0, 0, 0.35f);
                RoundRect(p, 11.5f, 5, 5, 3.5f, 0.8f, s);
                p.Fill();
                Circle(p, 6.5f, 18.5f, 3, s);
                p.Fill();
                Circle(p, 15.5f, 18.5f, 3, s);
                p.Fill();
                p.fillColor = color;
                Circle(p, 6.5f, 18.5f, 1.2f, s);
                p.Fill();
                Circle(p, 15.5f, 18.5f, 1.2f, s);
                p.Fill();
                break;
            case Glyph.Trail:
                // A line of pucks curling round, the lead one biggest.
                Ellipse(p, 5, 18, 3, 1.8f, s);
                p.Fill();
                Ellipse(p, 9.5f, 14.5f, 3.3f, 2, s);
                p.Fill();
                Ellipse(p, 14.5f, 12, 3.6f, 2.2f, s);
                p.Fill();
                Ellipse(p, 18, 7, 4.5f, 2.8f, s);
                p.Fill();
                break;
            case Glyph.Mic:
                RoundRect(p, 9, 2.5f, 6, 11, 3, s);
                p.Fill();
                p.BeginPath();
                p.Arc(P(12, 10.5f, s), 6 * s, Angle.Degrees(0), Angle.Degrees(180));
                p.Stroke();
                p.BeginPath();
                p.MoveTo(P(12, 16.5f, s));
                p.LineTo(P(12, 20.5f, s));
                p.Stroke();
                break;
            case Glyph.Cart:
                // Handle, basket, two wheels.
                p.BeginPath();
                p.MoveTo(P(2, 4, s));
                p.LineTo(P(5, 4, s));
                p.LineTo(P(7.5f, 15, s));
                p.LineTo(P(18.5f, 15, s));
                p.Stroke();
                p.BeginPath();
                p.MoveTo(P(6, 7, s));
                p.LineTo(P(21.5f, 7, s));
                p.LineTo(P(19.5f, 13, s));
                p.LineTo(P(7.3f, 13, s));
                p.ClosePath();
                p.Fill();
                Circle(p, 9, 19, 2, s);
                p.Fill();
                Circle(p, 17, 19, 2, s);
                p.Fill();
                break;
            case Glyph.Chess:
                // A pawn.
                Circle(p, 12, 6.5f, 3.6f, s);
                p.Fill();
                p.BeginPath();
                p.MoveTo(P(9.6f, 10.5f, s));
                p.LineTo(P(14.4f, 10.5f, s));
                p.LineTo(P(16.2f, 18, s));
                p.LineTo(P(7.8f, 18, s));
                p.ClosePath();
                p.Fill();
                RoundRect(p, 5.5f, 17.5f, 13, 3.8f, 1.5f, s);
                p.Fill();
                break;
        }
    }

    // A classic handset: a thick arc with two pads. Rotated down for hang up.
    // One outline for both: lying flat with the ends down to hang up, tipped onto its side to answer.
    static void Handset(Painter2D p, float s, bool down)
    {
        float turn = down ? 0 : -135 * Mathf.Deg2Rad;
        float cos = Mathf.Cos(turn);
        float sin = Mathf.Sin(turn);
        Vector2 H(float x, float y) => P(12 + x * cos - y * sin, 12 + x * sin + y * cos, s);

        p.BeginPath();
        p.MoveTo(H(0, -4.6f));
        p.BezierCurveTo(H(4.6f, -4.6f), H(8.4f, -3.2f), H(10.3f, -0.9f));
        p.BezierCurveTo(H(11.3f, 0.4f), H(11.3f, 2.2f), H(10.8f, 3.4f));
        p.BezierCurveTo(H(10.5f, 4.2f), H(9.8f, 4.5f), H(9, 4.3f));
        p.LineTo(H(5.6f, 3.5f));
        p.BezierCurveTo(H(4.7f, 3.3f), H(4.3f, 2.7f), H(4.3f, 1.9f));
        p.LineTo(H(4.3f, 0.4f));
        p.BezierCurveTo(H(4.3f, -0.2f), H(4, -0.5f), H(3.4f, -0.65f));
        p.BezierCurveTo(H(1.2f, -1.1f), H(-1.2f, -1.1f), H(-3.4f, -0.65f));
        p.BezierCurveTo(H(-4, -0.5f), H(-4.3f, -0.2f), H(-4.3f, 0.4f));
        p.LineTo(H(-4.3f, 1.9f));
        p.BezierCurveTo(H(-4.3f, 2.7f), H(-4.7f, 3.3f), H(-5.6f, 3.5f));
        p.LineTo(H(-9, 4.3f));
        p.BezierCurveTo(H(-9.8f, 4.5f), H(-10.5f, 4.2f), H(-10.8f, 3.4f));
        p.BezierCurveTo(H(-11.3f, 2.2f), H(-11.3f, 0.4f), H(-10.3f, -0.9f));
        p.BezierCurveTo(H(-8.4f, -3.2f), H(-4.6f, -4.6f), H(0, -4.6f));
        p.ClosePath();
        p.Fill();
    }

    static void Circle(Painter2D p, float x, float y, float r, float s)
    {
        p.BeginPath();
        p.Arc(P(x, y, s), r * s, Angle.Degrees(0), Angle.Degrees(360));
        p.ClosePath();
    }

    static void Ellipse(Painter2D p, float x, float y, float rx, float ry, float s)
    {
        float kx = rx * 0.5523f;
        float ky = ry * 0.5523f;
        p.BeginPath();
        p.MoveTo(P(x - rx, y, s));
        p.BezierCurveTo(P(x - rx, y - ky, s), P(x - kx, y - ry, s), P(x, y - ry, s));
        p.BezierCurveTo(P(x + kx, y - ry, s), P(x + rx, y - ky, s), P(x + rx, y, s));
        p.BezierCurveTo(P(x + rx, y + ky, s), P(x + kx, y + ry, s), P(x, y + ry, s));
        p.BezierCurveTo(P(x - kx, y + ry, s), P(x - rx, y + ky, s), P(x - rx, y, s));
        p.ClosePath();
    }

    static void RoundRect(Painter2D p, float x, float y, float w, float h, float r, float s)
    {
        p.BeginPath();
        p.MoveTo(P(x + r, y, s));
        p.LineTo(P(x + w - r, y, s));
        p.ArcTo(P(x + w, y, s), P(x + w, y + r, s), r * s);
        p.LineTo(P(x + w, y + h - r, s));
        p.ArcTo(P(x + w, y + h, s), P(x + w - r, y + h, s), r * s);
        p.LineTo(P(x + r, y + h, s));
        p.ArcTo(P(x, y + h, s), P(x, y + h - r, s), r * s);
        p.LineTo(P(x, y + r, s));
        p.ArcTo(P(x, y, s), P(x + r, y, s), r * s);
        p.ClosePath();
    }
}
