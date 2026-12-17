using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// The global chat room: everyone with PuckPhone. Up/Down move through lines (Enter on a line
// opens that player, to add, block or report them); the bottom row types a message.
public class ChatScreen : PhoneScreen
{
    bool selectedTyping;
    int shownCount = -1;

    public ChatScreen(PhoneRuntime phone) : base(phone)
    {
        Phone.RequestChat();
    }

    protected override void Build()
    {
        Data.ChatUnread = 0;
        Header("Chat");
        Label note = Ui.Label("Everyone with PuckPhone. Be nice; lines can be reported.", 11, Ui.Muted);
        note.style.marginLeft = 16;
        note.style.marginBottom = 6;
        Root.Add(note);
        List();

        List<ChatLine> lines = Data.Chat;
        if (lines.Count == 0)
        {
            Empty("No one has said anything yet.");
        }
        foreach (ChatLine line in lines)
        {
            VisualElement row = Ui.Box();
            Ui.Padding(row, 5, 10);
            Ui.Radius(row, 10);
            (Color nameColor, Color _) = Ui.AvatarColors(line.From);
            Label name = Ui.Label(line.Name + (line.From == Data.MySteamId ? " (you)" : ""), 11, nameColor, FontStyle.Bold);
            row.Add(name);
            Label body = Ui.Wrapped(Ui.Label(line.Body, 13, Ui.Text));
            body.style.marginTop = 1;
            row.Add(body);
            Scroll.Add(row);
            string from = line.From;
            string number = line.Number;
            string who = line.Name;
            AddItem(row, () =>
            {
                if (from == Data.MySteamId)
                {
                    return;
                }
                // So the contact page can show them even if they are a stranger.
                Data.RememberStranger(new Contact { SteamId = from, Name = who, Number = number });
                View.Push(new ContactScreen(Phone, from));
            }, null, "line:" + line.Id);
        }

        VisualElement typeRow = Ui.Row(8);
        typeRow.style.height = 36;
        typeRow.style.flexShrink = 0;
        typeRow.style.marginLeft = 10;
        typeRow.style.marginRight = 10;
        typeRow.style.marginTop = 6;
        typeRow.style.marginBottom = 24;
        Ui.Padding(typeRow, 0, 14);
        Ui.Radius(typeRow, 18);
        Ui.Border(typeRow, 1.5f, new Color(Ui.Blue.r, Ui.Blue.g, Ui.Blue.b, 0.55f));
        Label typeLabel = Ui.Label("Type message...", 13, Ui.Blue);
        typeRow.Add(typeLabel);
        Root.Add(typeRow);
        AddItem(typeRow, () => View.BeginTyping("Message everyone", typed => Phone.SendChat(typed)), (element, on) =>
        {
            element.style.backgroundColor = on ? Ui.Blue : new Color(0, 0, 0, 0);
            typeLabel.style.color = on ? Ui.OnAccent : Ui.Blue;
        }, "type");

        // Start on the typing row; stay at the bottom as new lines arrive unless scrolled up.
        if (!selectedTyping || shownCount != lines.Count && SelectedIndex >= ItemCount - 2)
        {
            selectedTyping = true;
            Select(ItemCount - 1);
        }
        shownCount = lines.Count;
        ScrollView view = Scroll;
        view.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => view.verticalScroller.value = view.verticalScroller.highValue);
    }
}
