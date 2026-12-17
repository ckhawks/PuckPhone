using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Colors for the case, the wallpaper and every screen. Ui's color properties read the current
// theme, so screens pick up a new theme on their next rebuild. Field defaults are Midnight.
public sealed class PhoneTheme
{
    public string Id;
    public string Name;
    public string Blurb;

    public Color Text = new Color(1f, 1f, 1f, 1f);
    public Color Muted = new Color(0.56f, 0.58f, 0.62f, 1f);
    public Color Screen = new Color(0.055f, 0.06f, 0.075f, 1f);
    public Color Surface = new Color(0.105f, 0.115f, 0.14f, 1f);
    public Color SurfaceRaised = new Color(0.15f, 0.16f, 0.19f, 1f);
    public Color Divider = new Color(1f, 1f, 1f, 0.07f);
    // Selection highlight and your own message bubbles.
    public Color Accent = new Color(0.184f, 0.482f, 1f, 1f);
    // Text drawn on top of the accent.
    public Color OnAccent = Color.white;
    public Color IncomingBubble = new Color(0.15f, 0.16f, 0.185f, 1f);
    public Color IncomingText = Color.white;

    // Case gradient and rim.
    public Color CaseTop = Ui.Hex("#4a505a");
    public Color CaseBottom = Ui.Hex("#17191d");
    public Color CaseEdge = Ui.Hex("#6b717b");
    // Keypad buttons on the flip and brick phones.
    public Color KeyTop = Ui.Hex("#3a3f47");
    public Color KeyBottom = Ui.Hex("#22262c");
    public Color KeyText = new Color(1f, 1f, 1f, 0.85f);

    // Clock and app labels drawn over the wallpaper.
    public Color WallpaperText = Color.white;
    public Color WallpaperShadow = new Color(0f, 0f, 0f, 0.45f);
    public Func<StyleBackground> Wallpaper = () => Textures.Wallpaper(Ui.Hex("#1a1033"), Ui.Hex("#4f7cff"), new Vector2(0.25f, 0.2f), Ui.Hex("#c23cff"), new Vector2(0.85f, 0.85f));
}

public static class Theme
{
    public static PhoneTheme Current { get; private set; }

