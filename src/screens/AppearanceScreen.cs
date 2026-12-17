using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Settings > Appearance: body shape and color theme. Moving the selection tries the option on
// the real phone right away; Enter keeps it, Backspace puts back what was saved.
public class AppearanceScreen : PhoneScreen
{
    PhoneTheme savedTheme;
    PhoneShape savedShape;
    // What the highlighted row wants to show. Applied in Tick, never during a rebuild.
    PhoneTheme wantTheme;
    PhoneShape wantShape;
    bool placed;

    public AppearanceScreen(PhoneRuntime phone) : base(phone)
    {
        savedTheme = Theme.Current;
        savedShape = PhoneShape.Current;
    }

    protected override void Build()
    {
        Header("Appearance");
        Label hint = Ui.Label("Scroll to try it on  ·  Enter to keep", 11, Ui.Muted);
        hint.style.marginLeft = 16;
        hint.style.marginTop = -6;
        hint.style.marginBottom = 4;
        Root.Add(hint);

        List();
        SectionLabel("Phone");
        foreach (PhoneShape shape in PhoneShape.All)
        {
            PhoneShape s = shape;
            Row(ShapeIcon(shape, 40), shape.Name, shape.Blurb, Trailing(shape == savedShape, shape == PhoneShape.Current), "shape:" + shape.Id, () =>
            {
                wantShape = s;
                wantTheme = Theme.Current;
            });
        }
        SectionLabel("Theme");
        foreach (PhoneTheme theme in Theme.All)
        {
            PhoneTheme t = theme;
            Row(Swatch(theme, 40), theme.Name, theme.Blurb, Trailing(theme == savedTheme, theme == Theme.Current), "theme:" + theme.Id, () =>
            {
                wantTheme = t;
                wantShape = PhoneShape.Current;
            });
        }

        // Open on the theme in use.
        if (!placed)
        {
            placed = true;
            Select(PhoneShape.All.Count + Theme.All.IndexOf(Theme.Current));
        }
    }

    static string Trailing(bool saved, bool showing)
    {
        if (saved)
        {
            return "Using";
        }
        return showing ? "Trying" : "";
    }

    void Row(VisualElement lead, string title, string subtitle, string trailing, string key, Action preview)
    {
        VisualElement row = Ui.Row(10);
        Ui.Padding(row, 7, 10);
        Ui.Radius(row, 12);
        row.style.marginBottom = 2;
        row.Add(lead);
        VisualElement text = Ui.Box();
        text.style.flexGrow = 1;
        text.style.flexShrink = 1;
        text.style.minWidth = 0;
        text.Add(Ui.Label(title, 15, Ui.Text, FontStyle.Bold));
        Label sub = Ui.Wrapped(Ui.Label(subtitle, 11, Ui.Muted));
        sub.style.marginTop = 2;
        text.Add(sub);
        row.Add(text);
        if (trailing.Length > 0)
        {
            Label trail = Ui.Label(trailing, 11, trailing == "Using" ? Ui.Accent : Ui.Muted, FontStyle.Bold);
            trail.style.flexShrink = 0;
            row.Add(trail);
        }
        Scroll.Add(row);
        AddItem(row, Keep, (element, on) =>
        {
            HighlightWithText(element, on);
            if (on)
            {
                preview();
                // The list is rebuilt after each preview; bring the row back into view.
                Scroll?.schedule.Execute(() => Scroll?.ScrollTo(element)).StartingIn(0);
            }
        }, key);
    }

    void Keep()
    {
        Apply();
        savedTheme = Theme.Current;
        savedShape = PhoneShape.Current;
        Phone.Config.theme = savedTheme.Id;
        Phone.Config.phoneShape = savedShape.Id;
        Phone.Config.Save();
        Rebuild();
    }

    void Apply()
    {
        if (wantTheme != null && wantShape != null)
        {
            View.SetAppearance(wantTheme, wantShape);
        }
    }

