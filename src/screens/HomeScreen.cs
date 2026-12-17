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

    protected override void Build()
    {
        clock = Ui.Label(Ui.Clock(), 50, Color.white);
        clock.style.unityTextAlign = TextAnchor.MiddleCenter;
        clock.style.marginTop = 10;
        Root.Add(clock);

        status = Ui.Label(GameWatcher.StatusLine(), 12, new Color(1, 1, 1, 0.8f));
        status.style.unityTextAlign = TextAnchor.MiddleCenter;
        status.style.marginLeft = 16;
        status.style.marginRight = 16;
        status.style.marginBottom = 16;
        Root.Add(status);

        VisualElement grid = Ui.Box();
        grid.style.flexDirection = FlexDirection.Row;
        grid.style.flexWrap = Wrap.Wrap;
        grid.style.paddingLeft = 12;
        grid.style.paddingRight = 12;
        Root.Add(grid);

        App(grid, "Messages", Glyph.Chat, "#5ce16b", "#1fb93a", Data.TotalUnread, () => View.Push(new MessagesScreen(Phone)));
        App(grid, "FaceTime", Glyph.Video, "#4ee07e", "#16a34a", 0, () => View.Push(new FaceTimeScreen(Phone)));
        App(grid, "Contacts", Glyph.Person, "#9aa3b0", "#5d6672", Data.IncomingRequests.Count, () => View.Push(new ContactsScreen(Phone, ContactsMode.Browse)));
        App(grid, "Camera", Glyph.Camera, "#3b3f46", "#1c1e22", 0, () => View.Push(new ComingSoonScreen(Phone, "Camera", "Selfies with your teammates, saved to a gallery.")));
        App(grid, "Maps", Glyph.Pin, "#5aa8ff", "#2563eb", 0, () => View.Push(new ComingSoonScreen(Phone, "Maps", "See which servers your contacts are on, with live scores.")));
        App(grid, "Bank", Glyph.Bank, "#2fbf71", "#127a4a", 0, () => View.Push(new BankScreen(Phone)));
        App(grid, "Lane Dash", Glyph.Game, "#ff7a59", "#e0368a", 0, () => View.Push(new DashScreen(Phone)));
        App(grid, "Zam Tycoon", Glyph.Zamboni, "#5ee7df", "#2a7bd8", 0, () => View.Push(new TycoonScreen(Phone)));
        App(grid, "Zam Snake", Glyph.Trail, "#3a4a6b", "#141a2b", 0, () => View.Push(new SnakeScreen(Phone)));
        App(grid, "Chat", Glyph.Chat, "#7b6cff", "#4b38d6", Data.ChatUnread, () => View.Push(new ChatScreen(Phone)));
        App(grid, "Memes", Glyph.Smile, "#ffcf4a", "#f08a24", 0, () => View.Push(new MemesScreen(Phone)));
        App(grid, "Piano", Glyph.Piano, "#f4f4f6", "#b9bcc6", 0, () => View.Push(new PianoScreen(Phone)));
        App(grid, "Settings", Glyph.Gear, "#9aa3b0", "#5d6672", 0, () => View.Push(new SettingsScreen(Phone)));

        VisualElement spacer = Ui.Box();
        spacer.style.flexGrow = 1;
        Root.Add(spacer);

        string numberText = Data.HasNumber ? Data.MyNumber : Data.Connected ? "No number yet" : "No service";
        Label number = Ui.Label(numberText, 13, new Color(1, 1, 1, 0.75f), FontStyle.Bold);
        number.style.unityTextAlign = TextAnchor.MiddleCenter;
        number.style.letterSpacing = 1;
        number.style.marginBottom = 30;
        Root.Add(number);
    }

    void App(VisualElement grid, string name, Glyph glyph, string top, string bottom, int badge, Action open)
    {
        VisualElement cell = Ui.Box();
        cell.style.width = Length.Percent(33.33f);
        cell.style.alignItems = Align.Center;
        cell.style.marginBottom = 12;

        VisualElement tile = Ui.Box();
        Ui.Size(tile, 58, 58);
        Ui.Radius(tile, 16);
        tile.style.backgroundImage = Textures.Vertical(Ui.Hex(top), Ui.Hex(bottom));
        tile.style.alignItems = Align.Center;
        tile.style.justifyContent = Justify.Center;
        Ui.Border(tile, 2.5f, new Color(1, 1, 1, 0));
        tile.Add(Icons.Make(glyph, 30, Color.white));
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

        Label label = Ui.Label(name, 11, Color.white);
        label.style.marginTop = 5;
        cell.Add(label);
        grid.Add(cell);

        AddItem(cell, open, (element, on) =>
        {
            Ui.Border(tile, 2.5f, on ? Color.white : new Color(1, 1, 1, 0));
            tile.style.scale = new Scale(on ? new Vector2(1.08f, 1.08f) : Vector2.one);
        });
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

public class ComingSoonScreen : PhoneScreen
{
    readonly string title;
    readonly string blurb;

    public ComingSoonScreen(PhoneRuntime phone, string title, string blurb) : base(phone)
    {
        this.title = title;
        this.blurb = blurb;
    }

    protected override void Build()
    {
        Header(title);
        Label coming = Ui.Label("Coming soon", 16, Ui.Text, FontStyle.Bold);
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
