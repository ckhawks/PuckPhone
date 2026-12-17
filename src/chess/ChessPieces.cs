using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Chess pieces drawn as vector shapes, so they do not depend on the game font having chess
// glyphs. Each piece is laid out in a 100x100 box (y down) and scaled into its square.
public static class ChessPieces
{
    static readonly Color WhiteFill = new Color(0.98f, 0.97f, 0.94f, 1f);
    static readonly Color WhiteLine = new Color(0.16f, 0.15f, 0.17f, 1f);
    static readonly Color BlackFill = new Color(0.17f, 0.17f, 0.2f, 1f);
    static readonly Color BlackLine = new Color(0.04f, 0.04f, 0.05f, 1f);
    static readonly Color BlackDetail = new Color(0.86f, 0.85f, 0.82f, 1f);

    static Rect box;

    static Vector2 P(float x, float y)
    {
        return new Vector2(box.x + x * box.width / 100f, box.y + y * box.height / 100f);
    }

    public static void Draw(Painter2D p, int piece, Rect rect, float alpha = 1f)
    {
        box = rect;
        painter = p;
        bool white = Pc.Color(piece) == Pc.White;
        Color fill = white ? WhiteFill : BlackFill;
        Color line = white ? WhiteLine : BlackLine;
        fill.a *= alpha;
        line.a *= alpha;
        Color detail = white ? WhiteLine : BlackDetail;
        detail.a *= alpha;

        // Soft shadow under the base.
        p.fillColor = new Color(0, 0, 0, 0.22f * alpha);
        p.BeginPath();
        p.MoveTo(P(24, 90));
        p.BezierCurveTo(P(24, 96), P(76, 96), P(76, 90));
        p.BezierCurveTo(P(76, 86), P(24, 86), P(24, 90));
        p.ClosePath();
        p.Fill();

        p.fillColor = fill;
        p.strokeColor = line;
        p.lineWidth = Mathf.Max(1f, rect.width * 0.035f);
        p.lineJoin = LineJoin.Round;
        p.lineCap = LineCap.Round;

        switch (Pc.Type(piece))
        {
            case Pc.Pawn:
                Shape(p, () =>
                {
                    p.MoveTo(P(41, 44));
                    p.LineTo(P(59, 44));
                    p.BezierCurveTo(P(60, 60), P(68, 70), P(70, 80));
                    p.LineTo(P(30, 80));
                    p.BezierCurveTo(P(32, 70), P(40, 60), P(41, 44));
                });
                Shape(p, () => Round(36, 40, 28, 8, 4));
                Shape(p, () => Circle(50, 29, 12.5f));
                Base(p);
                break;
            case Pc.Rook:
                Shape(p, () =>
                {
                    p.MoveTo(P(33, 42));
                    p.LineTo(P(67, 42));
                    p.LineTo(P(70, 80));
                    p.LineTo(P(30, 80));
                });
                Shape(p, () =>
                {
                    p.MoveTo(P(26, 18));
                    p.LineTo(P(36, 18));
                    p.LineTo(P(36, 26));
                    p.LineTo(P(45, 26));
                    p.LineTo(P(45, 18));
                    p.LineTo(P(55, 18));
                    p.LineTo(P(55, 26));
                    p.LineTo(P(64, 26));
                    p.LineTo(P(64, 18));
                    p.LineTo(P(74, 18));
                    p.LineTo(P(74, 36));
                    p.LineTo(P(67, 42));
                    p.LineTo(P(33, 42));
                    p.LineTo(P(26, 36));
                });
                Base(p);
                break;
            case Pc.Knight:
                Shape(p, () =>
                {
                    p.MoveTo(P(32, 80));
                    p.BezierCurveTo(P(32, 66), P(40, 58), P(48, 50));
                    p.BezierCurveTo(P(42, 50), P(36, 54), P(30, 58));
                    p.LineTo(P(24, 56));
                    p.LineTo(P(20, 46));
                    p.BezierCurveTo(P(28, 36), P(34, 28), P(40, 22));
                    p.LineTo(P(42, 12));
                    p.LineTo(P(50, 18));
                    p.BezierCurveTo(P(66, 18), P(76, 32), P(76, 50));
                    p.BezierCurveTo(P(76, 62), P(72, 72), P(72, 80));
                });
                p.fillColor = detail;
                p.BeginPath();
                p.Arc(P(40, 32), box.width * 0.03f, Angle.Degrees(0), Angle.Degrees(360));
                p.ClosePath();
                p.Fill();
                p.fillColor = fill;
                Base(p);
                break;
            case Pc.Bishop:
                Shape(p, () =>
                {
                    p.MoveTo(P(36, 80));
                    p.LineTo(P(42, 62));
                    p.LineTo(P(58, 62));
                    p.LineTo(P(64, 80));
                });
                Shape(p, () =>
                {
                    p.MoveTo(P(40, 60));
                    p.BezierCurveTo(P(28, 50), P(34, 32), P(50, 20));
                    p.BezierCurveTo(P(66, 32), P(72, 50), P(60, 60));
                });
                Shape(p, () => Round(37, 58, 26, 7, 3));
                Shape(p, () => Circle(50, 15, 5.5f));
                p.strokeColor = detail;
                p.BeginPath();
                p.MoveTo(P(56, 32));
                p.LineTo(P(47, 44));
                p.Stroke();
                p.strokeColor = line;
                Base(p);
                break;
            case Pc.Queen:
                Shape(p, () =>
                {
                    p.MoveTo(P(36, 56));
                    p.LineTo(P(64, 56));
                    p.LineTo(P(71, 80));
                    p.LineTo(P(29, 80));
                });
                Shape(p, () =>
                {
                    p.MoveTo(P(30, 58));
                    p.LineTo(P(18, 26));
                    p.LineTo(P(34, 42));
                    p.LineTo(P(38, 18));
                    p.LineTo(P(50, 38));
                    p.LineTo(P(62, 18));
                    p.LineTo(P(66, 42));
                    p.LineTo(P(82, 26));
                    p.LineTo(P(70, 58));
                });
                Shape(p, () => Circle(18, 24, 5));
                Shape(p, () => Circle(38, 16, 5));
                Shape(p, () => Circle(62, 16, 5));
                Shape(p, () => Circle(82, 24, 5));
                Base(p);
                break;
            case Pc.King:
                Shape(p, () =>
                {
                    p.MoveTo(P(35, 56));
                    p.LineTo(P(65, 56));
                    p.LineTo(P(71, 80));
                    p.LineTo(P(29, 80));
                });
                Shape(p, () =>
                {
                    p.MoveTo(P(30, 58));
                    p.BezierCurveTo(P(18, 40), P(36, 26), P(50, 40));
                    p.BezierCurveTo(P(64, 26), P(82, 40), P(70, 58));
                });
                Shape(p, () =>
                {
                    p.MoveTo(P(46, 8));
                    p.LineTo(P(54, 8));
                    p.LineTo(P(54, 15));
                    p.LineTo(P(61, 15));
                    p.LineTo(P(61, 23));
                    p.LineTo(P(54, 23));
                    p.LineTo(P(54, 36));
                    p.LineTo(P(46, 36));
                    p.LineTo(P(46, 23));
                    p.LineTo(P(39, 23));
                    p.LineTo(P(39, 15));
                    p.LineTo(P(46, 15));
                });
                Base(p);
                break;
        }
    }

