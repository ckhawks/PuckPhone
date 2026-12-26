using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

public enum Cutout
{
    None,
    Island,
    Notch,
    Punch,
}

// A phone body: outer size, bezels, the camera cutout and any extra hardware drawn around the
// screen (keypads, antenna, side buttons). Screens keep working because they only ever see the
// screen element, whose size comes from here.
public sealed class PhoneShape
{
    public string Id;
    public string Name;
    public string Blurb;
    public float Width = 300;
    public float Height = 620;
    public float Radius = 46;
    // Bottom corners, when they differ from the top (the brick).
    public float BottomRadius = -1;
    public float PadTop = 9;
    public float PadSide = 9;
    public float PadBottom = 9;
    public float ScreenRadius = 38;
    // Fixed screen height for phones with a keypad below it; 0 fills the body.
    public float ScreenHeight;
    // Bezel line drawn inside the screen's edge; it takes room from the content.
    public float ScreenBorder;
    public float StatusHeight = 40;
    public Cutout Cutout = Cutout.Island;
    public bool HomeBar = true;
    // Hardware sticking out above the body (the antenna), so the phone hides fully when put away.
    public float Above;
    // Adds the extra hardware to the body. The screen is already in it.
    public Action<PhoneFrame> Decorate;

    // The line around the case.
    public const float CASE_BORDER = 1.5f;

    // What screens really get. Borders count: UI Toolkit draws them inside an element's size.
    public float ScreenWidth => Width - (PadSide + CASE_BORDER + ScreenBorder) * 2;
    public float InnerHeight => (ScreenHeight > 0 ? ScreenHeight : Height - PadTop - PadBottom - CASE_BORDER * 2) - ScreenBorder * 2;

    // Flip and Brick: half the height, so screens drop hints and shrink big pictures.
    public bool Short => InnerHeight < 480;
    public bool Narrow => ScreenWidth < 270;

    // Sideways, the cutout sits at the left edge and there is no status bar.
    public float LandscapeInset => Cutout == Cutout.None ? 0 : StatusHeight;

    public Vector2 ContentSize(bool landscape)
    {
        return landscape
            ? new Vector2(InnerHeight - LandscapeInset, ScreenWidth)
            : new Vector2(ScreenWidth, InnerHeight - StatusHeight);
    }

    public static PhoneShape Current { get; private set; }

    public static readonly List<PhoneShape> All = new List<PhoneShape>
    {
        new PhoneShape
        {
            Id = "slab",
            Name = "Slab",
            Blurb = "All screen, no buttons, very modern",
            Decorate = PhoneFrame.SideButtons,
        },
        new PhoneShape
        {
            Id = "mini",
            Name = "Mini",
            Blurb = "Fits in a hockey glove",
            Width = 262,
            Height = 540,
            Radius = 40,
            PadTop = 8,
            PadSide = 8,
            PadBottom = 8,
            ScreenRadius = 33,
            StatusHeight = 36,
            Cutout = Cutout.Notch,
            Decorate = PhoneFrame.SideButtons,
        },
        new PhoneShape
        {
            Id = "rugged",
            Name = "Rugged",
            Blurb = "Survives a slapshot to the face",
            Width = 312,
            Height = 632,
            Radius = 34,
            PadTop = 16,
            PadSide = 15,
            PadBottom = 16,
            ScreenRadius = 20,
            StatusHeight = 34,
            Cutout = Cutout.Punch,
            Decorate = PhoneFrame.Rugged,
        },
        new PhoneShape
        {
            Id = "flip",
            Name = "Flip",
            Blurb = "Snap it shut to hang up, emotionally",
            Width = 280,
            Height = 676,
            Radius = 30,
            BottomRadius = 40,
            PadTop = 22,
            PadSide = 14,
            PadBottom = 12,
            ScreenRadius = 10,
            ScreenHeight = 410,
            ScreenBorder = 2,
            StatusHeight = 26,
            Cutout = Cutout.None,
            HomeBar = false,
            Decorate = PhoneFrame.Flip,
        },
        new PhoneShape
        {
            Id = "brick",
            Name = "Brick",
            Blurb = "1996 called, it wants its phone back",
            Width = 276,
            Height = 700,
            Radius = 26,
            BottomRadius = 34,
            PadTop = 52,
            PadSide = 22,
            PadBottom = 14,
            ScreenRadius = 6,
            ScreenHeight = 400,
            ScreenBorder = 6,
            StatusHeight = 26,
            Cutout = Cutout.None,
            HomeBar = false,
            Above = 72,
            Decorate = PhoneFrame.Brick,
        },
    };

