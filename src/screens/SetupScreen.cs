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
        SectionLabel("Communities");
        foreach (AreaCode area in Data.AreaCodes.Where(a => a.Kind == "community"))
        {
            AreaRow(area, currentTag);
        }
        SectionLabel("General");
        foreach (AreaCode area in Data.AreaCodes.Where(a => a.Kind != "community"))
        {
            AreaRow(area, currentTag);
        }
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
        PhoneConfig config = Phone.Config;
        ListRow(Ui.IconTile(Glyph.Smile, Ui.Amber), "Status", myStatus != "" ? myStatus : "Set a line your contacts see", "", () => View.Push(new StatusScreen(Phone)), "status");

        SectionLabel("Sound");
        ChoiceRow(Ui.IconTile(Glyph.Moon, Ui.Hex("#7d5fff")), "Do Not Disturb", dnd ? "No ringtones in the rink, silent texts" : null, OnOff(dnd), dnd ? 1 : 0, 2, _ => Phone.ToggleDoNotDisturb(), "dnd");
        int ring = Nearest(RingVolumes, config.ringVolume);
        ChoiceRow(Ui.IconTile(Glyph.Bell, Ui.Red), "Ringer", null, Percent(RingVolumes[ring]), ring, RingVolumes.Length, i =>
        {
            config.ringVolume = RingVolumes[i];
            Phone.Audio.SetVolume(config.ringVolume);
            Changed();
            Phone.Audio.Tap();
        }, "ring");
        ListRow(Ui.IconTile(Glyph.Piano, Ui.Hex("#ff5f8f")), "Ringtone", "Enter plays it. Yours goes in config/PuckPhone/ringtones", "", () => Phone.Audio.StartRingingPreview(), "ringtone");

        SectionLabel("Calls");
        int call = Nearest(PhoneConfig.CallVolumeSteps, PhoneConfig.ClampCallVolume(config.callVolume));
        ChoiceRow(Ui.IconTile(Glyph.Speaker, Ui.Green), "Voices", null, Percent(PhoneConfig.CallVolumeSteps[call]), call, PhoneConfig.CallVolumeSteps.Length, i =>
        {
            config.callVolume = PhoneConfig.CallVolumeSteps[i];
            if (Phone.CallVoice != null)
            {
                Phone.CallVoice.Volume = config.callVolume;
            }
            Changed();
        }, "callvolume");
        ChoiceRow(Ui.IconTile(Glyph.Wave, Ui.Hex("#2aa7b8")), "Rink sound", "They hear a bit of your game", OnOff(config.rinkAudio), config.rinkAudio ? 1 : 0, 2, i =>
        {
            config.rinkAudio = i == 1;
            if (Phone.RinkSound != null)
            {
                Phone.RinkSound.Sending = config.rinkAudio;
            }
            Changed();
        }, "rinkaudio");

        SectionLabel("Look");
        ChoiceRow(Ui.IconTile(Glyph.Palette, Ui.Hex("#3d7bff")), "Theme", null, Theme.Current.Name, Theme.All.IndexOf(Theme.Current), Theme.All.Count, i => SetAppearance(Theme.All[i], PhoneShape.Current), "theme", wrap: true);
        ChoiceRow(Ui.IconTile(Glyph.Phone, Ui.Hex("#5d6672")), "Phone", null, PhoneShape.Current.Name, PhoneShape.All.IndexOf(PhoneShape.Current), PhoneShape.All.Count, i => SetAppearance(Theme.Current, PhoneShape.All[i]), "shape", wrap: true);
        int size = Nearest(PhoneSizes, config.phoneScale);
        ChoiceRow(Ui.IconTile(Glyph.Plus, Ui.Hex("#5d6672")), "Size", null, PhoneSizeNames[size], size, PhoneSizes.Length, i =>
        {
            config.phoneScale = PhoneSizes[i];
            Changed();
        }, "size");
        ChoiceRow(Ui.IconTile(Glyph.Pin, Ui.Hex("#5d6672")), "Side", null, config.leftSide ? "Left" : "Right", config.leftSide ? 0 : 1, 2, i =>
        {
            config.leftSide = i == 0;
            Changed();
        }, "side");

        SectionLabel("Phone");
        ListRow(Ui.IconTile(Glyph.Keyboard, Ui.Hex("#5d6672")), "Controls", null, "", () => View.Push(new ControlsScreen(Phone)), "controls");
        ListRow(Ui.IconTile(Glyph.Chat, Ui.Hex("#3d7bff")), "Area", "Change the letters, keep your digits", "", () => View.Push(new SetupScreen(Phone, true)), "area");
        ListRow(Ui.IconTile(Glyph.Block, Ui.Red), "Blocked", null, Data.Blocked.Count == 0 ? "No one" : Data.Blocked.Count.ToString(), () => View.Push(new BlockedScreen(Phone)), "blocked");
        ListRow(Ui.IconTile(Glyph.Heart, Ui.Hex("#ff5f8f")), "Send feedback", null, "", () => View.Push(new FeedbackScreen(Phone)), "feedback");
        SectionLabel("About");
        ListRow(null, "Relay", null, Data.Connected ? "Connected" : "Not connected", null, "relay");
        ListRow(null, "Version", null, Plugin.OsVersion, null, "about");
    }

    static readonly float[] PhoneSizes =
    {
        0.32f,
        0.42f,
        0.52f,
        0.62f,
    };

    static readonly string[] PhoneSizeNames =
    {
        "Small",
        "Medium",
        "Large",
        "Huge",
    };

    static readonly float[] RingVolumes =
    {
        0f,
        0.2f,
        0.4f,
        0.6f,
        0.8f,
        1f,
    };

    static int Nearest(float[] steps, float value)
    {
        int best = 0;
        for (int i = 1; i < steps.Length; i++)
        {
            if (Mathf.Abs(steps[i] - value) < Mathf.Abs(steps[best] - value))
            {
                best = i;
            }
        }
        return best;
    }

    static string Percent(float value)
    {
        return value <= 0f ? "Off" : Mathf.RoundToInt(value * 100f) + "%";
    }

    static string OnOff(bool on)
    {
        return on ? "On" : "Off";
    }

    void SetAppearance(PhoneTheme theme, PhoneShape shape)
    {
        Phone.Config.theme = theme.Id;
        Phone.Config.phoneShape = shape.Id;
        Phone.Config.Save();
        View.SetAppearance(theme, shape);
    }

    void Changed()
    {
        Phone.Config.Save();
        Data.Touch();
    }

    public override bool OnBack()
    {
        Phone.Audio.StopRinging();
        return false;
    }
}

