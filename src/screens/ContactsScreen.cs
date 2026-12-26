using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

public enum ContactsMode
{
    Browse,
    PickForMessage,
    PickForPhoto,
}

public class ContactsScreen : PhoneScreen
{
    readonly ContactsMode mode;
    bool selectedOnce;
    // PickForPhoto: what to do with the chosen contact.
    readonly Action<string> picked;

    public ContactsScreen(PhoneRuntime phone, ContactsMode mode, Action<string> picked = null) : base(phone)
    {
        this.mode = mode;
        this.picked = picked;
    }

    protected override void Build()
    {
        Header(mode == ContactsMode.PickForMessage ? "New message" : mode == ContactsMode.PickForPhoto ? "Send to" : "Contacts");
        ErrorLine();
        List();

        if (mode != ContactsMode.PickForPhoto)
        {
            AddNumberRow();
        }

        if (mode == ContactsMode.Browse)
        {
            VisualElement people = Ui.Box();
            Ui.Size(people, 36, 36);
            Ui.Radius(people, 18);
            people.style.backgroundColor = Ui.SurfaceRaised;
            people.style.alignItems = Align.Center;
            people.style.justifyContent = Justify.Center;
            people.Add(Icons.Make(Glyph.Person, 18, Ui.Blue));
            ListRow(people, "People on this server", "Add players who have PuckPhone", "", () => View.Push(new ServerPeopleScreen(Phone)), "server-people");
        }

        if (mode == ContactsMode.Browse && Data.IncomingRequests.Count > 0)
        {
            SectionLabel("Requests");
            foreach (Contact asker in Data.IncomingRequests.Values.ToList())
            {
                if (!selectedOnce)
                {
                    selectedOnce = true;
                    Select(ItemCount);
                }
                string id = asker.SteamId;
                VisualElement row = ListRow(Ui.Avatar(id, asker.Name, 36), asker.Name, asker.Number + "  ·  wants to add you", "", () => View.Push(new RequestScreen(Phone, id)), "request:" + id);
                if (LastSubtitle != null)
                {
                    LastSubtitle.style.color = Ui.Blue;
                }
            }
        }
        if (mode == ContactsMode.Browse && Data.OutgoingRequests.Count > 0)
        {
            SectionLabel("Pending");
            foreach (Contact asked in Data.OutgoingRequests.Values.ToList())
            {
                ListRow(Ui.Avatar(asked.SteamId, asked.Name, 36), asked.Name, asked.Number + "  ·  request sent", "", null, "pending:" + asked.SteamId);
            }
        }

        List<Contact> contacts = Data.Contacts.Values
            .OrderByDescending(c => c.Online)
            .ThenBy(c => c.Name, System.StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (contacts.Count == 0)
        {
            Empty("No contacts yet. Ask someone for their number and add it here.");
            return;
        }
        if (mode == ContactsMode.Browse && (Data.IncomingRequests.Count > 0 || Data.OutgoingRequests.Count > 0))
        {
            SectionLabel("Contacts");
        }
        foreach (Contact contact in contacts)
        {
            // Where they are; the number is on their page.
            string subtitle = contact.Presence();
            if (contact.StatusText != "")
            {
                subtitle += "\n" + contact.StatusText;
            }
            VisualElement avatar = Ui.Avatar(contact.SteamId, contact.Name, 36);
            Ui.AddStatusDot(avatar, contact, 11);
            if (!selectedOnce)
            {
                // Open on a person, not on the buttons above them.
                selectedOnce = true;
                Select(ItemCount);
            }
            ListRow(avatar, contact.Name, subtitle, "", () =>
            {
                if (mode == ContactsMode.PickForMessage)
                {
                    View.ReplaceTop(new ThreadScreen(Phone, contact.SteamId));
                }
                else if (mode == ContactsMode.PickForPhoto)
                {
                    picked(contact.SteamId);
                }
                else
                {
                    View.Push(new ContactScreen(Phone, contact.SteamId));
                }
            }, contact.SteamId);
        }
    }

    void AddNumberRow()
    {
        VisualElement plus = Ui.Box();
        Ui.Size(plus, 36, 36);
        Ui.Radius(plus, 18);
        plus.style.backgroundColor = Ui.SurfaceRaised;
        plus.style.alignItems = Align.Center;
        plus.style.justifyContent = Justify.Center;
        plus.Add(Icons.Make(Glyph.Plus, 18, Ui.Blue));
        ListRow(plus, "Add number", "Like TRL-48217", "", () =>
        {
            View.BeginTyping("Number, like TRL-48217", text =>
            {
                string number = PhoneNumber.Normalize(text);
                if (number == null)
                {
                    Data.LastError = "That is not a PuckPhone number. They look like TRL-48217.";
                    Data.Touch();
                    return;
                }
                if (number == Data.MyNumber)
                {
                    Data.LastError = "That is your own number.";
                    Data.Touch();
                    return;
                }
                Phone.AddContact(number);
            });
        });
    }
}

public class ContactScreen : PhoneScreen
{
    readonly string steamId;

