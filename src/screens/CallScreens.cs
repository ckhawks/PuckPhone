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
        SectionLabel("Recent");
        int index = 0;
        foreach (RecentCall recent in Data.Recents)
        {
            Contact contact = Data.ContactOrStranger(recent.PeerSteamId);
            string kind = recent.Missed ? "Missed" : recent.Outgoing ? "Outgoing" : "Incoming";
            string detail = kind + (recent.Seconds > 0 ? "  ·  " + Ui.Duration(recent.Seconds) : "");
            string when = recent.At > 0 ? MessagesScreen.Ago(recent.At) : "";
            string peer = recent.PeerSteamId;
            VisualElement row = ListRow(CallAvatar(recent, contact), contact.Name, detail, when, () => Phone.StartCall(peer), "call:" + index++);
            if (recent.Missed)
            {
                // The row's text column is after the picture; its first label is the name.
                row[1].Q<Label>().style.color = Ui.Red;
                if (LastSubtitle != null)
                {
                    LastSubtitle.style.color = Ui.Red;
                }
            }
        }
    }

    // Their face with a small arrow: up-right for outgoing, down-left for incoming, red when missed.
    static VisualElement CallAvatar(RecentCall recent, Contact contact)
    {
        VisualElement avatar = Ui.Avatar(contact.SteamId, contact.Name, 38);
        // The avatar may clip its picture, so the arrow sits beside it in a wrapper.
        VisualElement holder = Ui.Box();
        Ui.Size(holder, 38, 38);
        holder.style.flexShrink = 0;
        holder.Add(avatar);
        holder.Add(CallArrow(recent));
        return holder;
    }

    static VisualElement CallArrow(RecentCall recent)
    {
        Color color = Color.white;
        VisualElement circle = Ui.Abs(Ui.Box(), bottom: -3, right: -3);
        Ui.Size(circle, 19, 19);
        Ui.Radius(circle, 9.5f);
        circle.style.backgroundColor = recent.Missed ? Ui.Red : recent.Outgoing ? Ui.Green : Ui.Hex("#3d7bff");
        Ui.Border(circle, 2, Ui.ScreenDark);
        circle.style.alignItems = Align.Center;
        circle.style.justifyContent = Justify.Center;
        VisualElement arrow = Ui.Box();
        Ui.Size(arrow, 9, 9);
        bool outgoing = recent.Outgoing;
        arrow.generateVisualContent += context =>
        {
            Painter2D p = context.painter2D;
            p.strokeColor = color;
            p.lineWidth = 1.6f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            Vector2 from = outgoing ? new Vector2(1, 8) : new Vector2(8, 1);
            Vector2 to = outgoing ? new Vector2(8, 1) : new Vector2(1, 8);
            p.BeginPath();
            p.MoveTo(from);
            p.LineTo(to);
            p.MoveTo(to + (outgoing ? new Vector2(-5, 0) : new Vector2(5, 0)));
            p.LineTo(to);
            p.LineTo(to + (outgoing ? new Vector2(0, 5) : new Vector2(0, -5)));
            p.Stroke();
        };
        circle.Add(arrow);
        return circle;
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
    Label volumeLabel;
    float volumeFlashUntil;

    public CallScreen(PhoneRuntime phone) : base(phone)
    {
        Columns = 3;
    }

    // Group calls: one tile per other person, with their video and a glow while they talk.
    sealed class Tile
    {
        public string SteamId;
        public VisualElement Video;
        public VisualElement Frame;
        public int Shown = -1;
    }

    readonly List<Tile> tiles = new List<Tile>();
    bool picking;

    protected override void Build()
    {
        CallState call = Data.Call;
        tiles.Clear();
        volumeLabel = null;
        if (picking && call.Phase == CallPhase.Active)
        {
            BuildPicker();
            return;
        }
        picking = false;
        List<CallMember> others = call.Members.FindAll(m => !m.Ringing);
        bool group = others.Count >= 2;
        string soleId = Phone.SoleOther();
        Contact contact = Data.ContactOrStranger(string.IsNullOrEmpty(soleId) ? call.PeerSteamId : soleId);
        (Color top, Color bottom) = Ui.AvatarColors(contact.SteamId);

        // Full-bleed feed: the caller's colors and initial until their first video frame arrives.
        VisualElement feed = Ui.Abs(Ui.Box(), top: -PhoneShape.Current.StatusHeight, right: 0, bottom: -26, left: 0);
        feed.style.backgroundImage = Textures.Vertical(Color.Lerp(top, Color.black, 0.45f), Color.Lerp(bottom, Color.black, 0.8f));
        Root.Add(feed);

        placeholder = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        placeholder.style.alignItems = Align.Center;
        placeholder.style.justifyContent = Justify.Center;
        PhoneShape shape = PhoneShape.Current;
        placeholder.Add(Ui.Avatar(contact.SteamId, contact.Name, shape.Short ? 84 : shape.Narrow ? 100 : 120));
        // No room for it between the picture and the buttons on short phones.
        if (call.Phase == CallPhase.Active && !shape.Short)
        {
            Label connecting = Ui.Label("Connecting video...", 12, new Color(1, 1, 1, 0.6f));
            connecting.style.marginTop = 10;
            placeholder.Add(connecting);
        }
        feed.Add(placeholder);

        remote = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        remote.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        remote.style.display = DisplayStyle.None;
        feed.Add(remote);
        shownFrame = -1;
        if (group)
        {
            placeholder.style.display = DisplayStyle.None;
            remote = null;
            BuildTiles(feed, others);
        }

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
            // Above the buttons, clear of the name and server at the top.
            selfView = Ui.Abs(Ui.Box(), bottom: 158, right: 12);
            Ui.Size(selfView, shape.Narrow ? 48 : 66, shape.Narrow ? 64 : 88);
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
                Label muted = Ui.Abs(Ui.Label("Muted", 11, Color.white, FontStyle.Bold), top: 4, left: 6);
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
            poor.Add(Ui.Label("Poor connection", 11, Color.white));
            poor.style.display = DisplayStyle.None;
            Root.Add(poor);
        }

        VisualElement info = Ui.Box();
        info.style.alignItems = Align.Center;
        info.style.marginTop = 6;
        string title = group ? string.Join(", ", others.ConvertAll(m => m.Contact.Name)) : contact.Name;
        Label name = Ui.Label(title, group ? 17 : 22, Color.white, FontStyle.Bold);
        info.Add(name);
        if (call.Phase == CallPhase.Incoming && call.GroupNames.Count > 0)
        {
            Label with = Ui.Label("with " + string.Join(", ", call.GroupNames), 12, new Color(1, 1, 1, 0.75f));
            info.Add(with);
        }
        List<CallMember> ringingOthers = call.Members.FindAll(m => m.Ringing);
        if (call.Phase == CallPhase.Active && ringingOthers.Count > 0)
        {
            Label adding = Ui.Label("Calling " + string.Join(", ", ringingOthers.ConvertAll(m => m.Contact.Name)) + "...", 12, new Color(1, 1, 1, 0.75f));
            info.Add(adding);
        }
        timer = Ui.Label(StatusText(call), 15, new Color(1, 1, 1, 0.85f));
        timer.style.marginTop = 2;
        info.Add(timer);
        string sub = group ? (others.Count + 1) + " people" : contact.Number + (contact.Online && contact.ServerName != "" ? "  ·  " + Ui.PlainText(contact.ServerName) : "");
        Label where = Ui.Label(sub, 12, new Color(1, 1, 1, 0.7f));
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
            bool narrow = PhoneShape.Current.Narrow;
            string to = narrow ? " " : " to ";
            Label hint = Ui.Label(PhoneInput.KeyName(PhoneAction.Select) + to + "answer  ·  " + PhoneInput.KeyName(PhoneAction.Back) + to + "decline", narrow ? 11 : 12, new Color(1, 1, 1, 0.7f));
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            hint.style.alignSelf = Align.Center;
            hint.style.marginBottom = 14;
            Root.Insert(Root.IndexOf(controls), hint);
        }
        else
        {
            Columns = 4;
            volumeLabel = Ui.Label("", 12, new Color(1, 1, 1, 0.7f));
            volumeLabel.style.alignSelf = Align.Center;
            volumeLabel.style.marginBottom = 8;
            Root.Insert(Root.IndexOf(controls), volumeLabel);
            ShowVolume();
            // Shows the camera in use; pressing it moves to the next one.
            string flipLabel = Phone.Video == null ? "Camera" : Phone.Video.Mode.ToString();
            Button(controls, Glyph.Swap, new Color(1, 1, 1, 0.18f), flipLabel, Phone.Video != null ? Phone.FlipCamera : null);
            bool muted = Phone.CallVoice != null && Phone.CallVoice.Muted;
            Button(controls, Glyph.Mic, muted ? Ui.Hex("#ff9f0a") : new Color(1, 1, 1, 0.18f), muted ? "Unmute" : "Mute", Phone.CallVoice != null ? Phone.ToggleMute : null);
            bool canAdd = call.Phase == CallPhase.Active && call.Members.Count < 3;
            Button(controls, Glyph.Plus, new Color(1, 1, 1, 0.18f), "Add", canAdd ? () =>
            {
                picking = true;
                Rebuild();
            } : (System.Action)null);
            Button(controls, Glyph.HangUp, Ui.Red, group ? "Leave" : "End", () => Phone.EndCall());
            if (builtPhase != call.Phase)
            {
                Select(3);
            }
        }
        builtPhase = call.Phase;
    }

    // 2 people: stacked halves. 3: a 2x2 grid with one empty corner.
    void BuildTiles(VisualElement feed, List<CallMember> others)
    {
        int count = Mathf.Min(others.Count, 3);
        for (int i = 0; i < count; i++)
        {
            Contact who = others[i].Contact;
            VisualElement frame = Ui.Abs(Ui.Box());
            if (count == 2)
            {
                frame.style.left = 0;
                frame.style.right = 0;
                frame.style.top = Length.Percent(i * 50);
                frame.style.height = Length.Percent(50);
            }
            else
            {
                frame.style.left = Length.Percent(i % 2 * 50);
                frame.style.top = Length.Percent(i / 2 * 50);
                frame.style.width = Length.Percent(50);
                frame.style.height = Length.Percent(50);
            }
            (Color a, Color b) = Ui.AvatarColors(who.SteamId);
            frame.style.backgroundImage = Textures.Vertical(Color.Lerp(a, Color.black, 0.5f), Color.Lerp(b, Color.black, 0.8f));
            frame.style.alignItems = Align.Center;
            frame.style.justifyContent = Justify.Center;
            Ui.Border(frame, 2, new Color(0, 0, 0, 0.6f));
            frame.Add(Ui.Avatar(who.SteamId, who.Name, 56));
            VisualElement video = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
            video.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            video.style.display = DisplayStyle.None;
            frame.Add(video);
            Label label = Ui.Abs(Ui.Label(who.Name, 12, Color.white, FontStyle.Bold), bottom: 6, left: 8);
            frame.Add(label);
            feed.Add(frame);
            tiles.Add(new Tile { SteamId = who.SteamId, Video = video, Frame = frame });
        }
    }

    void TickTiles()
    {
        CallAudio audio = Phone.CallVoice;
        foreach (Tile tile in tiles)
        {
            if (Phone.RemoteVideos.TryGetValue(tile.SteamId, out VideoReceiver video) && video.HasFrame && video.FrameNumber != tile.Shown)
            {
                if (tile.Shown < 0)
                {
                    tile.Video.style.backgroundImage = new StyleBackground(video.Texture);
                    tile.Video.style.display = DisplayStyle.Flex;
                }
                tile.Shown = video.FrameNumber;
                tile.Video.MarkDirtyRepaint();
            }
            bool talking = audio != null && audio.LastHeard.TryGetValue(tile.SteamId, out float at) && Time.unscaledTime - at < 0.3f;
            Color border = talking ? Ui.Green : new Color(0, 0, 0, 0.6f);
            if (tile.Frame.resolvedStyle.borderTopColor != border)
            {
                Ui.Border(tile.Frame, 2, border);
            }
        }
    }

    // Who to add: contacts who are online and not on this call.
    void BuildPicker()
    {
        Columns = 1;
        Header("Add to call");
        List();
        List<Contact> candidates = new List<Contact>();
        foreach (Contact c in Data.Contacts.Values)
        {
            if (c.SteamId == "bot-test-buddy" || c.SteamId == Data.Call.PeerSteamId || Data.Call.Members.Exists(m => m.Contact.SteamId == c.SteamId))
            {
                continue;
            }
            if (c.Online && !c.DoNotDisturb)
            {
                candidates.Add(c);
            }
        }
        if (candidates.Count == 0)
        {
            Empty("No one else is online right now.");
            return;
        }
        candidates.Sort((x, y) => string.Compare(x.Name, y.Name, System.StringComparison.OrdinalIgnoreCase));
        foreach (Contact c in candidates)
        {
            string id = c.SteamId;
            VisualElement avatar = Ui.Avatar(id, c.Name, 36);
            Ui.AddStatusDot(avatar, c, 10);
            ListRow(avatar, c.Name, c.Presence(), "", () =>
            {
                Phone.AddToCall(id);
                picking = false;
                Rebuild();
            }, id);
        }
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
        // Four in a row have to fit a narrow phone.
        float size = PhoneShape.Current.Narrow ? 44 : 54;
        VisualElement circle = Ui.Box();
        Ui.Size(circle, size, size);
        Ui.Radius(circle, size / 2);
        circle.style.backgroundColor = color;
        circle.style.alignItems = Align.Center;
        circle.style.justifyContent = Justify.Center;
        Ui.Border(circle, 2.5f, new Color(1, 1, 1, 0));
        circle.Add(Icons.Make(glyph, size * 0.48f, Color.white));
        if (action == null)
        {
            circle.style.opacity = 0.45f;
        }
        cell.Add(circle);
        Label text = Ui.Label(label, 11, new Color(1, 1, 1, 0.8f));
        text.style.marginTop = 5;
        cell.Add(text);
        row.Add(cell);
        AddItem(cell, action, (element, on) => Ui.Border(circle, 2.5f, on ? Color.white : new Color(1, 1, 1, 0)));
    }

    // Up/Down change how loud the others are. The buttons are one row, so Up/Down are free.
    public override void Navigate(Nav direction)
    {
        CallPhase phase = Data.Call.Phase;
        bool live = phase == CallPhase.Active || phase == CallPhase.Outgoing;
        if (!picking && live && (direction == Nav.Up || direction == Nav.Down))
        {
            float before = Phone.Config.callVolume;
            float after = PhoneConfig.StepCallVolume(before, direction == Nav.Up ? 1 : -1);
            if (after != before)
            {
                Phone.Config.callVolume = after;
                Phone.Config.Save();
                Phone.Audio.Tap();
            }
            if (Phone.CallVoice != null)
            {
                Phone.CallVoice.Volume = after;
            }
            volumeFlashUntil = Time.unscaledTime + 1.5f;
            ShowVolume();
            return;
        }
        base.Navigate(direction);
    }

    void ShowVolume()
    {
        if (volumeLabel == null)
        {
            return;
        }
        int percent = Mathf.RoundToInt(PhoneConfig.ClampCallVolume(Phone.Config.callVolume) * 100f);
        bool flash = Time.unscaledTime < volumeFlashUntil;
        volumeLabel.text = "Volume " + percent + "%" + (flash ? "" : "  ·  Up/Down to change");
        volumeLabel.style.color = flash ? Color.white : new Color(1, 1, 1, 0.6f);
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
        if (volumeLabel != null && volumeFlashUntil > 0 && Time.unscaledTime >= volumeFlashUntil)
        {
            volumeFlashUntil = 0;
            ShowVolume();
        }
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
        TickTiles();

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
        if (picking)
        {
            picking = false;
            Rebuild();
            return true;
        }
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
