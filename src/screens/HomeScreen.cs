using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

public class HomeScreen : PhoneScreen
{
    Label clock;
    Label status;

    public HomeScreen(PhoneRuntime phone) : base(phone)
    {
        Columns = 3;
    }

    public override bool DarkBackground => false;

    // Short screens (flip, brick) get a smaller clock and tighter icons so the grid fits.
    bool Compact => View.ScreenHeight < 560;
    Color Ink => Theme.Current.WallpaperText;

    // Text over the wallpaper gets a soft shadow so busy wallpapers stay readable.
    Label Shadowed(Label label)
    {
        label.style.textShadow = new TextShadow
        {
            offset = new Vector2(0, 1),
            blurRadius = 3,
            color = Theme.Current.WallpaperShadow,
        };
        return label;
    }

    // A folder of apps (Games) reuses the home grid with a title in place of the clock.
    protected virtual string FolderTitle => null;

    // Apps from other mods add a folder to the home screen. A fifth row would not fit, so the
    // grid goes to four columns then.
    bool Dense => FolderTitle == null && Phone.Apps.All.Count > 0;

    protected override void Build()
    {
        Columns = Dense ? 4 : 3;
        if (FolderTitle != null)
        {
            Label title = Shadowed(Ui.Label(FolderTitle, Compact ? 22 : 28, Ink, FontStyle.Bold));
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.marginTop = Compact ? 8 : 24;
            title.style.marginBottom = Compact ? 10 : 20;
            Root.Add(title);
            // Scrolls, since there is no limit on how many apps mods add.
            VisualElement folderGrid = Grid();
            List().Add(folderGrid);
            folderGrid.style.paddingLeft = 4;
            folderGrid.style.paddingRight = 4;
            folderGrid.style.paddingTop = 8;
            AddApps(folderGrid);
            return;
        }
        clock = Shadowed(Ui.Label(Ui.Clock(), Compact ? 34 : 50, Ink));
        clock.style.unityTextAlign = TextAnchor.MiddleCenter;
        clock.style.marginTop = Compact ? 2 : 10;
        Root.Add(clock);

        status = Shadowed(Ui.Label(GameWatcher.StatusLine(), Compact ? 11 : 12, new Color(Ink.r, Ink.g, Ink.b, 0.8f)));
        status.style.unityTextAlign = TextAnchor.MiddleCenter;
        status.style.marginLeft = 16;
        status.style.marginRight = 16;
        status.style.marginBottom = Compact ? 8 : 16;
        Root.Add(status);

        VisualElement grid = Grid();
        AddApps(grid);

        VisualElement spacer = Ui.Box();
        spacer.style.flexGrow = 1;
        Root.Add(spacer);

        string numberText = Data.HasNumber ? Data.MyNumber : Data.Connected ? "No number yet" : "No service";
        Label number = Shadowed(Ui.Label(numberText, 13, new Color(Ink.r, Ink.g, Ink.b, 0.75f), FontStyle.Bold));
        number.style.unityTextAlign = TextAnchor.MiddleCenter;
        number.style.letterSpacing = 1;
        number.style.marginBottom = Compact ? 8 : 30;
        Root.Add(number);
    }

    VisualElement Grid()
    {
        VisualElement grid = Ui.Box();
        grid.style.flexDirection = FlexDirection.Row;
        grid.style.flexWrap = Wrap.Wrap;
        grid.style.paddingLeft = 12;
        grid.style.paddingRight = 12;
        Root.Add(grid);
        return grid;
    }

    protected virtual void AddApps(VisualElement grid)
    {
        App(grid, "Messages", Glyph.Chat, "#5ce16b", "#1fb93a", Data.TotalUnread, () => View.Push(new MessagesScreen(Phone)));
        App(grid, "FaceTime", Glyph.Video, "#4ee07e", "#16a34a", 0, () => View.Push(new FaceTimeScreen(Phone)));
        App(grid, "Contacts", Glyph.Person, "#9aa3b0", "#5d6672", Data.IncomingRequests.Count, () => View.Push(new ContactsScreen(Phone, ContactsMode.Browse)));
        App(grid, "Camera", Glyph.Camera, "#3b3f46", "#1c1e22", 0, () => View.Push(new CameraScreen(Phone)));
        App(grid, "Bank", Glyph.Bank, "#2fbf71", "#127a4a", 0, () => View.Push(new BankScreen(Phone)));
        App(grid, "Games", Glyph.Game, "#ff7a59", "#e0368a", ChessNet.YourTurnCount(Data), () => View.Push(new GamesFolderScreen(Phone)));
        App(grid, "Chat", Glyph.Chat, "#7b6cff", "#4b38d6", Data.ChatUnread, () => View.Push(new ChatScreen(Phone)));
        App(grid, "Memes", Glyph.Smile, "#ffcf4a", "#f08a24", 0, () => View.Push(new MemesScreen(Phone)));
        App(grid, "Linemate", Glyph.Heart, "#ff8a5c", "#ff3d68", Phone.Dating.NewMatches.Count, () => View.Push(new DatingScreen(Phone)));
        App(grid, "Piano", Glyph.Piano, "#f4f4f6", "#b9bcc6", 0, () => View.Push(new PianoScreen(Phone)));
        App(grid, "amazin", Glyph.Cart, "#3a4a5e", "#131921", 0, () => View.Push(new ShopScreen(Phone)));
        App(grid, "Settings", Glyph.Gear, "#9aa3b0", "#5d6672", 0, () => View.Push(new SettingsScreen(Phone)));
        if (Phone.Apps.All.Count > 0)
        {
            App(grid, "Mod Apps", Glyph.Plus, "#5b6cff", "#27307a", Phone.Apps.TotalBadge, () => View.Push(new ModAppsFolderScreen(Phone)));
        }
    }