    public ContactScreen(PhoneRuntime phone, string steamId) : base(phone)
    {
        this.steamId = steamId;
        Columns = 2;
    }

    protected override void Build()
    {
        Contact contact = Data.ContactOrStranger(steamId);
        if (Data.Blocked.TryGetValue(steamId, out Contact blockedInfo))
        {
            contact = blockedInfo;
        }

        // Scrolls, for short phones and long status lines.
        List();
        bool small = PhoneShape.Current.Short;
        VisualElement top = Ui.Box();
        top.style.alignItems = Align.Center;
        top.style.flexShrink = 0;
        top.style.marginTop = small ? 6 : 24;
        top.style.marginBottom = small ? 10 : 20;
        top.Add(Ui.Avatar(contact.SteamId, contact.Name, small ? 56 : 88));
        Label name = Ui.Label(contact.Name, small ? 18 : 22, Ui.Text, FontStyle.Bold);
        name.style.marginTop = small ? 7 : 12;
        top.Add(name);
        Label number = Ui.Label(contact.Number, 14, Ui.Muted);
        number.style.letterSpacing = 1;
        number.style.marginTop = 3;
        top.Add(number);
        Label status = Ui.Label(contact.Presence(), 13, Ui.StatusTextColor(contact));
        status.style.marginTop = 6;
        top.Add(status);
        if (contact.StatusText != "")
        {
            // Their status line in a soft bubble, like a profile note.
            Label note = Ui.Wrapped(Ui.Label(contact.StatusText, 13, Ui.Text));
            note.style.unityFontStyleAndWeight = FontStyle.Italic;
            note.style.unityTextAlign = TextAnchor.MiddleCenter;
            note.style.marginTop = 10;
            note.style.maxWidth = 230;
            Ui.Padding(note, 6, 12);
            Ui.Radius(note, 14);
            note.style.backgroundColor = Ui.Surface;
            top.Add(note);
        }
        Scroll.Add(top);

        VisualElement actions = Ui.Row(6);
        actions.style.flexShrink = 0;
        actions.style.marginLeft = 6;
        actions.style.marginRight = 6;
        Scroll.Add(actions);
        Action(actions, "Message", Glyph.Chat, Ui.Blue, () => View.Push(new ThreadScreen(Phone, steamId)));
        Action(actions, "FaceTime", Glyph.Video, Ui.Green, () => Phone.StartCall(steamId));
        // Not a contact yet: offer to add (or accept), so people you have talked to are one press away.
        Columns = 2;
        bool canJoin = contact.Online && contact.ServerKey != "" && contact.ServerKey != GameWatcher.ServerKey;
        if (canJoin)
        {
            Columns = 3;
            Action(actions, "Join", Glyph.Pin, Ui.Amber, () =>
            {
                View.Close();
                Phone.JoinServer(contact.ServerKey, contact.ServerName);
            });
        }
        if (!Data.Contacts.ContainsKey(steamId))
        {
            Columns = canJoin ? 4 : 3;
            if (Data.IncomingRequests.ContainsKey(steamId))
            {
                Action(actions, "Accept", Glyph.Plus, Ui.Green, () => Phone.RespondToRequest(steamId, true));
            }
            else if (Data.OutgoingRequests.ContainsKey(steamId))
            {
                Action(actions, "Requested", Glyph.Plus, Ui.Muted, null);
            }
            else if (contact.Number != "")
            {
                Action(actions, "Add", Glyph.Plus, Ui.Blue, () => Phone.RequestContact(contact));
            }
            else
            {
                Columns = canJoin ? 3 : 2;
            }
        }
        actionCount = ItemCount;

        if (steamId != "bot-test-buddy")
        {
            VisualElement safety = Ui.Box();
            safety.style.flexShrink = 0;
            safety.style.marginTop = small ? 12 : 24;
            safety.style.marginLeft = 8;
            safety.style.marginRight = 8;
            Scroll.Add(safety);
            bool blocked = Data.Blocked.ContainsKey(steamId);
            if (Data.Contacts.ContainsKey(steamId))
            {
                SafetyRow(safety, "Remove from contacts", Ui.Text, () =>
                {
                    Phone.RemoveContact(steamId);
                    View.Pop();
                });
            }
            SafetyRow(safety, blocked ? "Unblock " + contact.Name : "Block " + contact.Name, blocked ? Ui.Text : Ui.Red, () =>
            {
                if (blocked)
                {
                    Phone.Unblock(steamId);
                }
                else
                {
                    Phone.Block(steamId);
                }
            });
            SafetyRow(safety, "Report " + contact.Name, Ui.Red, () => View.Push(new ReportScreen(Phone, steamId, contact.Name)));
        }
    }

