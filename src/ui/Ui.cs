using System;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Inline-style helpers. The phone builds all of its UI in code, so there is no USS to load.
public static class Ui
{
    // Theme colors, read from the current theme on every use.
    public static Color Text => Theme.Current.Text;
    public static Color Muted => Theme.Current.Muted;
    public static Color ScreenDark => Theme.Current.Screen;
    public static Color Surface => Theme.Current.Surface;
    public static Color SurfaceRaised => Theme.Current.SurfaceRaised;
    public static Color Divider => Theme.Current.Divider;
    // The theme's accent. Still called Blue because it was blue before themes.
    public static Color Blue => Theme.Current.Accent;
    public static Color Accent => Theme.Current.Accent;
    public static Color OnAccent => Theme.Current.OnAccent;
    public static Color IncomingBubble => Theme.Current.IncomingBubble;
    public static Color IncomingText => Theme.Current.IncomingText;

    // Status colors stay the same in every theme.
    public static readonly Color Green = new Color(0.2f, 0.78f, 0.35f, 1f);
    public static readonly Color Red = new Color(1f, 0.23f, 0.19f, 1f);

    public static T Abs<T>(T element, float? top = null, float? right = null, float? bottom = null, float? left = null) where T : VisualElement
    {
        element.style.position = Position.Absolute;
        if (top.HasValue)
        {
            element.style.top = top.Value;
        }
        if (right.HasValue)
        {
            element.style.right = right.Value;
        }
        if (bottom.HasValue)
        {
            element.style.bottom = bottom.Value;
        }
        if (left.HasValue)
        {
            element.style.left = left.Value;
        }
        return element;
    }

    public static VisualElement Box(string name = null)
    {
        VisualElement element = new VisualElement();
        if (name != null)
        {
            element.name = name;
        }
        element.pickingMode = PickingMode.Ignore;
        return element;
    }

    public static VisualElement Row(float gap = 0)
    {
        VisualElement row = Box();
        row.style.flexDirection = FlexDirection.Row;
        row.style.alignItems = Align.Center;
        if (gap > 0)
        {
            row.userData = new Gap(gap);
        }
        return row;
    }

    // Inline styles have no flex gap, so rows remember theirs and ApplyGaps turns it into margins.
    public sealed class Gap
    {
        public readonly float Size;

        public Gap(float size)
        {
            Size = size;
        }
    }

    public static void ApplyGaps(VisualElement root)
    {
        root.Query<VisualElement>().ForEach(element =>
        {
            if (element.userData is Gap gap)
            {
                for (int i = 1; i < element.childCount; i++)
                {
                    element[i].style.marginLeft = gap.Size;
                }
            }
        });
    }

    static readonly Regex RichTextTag = new Regex(@"</?(?:[a-zA-Z][a-zA-Z-]*(?:\s*=[^<>]*)?|#[0-9a-fA-F]{3,8})>", RegexOptions.Compiled);

    // Server names carry the game's rich text tags (<color=...>, <b>, <size=...>). Drop the tags
    // and keep the words, so they read cleanly in the phone's own style.
    public static string PlainText(string text)
    {
        return string.IsNullOrEmpty(text) ? "" : RichTextTag.Replace(text, "").Trim();
    }

    public static Label Label(string text, float size, Color color, FontStyle weight = FontStyle.Normal)
    {
        Label label = new Label(text);
        label.pickingMode = PickingMode.Ignore;
        // Names and messages come from other players; never parse them as rich text tags.
        label.enableRichText = false;
        label.style.fontSize = size;
        label.style.color = color;
        label.style.unityFontStyleAndWeight = weight;
        label.style.marginTop = 0;
        label.style.marginBottom = 0;
        label.style.marginLeft = 0;
        label.style.marginRight = 0;
        label.style.paddingTop = 0;
        label.style.paddingBottom = 0;
        label.style.paddingLeft = 0;
        label.style.paddingRight = 0;
        label.style.whiteSpace = WhiteSpace.NoWrap;
        label.style.overflow = Overflow.Hidden;
        label.style.textOverflow = TextOverflow.Ellipsis;
        return label;
    }

    public static Label Wrapped(Label label)
    {
        label.style.whiteSpace = WhiteSpace.Normal;
        label.style.textOverflow = TextOverflow.Clip;
        return label;
    }

    public static void Radius(VisualElement element, float radius)
    {
        element.style.borderTopLeftRadius = radius;
        element.style.borderTopRightRadius = radius;
        element.style.borderBottomLeftRadius = radius;
        element.style.borderBottomRightRadius = radius;
    }

    public static void Radius(VisualElement element, float topLeft, float topRight, float bottomRight, float bottomLeft)
    {
        element.style.borderTopLeftRadius = topLeft;
        element.style.borderTopRightRadius = topRight;
        element.style.borderBottomRightRadius = bottomRight;
        element.style.borderBottomLeftRadius = bottomLeft;
    }

