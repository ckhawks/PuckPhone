using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Pick the area tag for your number. Shown on first open, and from Settings to change it.
public class SetupScreen : PhoneScreen
{
    public readonly bool IsChange;
    string pendingTag;

    // Leaves once the relay confirms the new number; a cooldown or other error stays on screen.
    public override void Tick()
    {
        if (IsChange && pendingTag != null && PhoneNumber.Tag(Data.MyNumber) == pendingTag)
        {
            pendingTag = null;
            View.Pop();
        }
    }

    public SetupScreen(PhoneRuntime phone, bool isChange) : base(phone)
    {
        IsChange = isChange;
    }

    protected override void Build()
    {
        Header(IsChange ? "Change area" : "Welcome");
        Label intro = Ui.Wrapped(Ui.Label(
            IsChange
                ? "Your 5 digits stay the same. Only the letters change."
                : "Pick an area for your PuckPhone number. Communities have their own tags.",
            13,
            Ui.Muted));
        intro.style.marginLeft = 16;
        intro.style.marginRight = 16;
        intro.style.marginBottom = 10;
        Root.Add(intro);
        ErrorLine();

        List();
        if (!Data.Connected)
        {
            Empty("Connecting...");
            return;
        }
        if (Data.AreaCodes.Count == 0)
        {
            Empty("Loading areas...");
            return;
        }

        string currentTag = PhoneNumber.Tag(Data.MyNumber);
        Section("Communities");
        foreach (AreaCode area in Data.AreaCodes.Where(a => a.Kind == "community"))
        {
            AreaRow(area, currentTag);
        }
        Section("General");
        foreach (AreaCode area in Data.AreaCodes.Where(a => a.Kind != "community"))
        {
            AreaRow(area, currentTag);
        }
    }

    void Section(string title)
    {
        Label label = Ui.Label(title.ToUpperInvariant(), 10, Ui.Muted, FontStyle.Bold);
        label.style.letterSpacing = 1;
        label.style.marginTop = 10;
        label.style.marginBottom = 4;
        label.style.marginLeft = 10;
        Scroll.Add(label);
    }

    void AreaRow(AreaCode area, string currentTag)
    {
        VisualElement tag = Ui.Box();
        tag.style.width = 54;
        tag.style.height = 30;
        tag.style.flexShrink = 0;
        Ui.Radius(tag, 8);
        tag.style.backgroundColor = Ui.SurfaceRaised;
        tag.style.alignItems = Align.Center;
        tag.style.justifyContent = Justify.Center;
        tag.Add(Ui.Label(area.Tag, 13, Ui.Text, FontStyle.Bold));
        string trailing = area.Tag == currentTag ? "Current" : "";
        ListRow(tag, area.Name, null, trailing, () =>
        {
            if (area.Tag == currentTag)
            {
                View.Pop();
                return;
            }
            Phone.ChooseAreaCode(area.Tag);
            pendingTag = area.Tag;
        });
    }
}

public class SettingsScreen : PhoneScreen
{
    public SettingsScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        Header("Settings");

        VisualElement card = Ui.Box();
        card.style.marginLeft = 12;
        card.style.marginRight = 12;
        card.style.marginBottom = 10;
        Ui.Padding(card, 14, 14);
        Ui.Radius(card, 16);
        card.style.backgroundColor = Ui.Surface;
        VisualElement row = Ui.Row(12);
        row.Add(Ui.Avatar(Data.MySteamId, Data.MyName, 46));
        VisualElement text = Ui.Box();
        text.Add(Ui.Label(Data.MyName, 16, Ui.Text, FontStyle.Bold));
        Label number = Ui.Label(Data.HasNumber ? Data.MyNumber : "No number yet", 14, Ui.Muted);
        number.style.letterSpacing = 1;
        number.style.marginTop = 2;
        text.Add(number);
        row.Add(text);
        card.Add(row);
        Root.Add(card);

        List();
        bool dnd = Phone.Config.doNotDisturb;
        string myStatus = Phone.Social.MyStatus;
        ListRow(Icons.Make(Glyph.Smile, 20, Ui.Amber), "Status", myStatus != "" ? myStatus : "Set a line your contacts see", "", () => View.Push(new StatusScreen(Phone)), "status");
        ListRow(Icons.Make(Glyph.Moon, 20, Ui.Purple), "Do Not Disturb", dnd ? "On: calls don't ring, texts are silent" : "Off", dnd ? "On" : "Off", () => Phone.ToggleDoNotDisturb(), "dnd");
        ListRow(AppearanceScreen.Swatch(Theme.Current, 26), "Appearance", Theme.Current.Name + "  ·  " + PhoneShape.Current.Name, "", () => View.Push(new AppearanceScreen(Phone)), "appearance");
        ListRow(null, "Change area", "Keep your digits, switch your letters", "", () => View.Push(new SetupScreen(Phone, true)));
        ListRow(null, "Blocked", Data.Blocked.Count == 0 ? "No one" : Data.Blocked.Count + " blocked", "", () => View.Push(new BlockedScreen(Phone)), "blocked");
        ListRow(null, "Ringtone", "Drop a .wav, .ogg or .mp3 in config/PuckPhone/ringtones", "", () => Phone.Audio.StartRingingPreview());
        ListRow(null, "Relay", Data.Connected ? "Connected" : "Not connected", "", null);
        ListRow(null, "About", Plugin.OsVersion, "", null);
    }

    public override bool OnBack()
    {
        Phone.Audio.StopRinging();
        return false;
    }
}