    int actionCount;
    int rememberedAction;

    void SafetyRow(VisualElement parent, string text, Color color, System.Action action)
    {
        VisualElement row = Ui.Row();
        row.style.height = 38;
        Ui.Padding(row, 0, 14);
        Ui.Radius(row, 12);
        row.style.marginBottom = 4;
        row.style.backgroundColor = Ui.Surface;
        Label label = Ui.Label(text, 13, color);
        row.Add(label);
        parent.Add(row);
        AddItem(row, action, (element, on) =>
        {
            element.style.backgroundColor = on ? color : Ui.Surface;
            label.style.color = on ? Color.white : color;
        });
    }

    // Left/Right across the action buttons; Up/Down between them and the rows below.
    public override void Navigate(Nav direction)
    {
        int index = SelectedIndex;
        bool onActions = index < actionCount;
        switch (direction)
        {
            case Nav.Left:
                if (onActions && index > 0)
                {
                    MoveTo(index - 1);
                }
                break;
            case Nav.Right:
                if (onActions && index < actionCount - 1)
                {
                    MoveTo(index + 1);
                }
                break;
            case Nav.Down:
                if (onActions)
                {
                    rememberedAction = index;
                    MoveTo(actionCount);
                }
                else
                {
                    MoveTo(index + 1);
                }
                break;
            case Nav.Up:
                if (index == actionCount)
                {
                    MoveTo(Mathf.Clamp(rememberedAction, 0, actionCount - 1));
                }
                else if (!onActions)
                {
                    MoveTo(index - 1);
                }
                break;
        }
    }

    void Action(VisualElement row, string label, Glyph glyph, Color color, System.Action action)
    {
        VisualElement cell = Ui.Box();
        cell.style.alignItems = Align.Center;
        cell.style.flexGrow = 1;
        cell.style.flexBasis = 0;
        Ui.Padding(cell, 10, 0);
        Ui.Radius(cell, 14);
        VisualElement circle = Ui.Box();
        Ui.Size(circle, 48, 48);
        Ui.Radius(circle, 24);
        circle.style.backgroundColor = color;
        circle.style.alignItems = Align.Center;
        circle.style.justifyContent = Justify.Center;
        circle.Add(Icons.Make(glyph, 24, Color.white));
        cell.Add(circle);
        Label text = Ui.Label(label, 12, Ui.Text);
        text.style.marginTop = 6;
        cell.Add(text);
        row.Add(cell);
        AddItem(cell, action, RowHighlight);
    }
}

// Accept or decline someone's request to add you.
public class RequestScreen : PhoneScreen
{
    readonly string steamId;

    public RequestScreen(PhoneRuntime phone, string steamId) : base(phone)
    {
        this.steamId = steamId;
        Columns = 2;
    }