    public static void Padding(VisualElement element, float vertical, float horizontal)
    {
        element.style.paddingTop = vertical;
        element.style.paddingBottom = vertical;
        element.style.paddingLeft = horizontal;
        element.style.paddingRight = horizontal;
    }

    public static void Border(VisualElement element, float width, Color color)
    {
        element.style.borderTopWidth = width;
        element.style.borderBottomWidth = width;
        element.style.borderLeftWidth = width;
        element.style.borderRightWidth = width;
        element.style.borderTopColor = color;
        element.style.borderBottomColor = color;
        element.style.borderLeftColor = color;
        element.style.borderRightColor = color;
    }

    public static void Size(VisualElement element, float width, float height)
    {
        element.style.width = width;
        element.style.height = height;
        element.style.flexShrink = 0;
    }

    public static Color Hex(string hex)
    {
        return ColorUtility.TryParseHtmlString(hex, out Color color) ? color : Color.magenta;
    }

    // Stable per-player color pair for avatars.
    public static (Color, Color) AvatarColors(string seed)
    {
        (string, string)[] pairs =
        {
            ("#ff9a3c", "#ff4d6d"),
            ("#4facfe", "#2b5cff"),
            ("#43e97b", "#16a36a"),
            ("#a18cd1", "#6a3cff"),
            ("#f6d365", "#fd8f3a"),
            ("#5ee7df", "#2a9db8"),
            ("#ff6fb5", "#c2185b"),
        };
        int hash = 17;
        foreach (char c in seed ?? "")
        {
            hash = hash * 31 + c;
        }
        (string a, string b) = pairs[Math.Abs(hash % pairs.Length)];
        return (Hex(a), Hex(b));
    }

    public static readonly Color Amber = new Color(1f, 0.74f, 0.2f, 1f);
    public static readonly Color Purple = new Color(0.69f, 0.55f, 1f, 1f);

    public static Color StatusColor(Contact contact)
    {
        if (!contact.Online)
        {
            return Muted;
        }
        if (contact.DoNotDisturb)
        {
            return Purple;
        }
        return contact.Away ? Amber : Green;
    }

    // Green for available, amber for away, nothing when offline.
    public static void AddStatusDot(VisualElement avatar, Contact contact, float size)
    {
        if (!contact.Online)
        {
            return;
        }
        VisualElement dot = Abs(Box(), bottom: -1, right: -1);
        Size(dot, size, size);
        Radius(dot, size / 2);
        dot.style.backgroundColor = StatusColor(contact);
        Border(dot, 2, ScreenDark);
        avatar.Add(dot);
    }

    public static VisualElement Avatar(string seed, string name, float size)
    {
        (Color top, Color bottom) = AvatarColors(seed);
        VisualElement avatar = Box();
        Size(avatar, size, size);
        Radius(avatar, size / 2);
        avatar.style.backgroundImage = Textures.Vertical(top, bottom);
        avatar.style.alignItems = Align.Center;
        avatar.style.justifyContent = Justify.Center;
        Texture2D picture = PhoneAvatars.Instance?.Get(seed);
        if (picture != null)
        {
            avatar.style.backgroundImage = new StyleBackground(picture);
            avatar.style.overflow = Overflow.Hidden;
            return avatar;
        }
        string initial = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
        avatar.Add(Label(initial, size * 0.44f, Color.white, FontStyle.Bold));
        return avatar;
    }

    // New-message entrance: grows from its tail corner with a small overshoot and fades in.
    public static void PopIn(VisualElement element, bool fromRight)
    {
        element.style.transformOrigin = new TransformOrigin(Length.Percent(fromRight ? 100 : 0), Length.Percent(100));
        element.style.opacity = 0;
        element.style.scale = new Scale(new Vector2(0.6f, 0.6f));
        var animation = element.experimental.animation.Start(0f, 1f, 260, (target, t) =>
        {
            const float c1 = 1.5f;
            const float c3 = c1 + 1f;
            float back = 1f + c3 * Mathf.Pow(t - 1f, 3) + c1 * Mathf.Pow(t - 1f, 2);
            float scale = Mathf.LerpUnclamped(0.6f, 1f, back);
            target.style.scale = new Scale(new Vector2(scale, scale));
            target.style.opacity = Mathf.Clamp01(t * 2.5f);
            target.style.translate = new Translate(0, (1f - back) * 14f);
        });
        animation.easingCurve = x => x;
    }

    public static string Clock()
    {
        // 12-hour like a phone lock screen: 12:58, not 0:58.
        return DateTime.Now.ToString("h:mm");
    }

    public static string Duration(float seconds)
    {
        int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return total >= 3600
            ? $"{total / 3600}:{total / 60 % 60:00}:{total % 60:00}"
            : $"{total / 60:00}:{total % 60:00}";
    }
}