// Rebind the phone's keys. Pick a row, then press the new key (Esc cancels). A key already used
// by another action swaps over to it.
public class ControlsScreen : PhoneScreen
{
    PhoneAction? waiting;

    public ControlsScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        Header("Controls");
        Label note = Ui.Wrapped(Ui.Label("Typing always uses Enter to send, Backspace to delete and Esc to cancel.", 12, Ui.Muted));
        note.style.marginLeft = 18;
        note.style.marginRight = 18;
        note.style.marginBottom = 6;
        Root.Add(note);

        List();
        foreach (PhoneAction action in PhoneInput.All)
        {
            string trailing = waiting == action ? "Press a key..." : PhoneInput.KeyName(action);
            ListRow(null, PhoneInput.ActionName(action), null, trailing, () => Listen(action), action.ToString());
        }
        ListRow(null, "Reset to defaults", "Arrows, Enter and Backspace", "", () =>
        {
            PhoneInput.ResetAll();
            Saved();
        }, "reset");
    }

    void Listen(PhoneAction action)
    {
        waiting = action;
        Rebuild();
        View.CaptureKey(key =>
        {
            waiting = null;
            if (key != UnityEngine.InputSystem.Key.None)
            {
                PhoneInput.Rebind(action, key);
                Phone.Audio.Tap();
            }
            Saved();
        });
    }

    void Saved()
    {
        Phone.Config.Save();
        PhoneRuntime.LogKeyConflicts();
        Rebuild();
    }
}

// Bug reports and feature ideas, typed on the phone and sent through the relay.
public class FeedbackScreen : PhoneScreen
{
    public FeedbackScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        Header("Feedback");
        Label note = Ui.Wrapped(Ui.Label("Goes to the PuckPhone developer along with your build number and server, so bugs are easier to track down.", 12, Ui.Muted));
        note.style.marginLeft = 18;
        note.style.marginRight = 18;
        note.style.marginBottom = 6;
        Root.Add(note);
        ErrorLine();

        List();
        ListRow(Icons.Make(Glyph.Cross, 20, Ui.Red), "Report a bug", "What happened, and what you expected", "", () =>
        {
            View.BeginTyping("What went wrong?", typed => Phone.SendFeedback("bug", typed));
        }, "bug");
        ListRow(Icons.Make(Glyph.Plus, 20, Ui.Green), "Suggest a feature", "An app, a setting, anything", "", () =>
        {
            View.BeginTyping("What should the phone do?", typed => Phone.SendFeedback("idea", typed));
        }, "idea");
    }
}