    protected void App(VisualElement grid, string name, Glyph glyph, string top, string bottom, int badge, Action open)
    {
        App(grid, name, Ui.Hex(top), Ui.Hex(bottom), badge, open, (tile, size) => tile.Add(Icons.Make(glyph, size * 0.52f, Color.white)));
    }

    protected void App(VisualElement grid, string name, Color top, Color bottom, int badge, Action open, Action<VisualElement, float> fillIcon, string key = null)
    {
        VisualElement cell = Ui.Box();
        cell.style.width = Length.Percent(Dense ? 25f : 33.33f);
        cell.style.alignItems = Align.Center;
        cell.style.marginBottom = Compact ? 6 : 12;

        float size = Compact ? 46 : Dense ? 52 : 58;
        VisualElement tile = Ui.Box();
        Ui.Size(tile, size, size);
        Ui.Radius(tile, size * 0.28f);
        tile.style.backgroundImage = Textures.Vertical(top, bottom);
        tile.style.alignItems = Align.Center;
        tile.style.justifyContent = Justify.Center;
        Ui.Border(tile, 2.5f, new Color(1, 1, 1, 0));
        fillIcon(tile, size);
        if (badge > 0)
        {
            VisualElement dot = Ui.Abs(Ui.Box(), top: -6, right: -6);
            dot.style.minWidth = 22;
            dot.style.height = 22;
            Ui.Radius(dot, 11);
            dot.style.backgroundColor = Ui.Red;
            dot.style.alignItems = Align.Center;
            dot.style.justifyContent = Justify.Center;
            dot.style.paddingLeft = 5;
            dot.style.paddingRight = 5;
            dot.Add(Ui.Label(badge > 99 ? "99+" : badge.ToString(), 12, Color.white, FontStyle.Bold));
            tile.Add(dot);
        }
        cell.Add(tile);

        Label label = Shadowed(Ui.Label(name, Compact ? 10 : 11, Ink));
        label.style.marginTop = Compact ? 3 : 5;
        cell.Add(label);
        grid.Add(cell);

        AddItem(cell, open, (element, on) =>
        {
            Ui.Border(tile, 2.5f, on ? Ink : new Color(1, 1, 1, 0));
            tile.style.scale = new Scale(on ? new Vector2(1.08f, 1.08f) : Vector2.one);
        }, key);
    }

    public override void Tick()
    {
        if (clock != null && Time.frameCount % 30 == 0)
        {
            clock.text = Ui.Clock();
            status.text = GameWatcher.StatusLine();
        }
    }
}

public class GamesFolderScreen : HomeScreen
{
    public GamesFolderScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override string FolderTitle => "Games";

    protected override void AddApps(VisualElement grid)
    {
        App(grid, "Lane Dash", Glyph.Game, "#ff7a59", "#e0368a", 0, () => View.Push(new DashScreen(Phone)));
        App(grid, "Zam Tycoon", Glyph.Zamboni, "#5ee7df", "#2a7bd8", 0, () => View.Push(new TycoonScreen(Phone)));
        App(grid, "Zam Snake", Glyph.Trail, "#3a4a6b", "#141a2b", 0, () => View.Push(new SnakeScreen(Phone)));
        App(grid, "Chess", Glyph.Chess, "#c9a27a", "#7a4f2c", ChessNet.YourTurnCount(Data), () => View.Push(new ChessLobbyScreen(Phone)));
    }
}

// Apps registered by other mods (see ModApps).
public class ModAppsFolderScreen : HomeScreen
{
    public ModAppsFolderScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override string FolderTitle => "Mod Apps";

    protected override void AddApps(VisualElement grid)
    {
        foreach (ModApp app in Phone.Apps.All)
        {
            App(grid, app.Name, app.IconTop, app.IconBottom, app.Badge, () => Phone.Apps.Open(app), app.FillIcon, app.Id);
        }
    }
}

public class ComingSoonScreen : PhoneScreen
{
    readonly string heading;
    readonly string title;
    readonly string blurb;

    public ComingSoonScreen(PhoneRuntime phone, string title, string blurb, string heading = "Coming soon") : base(phone)
    {
        this.heading = heading;
        this.title = title;
        this.blurb = blurb;
    }

    protected override void Build()
    {
        Header(title);
        Label coming = Ui.Label(heading, 16, Ui.Text, FontStyle.Bold);
        coming.style.unityTextAlign = TextAnchor.MiddleCenter;
        coming.style.marginTop = 80;
        Root.Add(coming);
        Label text = Ui.Wrapped(Ui.Label(blurb, 13, Ui.Muted));
        text.style.unityTextAlign = TextAnchor.MiddleCenter;
        text.style.marginTop = 8;
        text.style.marginLeft = 30;
        text.style.marginRight = 30;
        Root.Add(text);
    }
}
