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
        PhoneConfig config = Phone.Config;
        ChoiceRow(Icons.Make(Glyph.Moon, 20, Ui.Purple), "Do Not Disturb", dnd ? "No ringtones, yours or other players', and silent texts" : "Calls ring, texts make a sound", OnOff(dnd), dnd ? 1 : 0, 2, _ => Phone.ToggleDoNotDisturb(), "dnd");
        ChoiceRow(AppearanceIcons.Swatch(Theme.Current, 26), "Theme", Theme.Current.Blurb, Theme.Current.Name, Theme.All.IndexOf(Theme.Current), Theme.All.Count, i => SetAppearance(Theme.All[i], PhoneShape.Current), "theme", wrap: true);
        ChoiceRow(AppearanceIcons.Shape(PhoneShape.Current, 30), "Phone style", PhoneShape.Current.Blurb, PhoneShape.Current.Name, PhoneShape.All.IndexOf(PhoneShape.Current), PhoneShape.All.Count, i => SetAppearance(Theme.Current, PhoneShape.All[i]), "shape", wrap: true);
        int size = Nearest(PhoneSizes, config.phoneScale);
        ChoiceRow(null, "Phone size", "How much of the screen the phone takes", PhoneSizeNames[size], size, PhoneSizes.Length, i =>
        {
            config.phoneScale = PhoneSizes[i];
            Changed();
        }, "size");
        ChoiceRow(null, "Phone side", "Which side of the screen it sits on", config.leftSide ? "Left" : "Right", config.leftSide ? 0 : 1, 2, i =>
        {
            config.leftSide = i == 0;
            Changed();
        }, "side");
        ListRow(null, "Controls", "Change the phone's keys", "", () => View.Push(new ControlsScreen(Phone)), "controls");
        int ring = Nearest(RingVolumes, config.ringVolume);
        ChoiceRow(null, "Ring volume", "Ringing and phone sounds", Percent(RingVolumes[ring]), ring, RingVolumes.Length, i =>
        {
            config.ringVolume = RingVolumes[i];
            Phone.Audio.SetVolume(config.ringVolume);
            Changed();
            Phone.Audio.Tap();
        }, "ring");
        int call = Nearest(PhoneConfig.CallVolumeSteps, PhoneConfig.ClampCallVolume(config.callVolume));
        ChoiceRow(null, "Call volume", "How loud people are on calls (Up/Down during a call)", Percent(PhoneConfig.CallVolumeSteps[call]), call, PhoneConfig.CallVolumeSteps.Length, i =>
        {
            config.callVolume = PhoneConfig.CallVolumeSteps[i];
            if (Phone.CallVoice != null)
            {
                Phone.CallVoice.Volume = config.callVolume;
            }
            Changed();
        }, "callvolume");
        ChoiceRow(null, "Game sound in calls", "Send a quiet bit of your rink's sound", OnOff(config.rinkAudio), config.rinkAudio ? 1 : 0, 2, i =>
        {
            config.rinkAudio = i == 1;
            if (Phone.RinkSound != null)
            {
                Phone.RinkSound.Sending = config.rinkAudio;
            }
            Changed();
        }, "rinkaudio");
        ListRow(null, "Change area", "Keep your digits, switch your letters", "", () => View.Push(new SetupScreen(Phone, true)));
        ListRow(null, "Blocked", Data.Blocked.Count == 0 ? "No one" : Data.Blocked.Count + " blocked", "", () => View.Push(new BlockedScreen(Phone)), "blocked");
        ListRow(null, "Ringtone", "Drop a .wav, .ogg or .mp3 in config/PuckPhone/ringtones", "", () => Phone.Audio.StartRingingPreview());
        ListRow(Icons.Make(Glyph.Chat, 20, Ui.Blue), "Send feedback", "Report a bug or suggest a feature", "", () => View.Push(new FeedbackScreen(Phone)), "feedback");
        ListRow(null, "Relay", Data.Connected ? "Connected" : "Not connected", "", null);
        ListRow(null, "About", Plugin.OsVersion, "", null);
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
