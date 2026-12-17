using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// FaceTime app: recent calls first, then everyone else in contacts.
public class FaceTimeScreen : PhoneScreen
{
    public FaceTimeScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        Header("FaceTime");
        ErrorLine();
        List();

        VisualElement plus = Ui.Box();
        Ui.Size(plus, 36, 36);
        Ui.Radius(plus, 18);
        plus.style.backgroundColor = Ui.SurfaceRaised;
        plus.style.alignItems = Align.Center;
        plus.style.justifyContent = Justify.Center;
        plus.Add(Icons.Make(Glyph.Video, 18, Ui.Green));
        ListRow(plus, "New call", "Pick a contact", "", () => View.Push(new CallPickerScreen(Phone)), "new-call");

        // Every call as its own entry, newest first, like a phone's call log.
        if (Data.Recents.Count == 0)
        {
            Empty("No calls yet.");
            return;
        }
        Section("Recent");
        int index = 0;
        foreach (RecentCall recent in Data.Recents)
        {
            Contact contact = Data.ContactOrStranger(recent.PeerSteamId);
            string kind = recent.Missed ? "Missed" : recent.Outgoing ? "Outgoing" : "Incoming";
            string detail = kind + (recent.Seconds > 0 ? "  ·  " + Ui.Duration(recent.Seconds) : "");
            string when = recent.At > 0 ? MessagesScreen.Ago(recent.At) : "";
            string peer = recent.PeerSteamId;
            VisualElement row = ListRow(CallIcon(recent), contact.Name, detail, when, () => Phone.StartCall(peer), "call:" + index++);
            if (recent.Missed)
            {
                row.Query<Label>().First().style.color = Ui.Red;
                if (LastSubtitle != null)
                {
                    LastSubtitle.style.color = Ui.Red;
                }
            }
        }
    }

    // Arrow in a circle: up-right for outgoing, down-left for incoming, red when missed.
    static VisualElement CallIcon(RecentCall recent)
    {
        Color color = recent.Missed ? Ui.Red : recent.Outgoing ? Ui.Green : Ui.Blue;
        VisualElement circle = Ui.Box();
        Ui.Size(circle, 36, 36);
        Ui.Radius(circle, 18);
        circle.style.backgroundColor = new Color(color.r, color.g, color.b, 0.16f);
        circle.style.alignItems = Align.Center;
        circle.style.justifyContent = Justify.Center;
        VisualElement arrow = Ui.Box();
        Ui.Size(arrow, 16, 16);
        bool outgoing = recent.Outgoing;
        arrow.generateVisualContent += context =>
        {
            Painter2D p = context.painter2D;
            p.strokeColor = color;
            p.lineWidth = 2.2f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            Vector2 from = outgoing ? new Vector2(3, 13) : new Vector2(13, 3);
            Vector2 to = outgoing ? new Vector2(13, 3) : new Vector2(3, 13);
            p.BeginPath();
            p.MoveTo(from);
            p.LineTo(to);
            p.MoveTo(to + (outgoing ? new Vector2(-7, 0) : new Vector2(7, 0)));
            p.LineTo(to);
            p.LineTo(to + (outgoing ? new Vector2(0, 7) : new Vector2(0, -7)));
            p.Stroke();
        };
        circle.Add(arrow);
        return circle;
    }

    void Section(string title)
    {
        Label label = Ui.Label(title.ToUpperInvariant(), 10, Ui.Muted, FontStyle.Bold);
        label.style.letterSpacing = 1;
        label.style.marginTop = 8;
        label.style.marginBottom = 4;
        label.style.marginLeft = 10;
        Scroll.Add(label);
    }
}

// Pick who to FaceTime, online first.
public class CallPickerScreen : PhoneScreen
{
    public CallPickerScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        Header("New call");
        ErrorLine();
        List();
        List<Contact> contacts = Data.Contacts.Values
            .OrderByDescending(c => c.Online && !c.Away)
            .ThenByDescending(c => c.Online)
            .ThenBy(c => c.Name, System.StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (contacts.Count == 0)
        {
            Empty("Add a contact first, then call them here.");
            return;
        }
        foreach (Contact contact in contacts)
        {
            VisualElement avatar = Ui.Avatar(contact.SteamId, contact.Name, 36);
            Ui.AddStatusDot(avatar, contact, 10);
            string steamId = contact.SteamId;
            ListRow(avatar, contact.Name, contact.Presence(), "", () =>
            {
                View.Pop();
                Phone.StartCall(steamId);
            }, steamId);
        }
    }
}