    public override void Tick()
    {
        if (wantTheme != null && (wantTheme != Theme.Current || wantShape != PhoneShape.Current))
        {
            Apply();
        }
    }

    public override bool OnBack()
    {
        wantTheme = null;
        wantShape = null;
        View.SetAppearance(savedTheme, savedShape);
        return false;
    }

    // A tiny phone in the theme's colors showing its wallpaper, with an accent dot.
    public static VisualElement Swatch(PhoneTheme theme, float size)
    {
        VisualElement phone = Ui.Box();
        Ui.Size(phone, size * 0.62f, size);
        Ui.Radius(phone, size * 0.14f);
        Ui.Padding(phone, size * 0.05f, size * 0.05f);
        phone.style.backgroundImage = Textures.Vertical(theme.CaseTop, theme.CaseBottom);
        Ui.Border(phone, 1, theme.CaseEdge);
        VisualElement screen = Ui.Box();
        screen.style.flexGrow = 1;
        Ui.Radius(screen, size * 0.09f);
        screen.style.backgroundImage = theme.Wallpaper();
        screen.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        phone.Add(screen);
        VisualElement dot = Ui.Abs(Ui.Box(), bottom: -2, right: -4);
        float d = Mathf.Max(8, size * 0.26f);
        Ui.Size(dot, d, d);
        Ui.Radius(dot, d / 2);
        dot.style.backgroundColor = theme.Accent;
        Ui.Border(dot, 1.5f, theme.Screen);
        phone.Add(dot);
        return phone;
    }

    // The shape's outline at small scale, in the current theme's case colors.
    static VisualElement ShapeIcon(PhoneShape shape, float size)
    {
        PhoneTheme theme = Theme.Current;
        float k = size / (shape.Height + shape.Above);
        VisualElement holder = Ui.Box();
        Ui.Size(holder, size * 0.62f, size);
        holder.style.alignItems = Align.Center;
        holder.style.justifyContent = Justify.FlexEnd;

        VisualElement body = Ui.Box();
        Ui.Size(body, shape.Width * k, shape.Height * k);
        Ui.Radius(body, shape.Radius * k);
        body.style.backgroundImage = Textures.Vertical(theme.CaseTop, theme.CaseBottom);
        Ui.Border(body, 1, theme.CaseEdge);
        VisualElement screen = Ui.Abs(Ui.Box(), top: shape.PadTop * k, left: shape.PadSide * k, right: shape.PadSide * k);
        screen.style.height = shape.InnerHeight * k;
        Ui.Radius(screen, shape.ScreenRadius * k);
        screen.style.backgroundColor = theme.Screen;
        body.Add(screen);
        // Keypad phones: a few key dots under the screen.
        if (shape.ScreenHeight > 0)
        {
            VisualElement keys = Ui.Abs(Ui.Box(), bottom: shape.PadBottom * k, left: shape.PadSide * k, right: shape.PadSide * k);
            keys.style.flexDirection = FlexDirection.Row;
            keys.style.flexWrap = Wrap.Wrap;
            keys.style.justifyContent = Justify.SpaceAround;
            for (int i = 0; i < 9; i++)
            {
                VisualElement key = Ui.Box();
                Ui.Size(key, 2.5f, 2f);
                key.style.marginBottom = 1.5f;
                key.style.marginLeft = 0.5f;
                key.style.marginRight = 0.5f;
                key.style.backgroundColor = theme.KeyText;
                keys.Add(key);
            }
            body.Add(keys);
        }
        if (shape.Above > 0)
        {
            VisualElement antenna = Ui.Abs(Ui.Box(), top: -shape.Above * k, right: shape.Width * k * 0.15f);
            Ui.Size(antenna, 2.5f, shape.Above * k);
            Ui.Radius(antenna, 1);
            antenna.style.backgroundColor = Ui.Hex("#26282c");
            body.Add(antenna);
        }
        holder.Add(body);
        return holder;
    }
}
