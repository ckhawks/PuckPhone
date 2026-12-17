using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

public enum ContactsMode
{
    Browse,
    PickForMessage,
}

public class ContactsScreen : PhoneScreen
{
    readonly ContactsMode mode;

    public ContactsScreen(PhoneRuntime phone, ContactsMode mode) : base(phone)
    {
        this.mode = mode;
    }

    protected override void Build()
    {
        Header(mode == ContactsMode.PickForMessage ? "New message" : "Contacts");
        ErrorLine();
        List();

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

        List<Contact> contacts = Data.Contacts.Values
            .OrderByDescending(c => c.Online)
            .ThenBy(c => c.Name, System.StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (contacts.Count == 0)
        {
            Empty("No contacts yet. Ask someone for their number and add it here.");
            return;
        }
        foreach (Contact contact in contacts)
        {
            string subtitle = contact.Number + (contact.Online ? "  ·  " + (contact.ServerName != "" ? contact.ServerName : "Online") : "");
            VisualElement avatar = Ui.Avatar(contact.SteamId, contact.Name, 36);
            if (contact.Online)
            {
                VisualElement dot = Ui.Abs(Ui.Box(), bottom: -1, right: -1);
                Ui.Size(dot, 11, 11);
                Ui.Radius(dot, 6);
                dot.style.backgroundColor = Ui.Green;
                Ui.Border(dot, 2, Ui.ScreenDark);
                avatar.Add(dot);
            }
            ListRow(avatar, contact.Name, subtitle, "", () =>
            {
                if (mode == ContactsMode.PickForMessage)
                {
                    View.ReplaceTop(new ThreadScreen(Phone, contact.SteamId));
                }
                else
                {
                    View.Push(new ContactScreen(Phone, contact.SteamId));
                }
            }, contact.SteamId);
        }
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

        VisualElement top = Ui.Box();
        top.style.alignItems = Align.Center;
        top.style.marginTop = 24;
        top.style.marginBottom = 22;
        top.Add(Ui.Avatar(contact.SteamId, contact.Name, 88));
        Label name = Ui.Label(contact.Name, 22, Ui.Text, FontStyle.Bold);
        name.style.marginTop = 12;
        top.Add(name);
        Label number = Ui.Label(contact.Number, 14, Ui.Muted);
        number.style.letterSpacing = 1;
        number.style.marginTop = 3;
        top.Add(number);
        string where = contact.Online ? (contact.ServerName != "" ? "On " + contact.ServerName : "Online, in menus") : "Offline";
        Label status = Ui.Label(where, 12, contact.Online ? Ui.Green : Ui.Muted);
        status.style.marginTop = 6;
        top.Add(status);
        Root.Add(top);

        VisualElement actions = Ui.Row(14);
        actions.style.justifyContent = Justify.Center;
        Root.Add(actions);
        Action(actions, "Message", Glyph.Chat, Ui.Blue, () => View.Push(new ThreadScreen(Phone, steamId)));
        Action(actions, "FaceTime", Glyph.Video, Ui.Green, () => Phone.StartCall(steamId));
    }

    void Action(VisualElement row, string label, Glyph glyph, Color color, System.Action action)
    {
        VisualElement cell = Ui.Box();
        cell.style.alignItems = Align.Center;
        cell.style.width = 96;
        Ui.Padding(cell, 12, 0);
        Ui.Radius(cell, 16);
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
        AddItem(cell, action, (element, on) => element.style.backgroundColor = on ? Ui.SurfaceRaised : new Color(0, 0, 0, 0));
    }
}
