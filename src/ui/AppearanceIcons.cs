using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// The little phones next to Theme and Phone style in Settings.
public static class AppearanceIcons
{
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
    public static VisualElement Shape(PhoneShape shape, float size)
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