    static void Base(Painter2D p)
    {
        Shape(p, () => Round(24, 78, 52, 11, 4));
    }

    // Fills then outlines one closed part.
    static void Shape(Painter2D p, System.Action path)
    {
        p.BeginPath();
        path();
        p.ClosePath();
        p.Fill();
        p.Stroke();
    }

    static void Circle(float x, float y, float r)
    {
        painter.MoveTo(P(x + r, y));
        painter.Arc(P(x, y), r * box.width / 100f, Angle.Degrees(0), Angle.Degrees(360));
    }

    static void Round(float x, float y, float w, float h, float r)
    {
        Painter2D p = painter;
        p.MoveTo(P(x + r, y));
        p.LineTo(P(x + w - r, y));
        p.ArcTo(P(x + w, y), P(x + w, y + r), r * box.width / 100f);
        p.LineTo(P(x + w, y + h - r));
        p.ArcTo(P(x + w, y + h), P(x + w - r, y + h), r * box.width / 100f);
        p.LineTo(P(x + r, y + h));
        p.ArcTo(P(x, y + h), P(x, y + h - r), r * box.width / 100f);
        p.LineTo(P(x, y + r));
        p.ArcTo(P(x, y), P(x + r, y), r * box.width / 100f);
    }

    // The painter of the piece being drawn (UI drawing is single-threaded).
    static Painter2D painter;

    // A single piece as a UI element (lobby rows, promotion choices).
    public static VisualElement Icon(int piece, float size)
    {
        VisualElement element = Ui.Box();
        Ui.Size(element, size, size);
        element.generateVisualContent += context =>
        {
            Draw(context.painter2D, piece, new Rect(0, 0, size, size));
        };
        return element;
    }
}
