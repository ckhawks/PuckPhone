using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

public class MessagesScreen : PhoneScreen
{
    public MessagesScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        Header("Messages");
        List();

        VisualElement compose = Ui.Box();
        Ui.Size(compose, 40, 40);
        Ui.Radius(compose, 20);
        compose.style.backgroundColor = Ui.SurfaceRaised;
        compose.style.alignItems = Align.Center;
        compose.style.justifyContent = Justify.Center;
        compose.Add(Icons.Make(Glyph.Plus, 18, Ui.Blue));
        ListRow(compose, "New message", null, "", () => View.Push(new ContactsScreen(Phone, ContactsMode.PickForMessage)));

        List<string> peers = Data.ThreadOrder();
        if (peers.Count == 0)
        {
            Empty("No messages yet.");
            return;
        }
        foreach (string peer in peers)
        {
            Contact contact = Data.ContactOrStranger(peer);
            List<TextMessage> thread = Data.Threads[peer];
            TextMessage last = thread[thread.Count - 1];
            string preview = (last.From == Data.MySteamId ? "You: " : "") + last.Body;
            int unread = Data.Unread.TryGetValue(peer, out int count) ? count : 0;
            VisualElement row = ListRow(Ui.Avatar(peer, contact.Name, 40), contact.Name, preview, Ago(last.At), () => View.Push(new ThreadScreen(Phone, peer)), peer);
            if (unread > 0)
            {
                VisualElement dot = Ui.Box();
                Ui.Size(dot, 10, 10);
                Ui.Radius(dot, 5);
                dot.style.backgroundColor = Ui.Blue;
                row.Insert(0, dot);
            }
        }
    }

    public static string Ago(long unixMs)
    {
        if (unixMs <= 0)
        {
            return "";
        }
        TimeSpan age = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(unixMs);
        if (age.TotalMinutes < 1)
        {
            return "now";
        }
        if (age.TotalHours < 1)
        {
            return (int)age.TotalMinutes + "m";
        }
        if (age.TotalDays < 1)
        {
            return (int)age.TotalHours + "h";
        }
        return (int)age.TotalDays + "d";
    }
}

public class ThreadScreen : PhoneScreen
{
    public readonly string Peer;
    List<string> replies;
    int repliesForCount = -1;
    ScrollView bubbles;
    // Messages at or past this index are new since the last build and pop in. -1 on first build.
    int animateFrom = -1;
    VisualElement typingBubble;

    public ThreadScreen(PhoneRuntime phone, string peer) : base(phone)
    {
        Peer = peer;
    }

    protected override void Build()
    {
        Phone.MarkRead(Peer);
        Contact contact = Data.ContactOrStranger(Peer);
        List<TextMessage> thread = Data.Threads.TryGetValue(Peer, out List<TextMessage> found) ? found : new List<TextMessage>();

        VisualElement header = Ui.Box();
        header.style.alignItems = Align.Center;
        header.style.paddingBottom = 8;
        header.style.borderBottomWidth = 1;
        header.style.borderBottomColor = Ui.Divider;
        header.style.backgroundColor = Ui.Surface;
        header.Add(Ui.Avatar(Peer, contact.Name, 38));
        Label name = Ui.Label(contact.Name, 14, Ui.Text, FontStyle.Bold);
        name.style.marginTop = 4;
        header.Add(name);
        string sub = contact.Number + (contact.Online && contact.ServerName != "" ? "  ·  " + contact.ServerName : "");
        header.Add(Ui.Label(sub, 10, Ui.Muted));
        Root.Add(header);
        Label error = ErrorLine();
        if (error != null)
        {
            error.style.marginTop = 6;
        }

        bubbles = new ScrollView(ScrollViewMode.Vertical);
        bubbles.pickingMode = PickingMode.Ignore;
        bubbles.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        bubbles.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        bubbles.style.flexGrow = 1;
        bubbles.style.flexShrink = 1;
        bubbles.contentContainer.style.paddingLeft = 10;
        bubbles.contentContainer.style.paddingRight = 10;
        bubbles.contentContainer.style.paddingTop = 8;
        bubbles.contentContainer.style.paddingBottom = 8;
        Root.Add(bubbles);

        int start = Math.Max(0, thread.Count - 40);
        for (int i = start; i < thread.Count; i++)
        {
            VisualElement bubble = Bubble(thread[i], i > start && thread[i - 1].From == thread[i].From);
            bubbles.Add(bubble);
            if (animateFrom >= 0 && i >= animateFrom)
            {
                Ui.PopIn(bubble, thread[i].From == Data.MySteamId);
            }
        }
        bool wasTyping = typingBubble != null;
        typingBubble = null;
        if (Data.IsTyping(Peer))
        {
            typingBubble = TypingBubble();
            bubbles.Add(typingBubble);
            if (!wasTyping)
            {
                Ui.PopIn(typingBubble, false);
            }
        }
        animateFrom = thread.Count;
        if (thread.Count == 0)
        {
            Label empty = Ui.Label("Say something.", 12, Ui.Muted);
            empty.style.alignSelf = Align.Center;
            empty.style.marginTop = 20;
            bubbles.Add(empty);
        }
        ScrollView view = bubbles;
        view.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => view.verticalScroller.value = view.verticalScroller.highValue);