    protected override void Build()
    {
        if (!Data.IncomingRequests.TryGetValue(steamId, out Contact asker))
        {
            // Answered (here or elsewhere): show the contact instead.
            Data.Contacts.TryGetValue(steamId, out asker);
        }
        Contact shown = asker ?? Data.ContactOrStranger(steamId);

        VisualElement top = Ui.Box();
        top.style.alignItems = Align.Center;
        top.style.marginTop = 24;
        top.style.marginBottom = 22;
        top.Add(Ui.Avatar(shown.SteamId, shown.Name, 88));
        Label name = Ui.Label(shown.Name, 22, Ui.Text, FontStyle.Bold);
        name.style.marginTop = 12;
        top.Add(name);
        Label number = Ui.Label(shown.Number, 14, Ui.Muted);
        number.style.letterSpacing = 1;
        number.style.marginTop = 3;
        top.Add(number);
        bool pending = Data.IncomingRequests.ContainsKey(steamId);
        Label note = Ui.Label(pending ? "wants to add you as a contact" : Data.Contacts.ContainsKey(steamId) ? "is in your contacts" : "request answered", 12, Ui.Muted);
        note.style.marginTop = 8;
        top.Add(note);
        Root.Add(top);

        if (!pending)
        {
            return;
        }
        VisualElement actions = Ui.Row(14);
        actions.style.justifyContent = Justify.Center;
        Root.Add(actions);
        Button(actions, "Decline", Ui.Red, () =>
        {
            Phone.RespondToRequest(steamId, false);
            View.Pop();
        });
        Button(actions, "Accept", Ui.Green, () =>
        {
            Phone.RespondToRequest(steamId, true);
            View.Pop();
        });
        Select(1);
    }

    void Button(VisualElement row, string label, Color color, System.Action action)
    {
        VisualElement cell = Ui.Box();
        cell.style.width = 104;
        cell.style.height = 40;
        cell.style.alignItems = Align.Center;
        cell.style.justifyContent = Justify.Center;
        Ui.Radius(cell, 20);
        Color outline = new Color(color.r, color.g, color.b, 0.6f);
        Ui.Border(cell, 1.5f, outline);
        Label text = Ui.Label(label, 14, color, FontStyle.Bold);
        cell.Add(text);
        row.Add(cell);
        AddItem(cell, action, (element, on) =>
        {
            element.style.backgroundColor = on ? color : new Color(0, 0, 0, 0);
            text.style.color = on ? Color.white : color;
        });
    }
}

// Pick a reason; the relay files it for puckstats staff with your recent messages attached.
public class ReportScreen : PhoneScreen
{
    readonly string steamId;
    readonly string name;

    static readonly (string reason, string label)[] Reasons =
    {
        ("harassment", "Harassment or bullying"),
        ("inappropriate_media", "Inappropriate video or voice"),
        ("spam", "Spam"),
        ("scam", "Scam or cheating"),
        ("other", "Something else"),
    };

    public ReportScreen(PhoneRuntime phone, string steamId, string name) : base(phone)
    {
        this.steamId = steamId;
        this.name = name;
    }

    protected override void Build()
    {
        Header("Report");
        Label intro = Ui.Wrapped(Ui.Label("Why are you reporting " + name + "? Your recent messages with them are sent along to puckstats staff.", 12, Ui.Muted));
        intro.style.marginLeft = 16;
        intro.style.marginRight = 16;
        intro.style.marginBottom = 8;
        Root.Add(intro);
        List();
        foreach ((string reason, string label) in Reasons)
        {
            string r = reason;
            ListRow(null, label, null, "", () =>
            {
                Phone.Report(steamId, r);
                View.Pop();
            }, r);
        }
    }
}

// People you have blocked; Enter unblocks.
public class BlockedScreen : PhoneScreen
{
    public BlockedScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        Header("Blocked");
        List();
        if (Data.Blocked.Count == 0)
        {
            Empty("You haven't blocked anyone.");
            return;
        }
        foreach (Contact contact in Data.Blocked.Values.OrderBy(c => c.Name, System.StringComparer.OrdinalIgnoreCase).ToList())
        {
            string id = contact.SteamId;
            ListRow(Ui.Avatar(id, contact.Name, 36), contact.Name, contact.Number, "Unblock", () => Phone.Unblock(id), id);
        }
    }
}