    static PhoneShape()
    {
        Current = All[0];
    }

    public static PhoneShape Find(string id)
    {
        return All.Find(s => s.Id == id) ?? All[0];
    }

    public static void Set(PhoneShape shape)
    {
        Current = shape ?? All[0];
    }
}

// What a shape's Decorate gets to work with, plus the shared hardware builders.
public sealed class PhoneFrame
{
    public readonly VisualElement Body;
    public readonly VisualElement Screen;
    public readonly PhoneShape Shape;
    public readonly PhoneTheme Theme;
    // Physical keys that light up when the matching arrow/Enter/Backspace is pressed.
    public readonly Dictionary<string, VisualElement> Keys = new Dictionary<string, VisualElement>();

    public PhoneFrame(VisualElement body, VisualElement screen, PhoneShape shape, PhoneTheme theme)
    {
        Body = body;
        Screen = screen;
        Shape = shape;
        Theme = theme;
    }

    // Volume rocker on the left, power on the right, sticking out of the rim.
    public static void SideButtons(PhoneFrame f)
    {
        f.SideButton(true, 110, 30);
        f.SideButton(true, 148, 30);
        f.SideButton(false, 130, 52);
    }

    void SideButton(bool left, float top, float height)
    {
        VisualElement button = Ui.Abs(Ui.Box(), top: top);
        Ui.Size(button, 3.5f, height);
        if (left)
        {
            button.style.left = -4.5f;
            Ui.Radius(button, 2, 0, 0, 2);
        }
        else
        {
            button.style.right = -4.5f;
            Ui.Radius(button, 0, 2, 2, 0);
        }
        button.style.backgroundColor = Theme.CaseEdge;
        Body.Add(button);
    }

    // Rubber corner bumpers and four screws.
    public static void Rugged(PhoneFrame f)
    {
        SideButtons(f);
        Color rubber = Color.Lerp(f.Theme.CaseBottom, Color.black, 0.55f);
        float size = 54;
        float o = -4;
        (float? top, float? right, float? bottom, float? left)[] corners =
        {
            (o, null, null, o),
            (o, o, null, null),
            (null, o, o, null),
            (null, null, o, o),
        };
        foreach ((float? top, float? right, float? bottom, float? left) in corners)
        {
            VisualElement bumper = Ui.Abs(Ui.Box(), top, right, bottom, left);
            Ui.Size(bumper, size, size);
            Ui.Radius(bumper, f.Shape.Radius + 4);
            bumper.style.backgroundColor = rubber;
            // Behind the screen, over the case.
            f.Body.Insert(0, bumper);
        }
        foreach (float x in new[] { 0.3f, 0.7f })
        {
            f.Screw(x, 4);
            f.Screw(x, f.Shape.Height - 12);
        }
    }

    void Screw(float xFraction, float top)
    {
        VisualElement screw = Ui.Abs(Ui.Box(), top: top);
        Ui.Size(screw, 7, 7);
        Ui.Radius(screw, 3.5f);
        screw.style.left = Shape.Width * xFraction - 3.5f;
        screw.style.backgroundColor = Color.Lerp(Theme.CaseBottom, Color.black, 0.4f);
        Ui.Border(screw, 1, Theme.CaseEdge);
        VisualElement slot = Ui.Abs(Ui.Box(), top: 2, left: 0.5f);
        Ui.Size(slot, 4, 1);
        slot.style.backgroundColor = Theme.CaseEdge;
        screw.Add(slot);
        Body.Add(screw);
    }