// Ringing, calling, in-call and call-ended states. Covers the whole screen while a call exists.
public class CallScreen : PhoneScreen
{
    Label timer;
    CallPhase builtPhase = CallPhase.None;
    VisualElement placeholder;
    VisualElement remote;
    VisualElement selfView;
    VisualElement poor;
    VisualElement signalBars;
    VisualElement incomingMeter;
    VisualElement outgoingMeter;
    int shownFrame = -1;

    public CallScreen(PhoneRuntime phone) : base(phone)
    {
        Columns = 3;
    }

    protected override void Build()
    {
        CallState call = Data.Call;
        Contact contact = Data.ContactOrStranger(call.PeerSteamId);
        (Color top, Color bottom) = Ui.AvatarColors(contact.SteamId);

        // Full-bleed feed: the caller's colors and initial until their first video frame arrives.
        VisualElement feed = Ui.Abs(Ui.Box(), top: -40, right: 0, bottom: -26, left: 0);
        feed.style.backgroundImage = Textures.Vertical(Color.Lerp(top, Color.black, 0.45f), Color.Lerp(bottom, Color.black, 0.8f));
        Root.Add(feed);

        placeholder = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        placeholder.style.alignItems = Align.Center;
        placeholder.style.justifyContent = Justify.Center;
        placeholder.Add(Ui.Avatar(contact.SteamId, contact.Name, 120));
        if (call.Phase == CallPhase.Active)
        {
            Label connecting = Ui.Label("Connecting video...", 11, new Color(1, 1, 1, 0.6f));
            connecting.style.marginTop = 10;
            placeholder.Add(connecting);
        }
        feed.Add(placeholder);

        remote = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        remote.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        remote.style.display = DisplayStyle.None;
        feed.Add(remote);
        shownFrame = -1;

        // Dark fade behind the name and timer so they read over bright video.
        VisualElement shade = Ui.Abs(Ui.Box(), top: 0, right: 0, left: 0);
        shade.style.height = 170;
        shade.style.backgroundImage = Textures.Vertical(new Color(0, 0, 0, 0.55f), new Color(0, 0, 0, 0));
        feed.Add(shade);
        VisualElement bottomShade = Ui.Abs(Ui.Box(), right: 0, bottom: 0, left: 0);
        bottomShade.style.height = 170;
        bottomShade.style.backgroundImage = Textures.Vertical(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.5f));
        feed.Add(bottomShade);

        selfView = null;
        poor = null;
        signalBars = null;
        if (call.Phase == CallPhase.Active && Phone.Video != null)
        {
            selfView = Ui.Abs(Ui.Box(), top: 64, right: 12);
            Ui.Size(selfView, 66, 88);
            Ui.Radius(selfView, 12);
            Ui.Border(selfView, 1.5f, new Color(1, 1, 1, 0.8f));
            selfView.style.overflow = Overflow.Hidden;
            selfView.style.backgroundColor = Color.black;
            selfView.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(Phone.Video.Preview));
            selfView.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            // Your mic level along the bottom of your own camera.
            outgoingMeter = Meter(5, 3, 8);
            Ui.Abs(outgoingMeter, bottom: 4, left: 0, right: 0);
            outgoingMeter.style.justifyContent = Justify.Center;
            selfView.Add(outgoingMeter);
            if (Phone.CallVoice != null && Phone.CallVoice.Muted)
            {
                Label muted = Ui.Abs(Ui.Label("Muted", 9, Color.white, FontStyle.Bold), top: 4, left: 6);
                selfView.Add(muted);
            }
            Root.Add(selfView);