    public static readonly List<PhoneTheme> All = new List<PhoneTheme>
    {
        new PhoneTheme
        {
            Id = "midnight",
            Name = "Midnight",
            Blurb = "The factory look",
        },
        new PhoneTheme
        {
            Id = "daylight",
            Name = "Daylight",
            Blurb = "Light mode, for the brave",
            Text = Ui.Hex("#15171c"),
            Muted = Ui.Hex("#6e7179"),
            Screen = Ui.Hex("#f2f2f7"),
            Surface = Ui.Hex("#ffffff"),
            SurfaceRaised = Ui.Hex("#e3e4ea"),
            Divider = new Color(0f, 0f, 0f, 0.08f),
            Accent = Ui.Hex("#007aff"),
            IncomingBubble = Ui.Hex("#e3e4ea"),
            IncomingText = Ui.Hex("#15171c"),
            CaseTop = Ui.Hex("#eceef2"),
            CaseBottom = Ui.Hex("#b4b8c0"),
            CaseEdge = Ui.Hex("#f8f9fb"),
            KeyTop = Ui.Hex("#fbfbfd"),
            KeyBottom = Ui.Hex("#d9dbe1"),
            KeyText = Ui.Hex("#2a2d33"),
            WallpaperText = Ui.Hex("#15171c"),
            WallpaperShadow = new Color(1f, 1f, 1f, 0.5f),
            Wallpaper = () => Textures.Wallpaper(Ui.Hex("#e6ecfa"), Ui.Hex("#ffc4e1"), new Vector2(0.2f, 0.25f), Ui.Hex("#a8ecff"), new Vector2(0.85f, 0.8f)),
        },
        new PhoneTheme
        {
            Id = "rink",
            Name = "Rink Rat",
            Blurb = "Puck-black case, fresh ice",
            Accent = Ui.Hex("#d62839"),
            CaseTop = Ui.Hex("#2b2b2e"),
            CaseBottom = Ui.Hex("#0a0a0b"),
            CaseEdge = Ui.Hex("#3d3d42"),
            KeyTop = Ui.Hex("#2a2a2d"),
            KeyBottom = Ui.Hex("#111113"),
            WallpaperText = Ui.Hex("#0d1b3e"),
            WallpaperShadow = new Color(1f, 1f, 1f, 0.7f),
            Wallpaper = Wallpapers.Rink,
        },
        new PhoneTheme
        {
            Id = "referee",
            Name = "Ref Stripes",
            Blurb = "Two minutes for looking good",
            Accent = Ui.Hex("#ff6a00"),
            CaseTop = Ui.Hex("#f2f2f2"),
            CaseBottom = Ui.Hex("#bdbdbd"),
            CaseEdge = Ui.Hex("#1a1a1a"),
            KeyTop = Ui.Hex("#2a2a2a"),
            KeyBottom = Ui.Hex("#0e0e0e"),
            WallpaperShadow = new Color(0f, 0f, 0f, 0.85f),
            Wallpaper = Wallpapers.Stripes,
        },
        new PhoneTheme
        {
            Id = "toaster",
            Name = "Toaster",
            Blurb = "Chrome case, golden brown",
            Screen = Ui.Hex("#120d0a"),
            Surface = Ui.Hex("#201812"),
            SurfaceRaised = Ui.Hex("#2d231b"),
            IncomingBubble = Ui.Hex("#2d231b"),
            Muted = Ui.Hex("#a08f80"),
            Accent = Ui.Hex("#e8742a"),
            CaseTop = Ui.Hex("#f1f3f5"),
            CaseBottom = Ui.Hex("#878d96"),
            CaseEdge = Ui.Hex("#ffffff"),
            KeyTop = Ui.Hex("#d6d9de"),
            KeyBottom = Ui.Hex("#9aa0a8"),
            KeyText = Ui.Hex("#2b2f35"),
            Wallpaper = Wallpapers.Toast,
        },
        new PhoneTheme
        {
            Id = "lcd",
            Name = "Pocket LCD",
            Blurb = "Four shades of green",
            Text = Ui.Hex("#c4dc6a"),
            Muted = Ui.Hex("#7d9a2e"),
            Screen = Ui.Hex("#0f380f"),
            Surface = Ui.Hex("#1b4a1b"),
            SurfaceRaised = Ui.Hex("#306230"),
            Divider = new Color(0.6f, 0.74f, 0.06f, 0.15f),
            Accent = Ui.Hex("#8bac0f"),
            OnAccent = Ui.Hex("#0f380f"),
            IncomingBubble = Ui.Hex("#306230"),
            IncomingText = Ui.Hex("#c4dc6a"),
            CaseTop = Ui.Hex("#d3d0ca"),
            CaseBottom = Ui.Hex("#a29e96"),
            CaseEdge = Ui.Hex("#e4e2dd"),
            KeyTop = Ui.Hex("#8c2457"),
            KeyBottom = Ui.Hex("#5e143a"),
            KeyText = new Color(1f, 1f, 1f, 0.8f),
            WallpaperText = Ui.Hex("#0f380f"),
            WallpaperShadow = new Color(0.61f, 0.74f, 0.06f, 0.6f),
            Wallpaper = Wallpapers.Lcd,
        },
        new PhoneTheme
        {
            Id = "bubblegum",
            Name = "Bubblegum",
            Blurb = "Pink case, sticky fingers",
            Screen = Ui.Hex("#150a12"),
            Surface = Ui.Hex("#24131f"),
            SurfaceRaised = Ui.Hex("#331c2c"),
            IncomingBubble = Ui.Hex("#331c2c"),
            Muted = Ui.Hex("#a58a9c"),
            Accent = Ui.Hex("#ff3d9a"),
            CaseTop = Ui.Hex("#ffb8dc"),
            CaseBottom = Ui.Hex("#f0679f"),
            CaseEdge = Ui.Hex("#ffe0f0"),
            KeyTop = Ui.Hex("#ffd6ea"),
            KeyBottom = Ui.Hex("#f59cc6"),
            KeyText = Ui.Hex("#7a1f4c"),
            Wallpaper = Wallpapers.Bubbles,
        },
        new PhoneTheme
        {
            Id = "gold",
            Name = "Gold Medal",
            Blurb = "For champions and people who say they are",
            Screen = Ui.Hex("#0c0b08"),
            Surface = Ui.Hex("#1a1710"),
            SurfaceRaised = Ui.Hex("#272216"),
            IncomingBubble = Ui.Hex("#272216"),
            Muted = Ui.Hex("#9c927a"),
            Accent = Ui.Hex("#d4a017"),
            OnAccent = Ui.Hex("#1a1406"),
            CaseTop = Ui.Hex("#f8dc7c"),
            CaseBottom = Ui.Hex("#a3741a"),
            CaseEdge = Ui.Hex("#fff0b8"),
            KeyTop = Ui.Hex("#f2d272"),
            KeyBottom = Ui.Hex("#b8891f"),
            KeyText = Ui.Hex("#3a2a05"),
            Wallpaper = () => Textures.Wallpaper(Ui.Hex("#0d0b06"), Ui.Hex("#d4a017"), new Vector2(0.5f, 0.15f), Ui.Hex("#5e4200"), new Vector2(0.3f, 0.95f)),
        },
    };

    static Theme()
    {
        Current = All[0];
    }

    public static PhoneTheme Find(string id)
    {
        return All.Find(t => t.Id == id) ?? All[0];
    }

    public static void Set(PhoneTheme theme)
    {
        Current = theme ?? All[0];
    }
}