        if (replies == null || repliesForCount != thread.Count)
        {
            // Back to "Type message" on open and after you send; an incoming message keeps
            // whatever you had highlighted (the rows are keyed by their text).
            bool sentByMe = thread.Count > 0 && thread[thread.Count - 1].From == Data.MySteamId;
            bool firstBuild = replies == null;
            repliesForCount = thread.Count;
            ReplyContext context = Phone.Game.BuildReplyContext(contact, Data.UnansweredFrom(Peer), Data.LastIncomingFrom(Peer), Data.MyNumber);
            replies = QuickReplies.Build(context, new System.Random());
            if (firstBuild || sentByMe)
            {
                Select(0);
            }
        }

        VisualElement sheet = Ui.Box();
        sheet.style.flexShrink = 0;
        sheet.style.height = 214;
        sheet.style.backgroundColor = Ui.Surface;
        Ui.Radius(sheet, 18, 18, 0, 0);
        sheet.style.paddingTop = 8;
        sheet.style.paddingBottom = 16;
        Label title = Ui.Label("REPLY", 10, Ui.Muted, FontStyle.Bold);
        title.style.letterSpacing = 1;
        title.style.marginLeft = 18;
        title.style.marginBottom = 4;
        sheet.Add(title);
        Root.Add(sheet);

        Scroll = new ScrollView(ScrollViewMode.Vertical);
        Scroll.pickingMode = PickingMode.Ignore;
        Scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        Scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        Scroll.style.flexGrow = 1;
        Scroll.contentContainer.style.paddingLeft = 8;
        Scroll.contentContainer.style.paddingRight = 8;
        sheet.Add(Scroll);

        // Typing comes first and is selected by default; canned replies are one Down away.
        ReplyRow("Type message...", "type", () => View.BeginTyping("Message " + contact.Name, typed => Phone.SendText(Peer, typed), Peer), Ui.Blue);
        foreach (string reply in replies)
        {
            string text = reply;
            ReplyRow(text, "reply:" + text, () => Phone.SendText(Peer, text));
        }
        ReplyRow("FaceTime " + contact.Name, "facetime", () => Phone.StartCall(Peer), Ui.Green);
    }

    void ReplyRow(string text, string key, Action action, Color? color = null)
    {
        string tag = "";
        VisualElement row = Ui.Row();
        row.style.justifyContent = Justify.SpaceBetween;
        Ui.Padding(row, 7, 10);
        Ui.Radius(row, 10);
        Label label = Ui.Label(text, 13, color ?? Ui.Text);
        row.Add(label);
        if (tag != "")
        {
            row.Add(Ui.Label(tag, 9, Ui.Muted));
        }
        Scroll.Add(row);
        AddItem(row, action, (element, on) =>
        {
            element.style.backgroundColor = on ? Ui.Blue : new Color(0, 0, 0, 0);
            label.style.color = on ? Color.white : color ?? Ui.Text;
        }, key);
    }

    // Three dots that bounce in turn while the other person types.
    VisualElement TypingBubble()
    {
        VisualElement bubble = Ui.Row(4);
        bubble.style.alignSelf = Align.FlexStart;
        bubble.style.marginTop = 7;
        Ui.Padding(bubble, 11, 13);
        Ui.Radius(bubble, 17, 17, 17, 5);
        bubble.style.backgroundColor = Ui.IncomingBubble;
        for (int i = 0; i < 3; i++)
        {
            VisualElement dot = Ui.Box();
            Ui.Size(dot, 7, 7);
            Ui.Radius(dot, 3.5f);
            dot.style.backgroundColor = Ui.Muted;
            bubble.Add(dot);
        }
        return bubble;
    }

    public override void Tick()
    {
        if (typingBubble == null)
        {
            return;
        }
        float t = Time.unscaledTime * 6f;
        for (int i = 0; i < typingBubble.childCount; i++)
        {
            float wave = Mathf.Max(0f, Mathf.Sin(t - i * 0.9f));
            typingBubble[i].style.translate = new Translate(0, -3f * wave);
            typingBubble[i].style.opacity = 0.45f + 0.55f * wave;
        }
    }

    VisualElement Bubble(TextMessage message, bool sameSenderAsPrevious)
    {
        bool mine = message.From == Data.MySteamId;
        VisualElement bubble = Ui.Box();
        bubble.style.maxWidth = Length.Percent(78);
        bubble.style.alignSelf = mine ? Align.FlexEnd : Align.FlexStart;
        bubble.style.marginTop = sameSenderAsPrevious ? 2 : 7;
        Ui.Padding(bubble, 7, 11);
        float tail = sameSenderAsPrevious ? 17 : 5;
        if (mine)
        {
            Ui.Radius(bubble, 17, 17, tail, 17);
            bubble.style.backgroundColor = Ui.Blue;
        }
        else
        {
            Ui.Radius(bubble, 17, 17, 17, tail);
            bubble.style.backgroundColor = Ui.IncomingBubble;
        }
        bubble.Add(Ui.Wrapped(Ui.Label(message.Body, 13, Color.white)));
        return bubble;
    }
}