    // Clamshell: earpiece on the lid, a hinge, then the keypad half.
    public static void Flip(PhoneFrame f)
    {
        f.Earpiece(9, 46, 4);
        f.Screen.style.marginBottom = 12;
        Ui.Border(f.Screen, f.Shape.ScreenBorder, Color.Lerp(f.Theme.CaseBottom, Color.black, 0.6f));

        VisualElement hinge = Ui.Box();
        hinge.style.height = 18;
        hinge.style.marginLeft = -f.Shape.PadSide;
        hinge.style.marginRight = -f.Shape.PadSide;
        hinge.style.flexShrink = 0;
        hinge.style.backgroundImage = Textures.Vertical(Color.Lerp(f.Theme.CaseBottom, Color.black, 0.5f), Color.Lerp(f.Theme.CaseTop, Color.black, 0.2f));
        VisualElement knuckle = Ui.Abs(Ui.Box(), top: 3, left: f.Shape.Width / 2 - 50);
        Ui.Size(knuckle, 100, 12);
        Ui.Radius(knuckle, 6);
        knuckle.style.backgroundImage = Textures.Vertical(f.Theme.CaseEdge, f.Theme.CaseBottom);
        hinge.Add(knuckle);
        f.Body.Add(hinge);

        VisualElement base_ = f.KeypadArea();
        base_.style.paddingTop = 10;
        f.Body.Add(base_);
        f.NavRow(base_, false);
        f.NumberPad(base_, 25, 10);
    }

    // Candy bar brick: antenna, speaker slits, a logo, chunky keys.
    public static void Brick(PhoneFrame f)
    {
        VisualElement antenna = Ui.Abs(Ui.Box(), top: -f.Shape.Above, right: 34);
        Ui.Size(antenna, 18, f.Shape.Above + 10);
        Ui.Radius(antenna, 9, 9, 0, 0);
        antenna.style.backgroundImage = Textures.Vertical(Ui.Hex("#3a3d42"), Ui.Hex("#141517"));
        VisualElement tip = Ui.Abs(Ui.Box(), top: -6, left: 1);
        Ui.Size(tip, 16, 14);
        Ui.Radius(tip, 8);
        tip.style.backgroundColor = Ui.Hex("#1b1c1f");
        antenna.Add(tip);
        f.Body.Insert(0, antenna);

        for (int i = 0; i < 4; i++)
        {
            f.Earpiece(14 + i * 7, 70 - Mathf.Abs(i - 1.5f) * 12, 3);
        }
        Ui.Border(f.Screen, f.Shape.ScreenBorder, Color.Lerp(f.Theme.CaseBottom, Color.black, 0.65f));

        // Engraved look: the case color pushed toward black or white, whichever reads.
        Color engraved = Color.Lerp(f.Theme.CaseTop, f.Theme.CaseTop.grayscale > 0.5f ? Color.black : Color.white, 0.5f);
        Label logo = Ui.Label("PUCKOLA", 11, engraved, FontStyle.Bold);
        logo.style.letterSpacing = 4;
        logo.style.alignSelf = Align.Center;
        logo.style.marginTop = 7;
        logo.style.marginBottom = 4;
        f.Body.Add(logo);

        VisualElement base_ = f.KeypadArea();
        f.Body.Add(base_);
        f.NavRow(base_, true);
        f.NumberPad(base_, 30, 6);
    }

    void Earpiece(float top, float width, float height)
    {
        VisualElement slot = Ui.Abs(Ui.Box(), top: top);
        Ui.Size(slot, width, height);
        Ui.Radius(slot, height / 2);
        slot.style.left = Shape.Width / 2 - width / 2;
        slot.style.backgroundColor = new Color(0, 0, 0, 0.55f);
        Body.Add(slot);
    }

    VisualElement KeypadArea()
    {
        VisualElement area = Ui.Box();
        area.style.flexGrow = 1;
        area.style.justifyContent = Justify.SpaceBetween;
        return area;
    }