            poor = Ui.Abs(Ui.Row(5), top: 6, left: 12);
            Ui.Padding(poor, 3, 8);
            Ui.Radius(poor, 9);
            poor.style.backgroundColor = new Color(0, 0, 0, 0.45f);
            signalBars = Ui.Row(1.5f);
            signalBars.style.alignItems = Align.FlexEnd;
            for (int i = 0; i < 3; i++)
            {
                VisualElement bar = Ui.Box();
                Ui.Size(bar, 3, 3 + i * 2.5f);
                Ui.Radius(bar, 1);
                bar.style.backgroundColor = Color.white;
                signalBars.Add(bar);
            }
            poor.Add(signalBars);
            poor.Add(Ui.Label("Poor connection", 9, Color.white));
            poor.style.display = DisplayStyle.None;
            Root.Add(poor);
        }

        VisualElement info = Ui.Box();
        info.style.alignItems = Align.Center;
        info.style.marginTop = 6;
        Label name = Ui.Label(contact.Name, 22, Color.white, FontStyle.Bold);
        info.Add(name);
        timer = Ui.Label(StatusText(call), 15, new Color(1, 1, 1, 0.85f));
        timer.style.marginTop = 2;
        info.Add(timer);
        string sub = contact.Number + (contact.Online && contact.ServerName != "" ? "  ·  " + contact.ServerName : "");
        Label where = Ui.Label(sub, 10, new Color(1, 1, 1, 0.6f));
        where.style.marginTop = 2;
        info.Add(where);
        incomingMeter = null;
        if (call.Phase == CallPhase.Active)
        {
            // Their voice level: lights up while you are hearing them.
            incomingMeter = Meter(7, 5, 14);
            incomingMeter.style.marginTop = 8;
            info.Add(incomingMeter);
        }
        Root.Add(info);

        VisualElement spacer = Ui.Box();
        spacer.style.flexGrow = 1;
        Root.Add(spacer);

        if (call.Phase == CallPhase.Ended)
        {
            return;
        }

        VisualElement controls = Ui.Row();
        controls.style.justifyContent = Justify.SpaceAround;
        controls.style.marginLeft = 14;
        controls.style.marginRight = 14;
        controls.style.marginBottom = 30;
        Ui.Padding(controls, 12, 8);
        Ui.Radius(controls, 26);
        controls.style.backgroundColor = new Color(0.08f, 0.09f, 0.11f, 0.6f);
        Root.Add(controls);

        if (call.Phase == CallPhase.Incoming)
        {
            Columns = 2;
            Button(controls, Glyph.HangUp, Ui.Red, "Decline", () => Phone.EndCall());
            Button(controls, Glyph.Answer, Ui.Green, "Answer", () => Phone.AnswerCall());
            if (builtPhase != call.Phase)
            {
                Select(1);
            }
            Label hint = Ui.Label("Enter to answer  ·  Backspace to decline", 10, new Color(1, 1, 1, 0.6f));
            hint.style.alignSelf = Align.Center;
            hint.style.marginBottom = 14;
            Root.Insert(Root.IndexOf(controls), hint);
        }
        else
        {
            Columns = 3;
            // Shows the camera in use; pressing it moves to the next one.
            string flipLabel = Phone.Video == null ? "Camera" : Phone.Video.Mode.ToString();
            Button(controls, Glyph.Swap, new Color(1, 1, 1, 0.18f), flipLabel, Phone.Video != null ? Phone.FlipCamera : null);
            bool muted = Phone.CallVoice != null && Phone.CallVoice.Muted;
            Button(controls, Glyph.Mic, muted ? Ui.Hex("#ff9f0a") : new Color(1, 1, 1, 0.18f), muted ? "Unmute" : "Mute", Phone.CallVoice != null ? Phone.ToggleMute : null);
            Button(controls, Glyph.HangUp, Ui.Red, "End", () => Phone.EndCall());
            if (builtPhase != call.Phase)
            {
                Select(2);
            }
        }
        builtPhase = call.Phase;
    }

    // A row of small bars that light up from the left with the level.
    static VisualElement Meter(int count, float width, float height)
    {
        VisualElement meter = Ui.Row(2);
        meter.style.alignItems = Align.FlexEnd;
        for (int i = 0; i < count; i++)
        {
            VisualElement bar = Ui.Box();
            Ui.Size(bar, width, height * (0.45f + 0.55f * (i + 1) / count));
            Ui.Radius(bar, 1);
            bar.style.backgroundColor = Color.white;
            bar.style.opacity = 0.25f;
            meter.Add(bar);
        }
        return meter;
    }

    static readonly Color MeterPeak = new Color(1f, 0.82f, 0.35f, 1f);

    static void SetMeter(VisualElement meter, float level)
    {
        if (meter == null)
        {
            return;
        }
        int lit = Mathf.RoundToInt(Mathf.Clamp01(level) * meter.childCount);
        // Same number of bars lit as last frame: nothing to restyle.
        if (meter.userData is int shown && shown == lit)
        {
            return;
        }
        meter.userData = lit;
        for (int i = 0; i < meter.childCount; i++)
        {
            bool on = i < lit;
            meter[i].style.opacity = on ? 1f : 0.25f;
            meter[i].style.backgroundColor = on ? (i >= meter.childCount - 1 ? MeterPeak : Ui.Green) : Color.white;
        }
    }

    void Button(VisualElement row, Glyph glyph, Color color, string label, System.Action action)
    {
        VisualElement cell = Ui.Box();
        cell.style.alignItems = Align.Center;
        VisualElement circle = Ui.Box();
        Ui.Size(circle, 54, 54);
        Ui.Radius(circle, 27);
        circle.style.backgroundColor = color;
        circle.style.alignItems = Align.Center;
        circle.style.justifyContent = Justify.Center;
        Ui.Border(circle, 2.5f, new Color(1, 1, 1, 0));
        circle.Add(Icons.Make(glyph, 26, Color.white));
        if (action == null)
        {
            circle.style.opacity = 0.45f;
        }
        cell.Add(circle);
        Label text = Ui.Label(label, 10, new Color(1, 1, 1, 0.8f));
        text.style.marginTop = 5;
        cell.Add(text);
        row.Add(cell);
        AddItem(cell, action, (element, on) => Ui.Border(circle, 2.5f, on ? Color.white : new Color(1, 1, 1, 0)));
    }

    string StatusText(CallState call)
    {
        switch (call.Phase)
        {
            case CallPhase.Outgoing:
                return "Calling...";
            case CallPhase.Incoming:
                return "FaceTime";
            case CallPhase.Active:
                return Ui.Duration(Time.realtimeSinceStartup - call.StartedAt);
            case CallPhase.Ended:
                float seconds = call.StartedAt > 0 ? call.EndedAt - call.StartedAt : 0;
                return seconds > 0 ? call.EndReason + "  " + Ui.Duration(seconds) : call.EndReason;
            default:
                return "";
        }
    }

    public override void Tick()
    {
        if (timer != null && Data.Call.Phase == CallPhase.Active)
        {
            timer.text = StatusText(Data.Call);
        }

        VideoReceiver video = Phone.RemoteVideo;
        if (remote != null && video != null && video.HasFrame && video.FrameNumber != shownFrame)
        {
            if (shownFrame < 0)
            {
                remote.style.backgroundImage = new StyleBackground(video.Texture);
                remote.style.display = DisplayStyle.Flex;
                placeholder.style.display = DisplayStyle.None;
            }
            shownFrame = video.FrameNumber;
            // Same texture, new pixels: the panel has to be told to redraw it.
            remote.MarkDirtyRepaint();
        }
        selfView?.MarkDirtyRepaint();

        CallAudio audio = Phone.CallVoice;
        if (audio != null)
        {
            SetMeter(incomingMeter, audio.IncomingLevel);
            SetMeter(outgoingMeter, audio.Muted ? 0f : audio.OutgoingLevel);
        }

        if (poor != null && video != null)
        {
            bool bad = video.PoorConnection;
            poor.style.display = bad ? DisplayStyle.Flex : DisplayStyle.None;
            if (bad)
            {
                int lit = video.Fps >= 5 ? 2 : video.Fps >= 2 ? 1 : 0;
                for (int i = 0; i < signalBars.childCount; i++)
                {
                    signalBars[i].style.opacity = i <= lit - 1 || i == 0 ? 1f : 0.3f;
                }
            }
        }
    }

    // Backspace declines a ringing call or ends an active one.
    public override bool OnBack()
    {
        if (Data.Call.Phase == CallPhase.Ended)
        {
            Phone.DismissEndedCall();
        }
        else
        {
            Phone.EndCall();
        }
        return true;
    }
}
