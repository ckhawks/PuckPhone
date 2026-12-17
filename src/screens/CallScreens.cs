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

        HashSet<string> shown = new HashSet<string>();
        if (Data.Recents.Count > 0)
        {
            Section("Recent");
            foreach (RecentCall recent in Data.Recents.Take(8))
            {
                if (!shown.Add(recent.PeerSteamId))
                {
                    continue;
                }
                Contact contact = Data.ContactOrStranger(recent.PeerSteamId);
                string detail = recent.Missed
                    ? "Missed"
                    : (recent.Outgoing ? "Outgoing" : "Incoming") + (recent.Seconds > 0 ? ", " + Ui.Duration(recent.Seconds) : "");
                ListRow(Ui.Avatar(contact.SteamId, contact.Name, 36), contact.Name, detail, "", () => Phone.StartCall(recent.PeerSteamId), "recent:" + recent.PeerSteamId);
                if (recent.Missed && LastSubtitle != null)
                {
                    LastSubtitle.style.color = Ui.Red;
                }
            }
        }

        List<Contact> rest = Data.Contacts.Values
            .Where(c => !shown.Contains(c.SteamId))
            .OrderByDescending(c => c.Online)
            .ThenBy(c => c.Name, System.StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (rest.Count > 0)
        {
            Section("Contacts");
            foreach (Contact contact in rest)
            {
                ListRow(Ui.Avatar(contact.SteamId, contact.Name, 36), contact.Name, contact.Online ? "Online" : "Offline", "", () => Phone.StartCall(contact.SteamId), contact.SteamId);
            }
        }
        if (shown.Count == 0 && rest.Count == 0)
        {
            Empty("Add a contact first, then call them here.");
        }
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

// Ringing, calling, in-call and call-ended states. Covers the whole screen while a call exists.
public class CallScreen : PhoneScreen
{
    Label timer;
    CallPhase builtPhase = CallPhase.None;

    public CallScreen(PhoneRuntime phone) : base(phone)
    {
        Columns = 3;
    }

    protected override void Build()
    {
        CallState call = Data.Call;
        Contact contact = Data.ContactOrStranger(call.PeerSteamId);
        (Color top, Color bottom) = Ui.AvatarColors(contact.SteamId);

        // Video area. Until video lands this is the caller's colors with their initial.
        VisualElement feed = Ui.Abs(Ui.Box(), top: -40, right: 0, bottom: -26, left: 0);
        feed.style.backgroundImage = Textures.Vertical(Color.Lerp(top, Color.black, 0.45f), Color.Lerp(bottom, Color.black, 0.8f));
        feed.style.alignItems = Align.Center;
        feed.style.justifyContent = Justify.Center;
        VisualElement big = Ui.Avatar(contact.SteamId, contact.Name, 120);
        big.style.opacity = call.Phase == CallPhase.Active ? 1f : 0.9f;
        feed.Add(big);
        if (call.Phase == CallPhase.Active)
        {
            Label camera = Ui.Label("Video coming soon", 11, new Color(1, 1, 1, 0.6f));
            camera.style.marginTop = 10;
            feed.Add(camera);
        }
        Root.Add(feed);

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
            Button(controls, Glyph.Swap, new Color(1, 1, 1, 0.18f), "Flip", null);
            Button(controls, Glyph.Mic, new Color(1, 1, 1, 0.18f), "Mute", null);
            Button(controls, Glyph.HangUp, Ui.Red, "End", () => Phone.EndCall());
            if (builtPhase != call.Phase)
            {
                Select(2);
            }
        }
        builtPhase = call.Phase;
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