    // Call key, a round d-pad with OK in the middle, end key.
    void NavRow(VisualElement parent, bool chunky)
    {
        VisualElement row = Ui.Row();
        row.style.justifyContent = Justify.SpaceBetween;
        row.style.paddingLeft = 4;
        row.style.paddingRight = 4;
        row.Add(SoftKey(Ui.Green, "enter", chunky));

        VisualElement pad = Ui.Box();
        Ui.Size(pad, 64, 64);
        Ui.Radius(pad, 32);
        pad.style.backgroundImage = Textures.Vertical(Theme.KeyTop, Theme.KeyBottom);
        Ui.Border(pad, 1, new Color(0, 0, 0, 0.35f));
        pad.style.alignItems = Align.Center;
        pad.style.justifyContent = Justify.Center;
        foreach ((string key, float top, float left, float angle) in new[] { ("up", 3f, 26f, 0f), ("right", 26f, 49f, 90f), ("down", 49f, 26f, 180f), ("left", 26f, 3f, 270f) })
        {
            VisualElement arrow = Ui.Abs(Ui.Box(), top: top, left: left);
            Ui.Size(arrow, 10, 10);
            float rotation = angle;
            Color color = Theme.KeyText;
            arrow.generateVisualContent += context =>
            {
                Painter2D p = context.painter2D;
                p.fillColor = color;
                p.BeginPath();
                p.MoveTo(new Vector2(5, 1));
                p.LineTo(new Vector2(9, 7));
                p.LineTo(new Vector2(1, 7));
                p.ClosePath();
                p.Fill();
            };
            arrow.style.rotate = new Rotate(new Angle(rotation, AngleUnit.Degree));
            pad.Add(arrow);
            Keys[key] = arrow;
        }
        VisualElement ok = Ui.Box();
        Ui.Size(ok, 26, 26);
        Ui.Radius(ok, 13);
        ok.style.backgroundImage = Textures.Vertical(Theme.KeyBottom, Theme.KeyTop);
        Ui.Border(ok, 1, new Color(0, 0, 0, 0.3f));
        pad.Add(ok);
        Keys["ok"] = ok;
        row.Add(pad);

        row.Add(SoftKey(Ui.Red, "back", chunky));
        parent.Add(row);
    }

    VisualElement SoftKey(Color color, string key, bool chunky)
    {
        VisualElement button = Ui.Box();
        Ui.Size(button, chunky ? 58 : 54, chunky ? 30 : 26);
        Ui.Radius(button, chunky ? 8 : 13);
        button.style.backgroundImage = Textures.Vertical(Theme.KeyTop, Theme.KeyBottom);
        Ui.Border(button, 1, new Color(0, 0, 0, 0.35f));
        button.style.alignItems = Align.Center;
        button.style.justifyContent = Justify.Center;
        VisualElement stripe = Ui.Box();
        Ui.Size(stripe, 22, 4);
        Ui.Radius(stripe, 2);
        stripe.style.backgroundColor = color;
        button.Add(stripe);
        Keys[key] = button;
        return button;
    }

    void NumberPad(VisualElement parent, float keyHeight, float gap)
    {
        string[] digits = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "*", "0", "#" };
        string[] letters = { "", "ABC", "DEF", "GHI", "JKL", "MNO", "PQRS", "TUV", "WXYZ", "", "+", "" };
        VisualElement grid = Ui.Box();
        grid.style.flexDirection = FlexDirection.Row;
        grid.style.flexWrap = Wrap.Wrap;
        grid.style.justifyContent = Justify.SpaceBetween;
        grid.style.marginTop = 6;
        for (int i = 0; i < digits.Length; i++)
        {
            VisualElement key = Ui.Row(3);
            key.style.width = Length.Percent(31.5f);
            key.style.height = keyHeight;
            key.style.marginBottom = i < 9 ? gap * 0.5f : 0;
            key.style.justifyContent = Justify.Center;
            Ui.Radius(key, keyHeight * 0.35f);
            key.style.backgroundImage = Textures.Vertical(Theme.KeyTop, Theme.KeyBottom);
            Ui.Border(key, 1, new Color(0, 0, 0, 0.3f));
            key.Add(Ui.Label(digits[i], 14, Theme.KeyText, FontStyle.Bold));
            if (letters[i].Length > 0)
            {
                key.Add(Ui.Label(letters[i], 7, new Color(Theme.KeyText.r, Theme.KeyText.g, Theme.KeyText.b, 0.6f)));
            }
            grid.Add(key);
        }
        parent.Add(grid);
    }
}
