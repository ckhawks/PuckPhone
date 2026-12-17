using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

public class MessagesScreen : PhoneScreen
{
    public MessagesScreen(PhoneRuntime phone) : base(phone)
    {
        phone.Social.Refresh();
    }

    // Stories row on top (src/social): Left/Right along it, Down into the list below.
    int storyCount;
    int rememberedStory;
    bool selectedOnce;

    protected override void Build()
    {
        Header("Messages");
        ScrollView strip = new ScrollView(ScrollViewMode.Horizontal);
        strip.pickingMode = PickingMode.Ignore;
        strip.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        strip.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        strip.style.flexShrink = 0;
        strip.style.height = 86;
        strip.style.marginBottom = 4;
        strip.contentContainer.style.flexDirection = FlexDirection.Row;
        strip.contentContainer.style.paddingLeft = 8;
        strip.contentContainer.style.paddingRight = 8;
        Root.Add(strip);
        storyCount = StoryUi.BuildStrip(Phone, strip, AddItem);
        if (!selectedOnce)
        {
            // Open on "New message" as before, not on the stories row.
            selectedOnce = true;
            Select(storyCount);
        }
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

    public override void Navigate(Nav direction)
    {
        int index = SelectedIndex;
        bool onStories = index < storyCount;
        if (onStories && direction == Nav.Left)
        {
            MoveTo(index - 1);
        }
        else if (onStories && direction == Nav.Right)
        {
            MoveTo(index + 1 < storyCount ? index + 1 : index);
        }
        else if (onStories && direction == Nav.Down)
        {
            rememberedStory = index;
            MoveTo(storyCount);
        }
        else if (index == storyCount && direction == Nav.Up)
        {
            MoveTo(Mathf.Clamp(rememberedStory, 0, storyCount - 1));
        }
        else if (!onStories)
        {
            base.Navigate(direction);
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
        // Emotes in this thread resolve against each sender's own set.
        Phone.Emotes.Want(Peer);
        Phone.Emotes.Want(Data.MySteamId);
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
        string sub = contact.Number + "  ·  " + contact.Presence();
        header.Add(Ui.Label(sub, 10, Ui.Muted));
        if (contact.StatusText != "")
        {
            Label note = Ui.Label(contact.StatusText, 10, Ui.Text);
            note.style.unityFontStyleAndWeight = FontStyle.Italic;
            note.style.marginTop = 2;
            note.style.maxWidth = 240;
            header.Add(note);
        }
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

        // Three rows: the typing box, a strip of canned replies as pills (Left/Right), FaceTime.
        VisualElement sheet = Ui.Box();
        sheet.style.flexShrink = 0;
        sheet.style.backgroundColor = Ui.Surface;
        Ui.Radius(sheet, 18, 18, 0, 0);
        sheet.style.paddingTop = 10;
        sheet.style.paddingBottom = 18;
        sheet.style.paddingLeft = 8;
        sheet.style.paddingRight = 8;
        Root.Add(sheet);

        ReplyRow(sheet, Glyph.Chat, "Type message...", "type", () => View.BeginTyping("Message " + contact.Name, typed => Phone.SendText(Peer, typed), Peer), Ui.Blue);

        Scroll = new ScrollView(ScrollViewMode.Horizontal);
        Scroll.pickingMode = PickingMode.Ignore;
        Scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        Scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        Scroll.style.flexShrink = 0;
        // A horizontal ScrollView does not grow to its content's height; without this the
        // pills collapse to empty bars.
        Scroll.style.height = 36;
        Scroll.style.marginTop = 8;
        Scroll.style.marginBottom = 8;
        Scroll.contentContainer.style.flexDirection = FlexDirection.Row;
        Scroll.contentContainer.style.alignItems = Align.Center;
        Scroll.contentContainer.style.paddingLeft = 2;
        Scroll.contentContainer.style.paddingRight = 8;
        sheet.Add(Scroll);
        firstPill = ItemCount;
        foreach (string reply in replies)
        {
            string text = reply;
            Pill(text, "reply:" + text, () => Phone.SendText(Peer, text));
        }
        lastPill = ItemCount - 1;
        rememberedPill = Mathf.Clamp(rememberedPill, firstPill, lastPill);

        ReplyRow(sheet, Glyph.Video, "FaceTime " + contact.Name, "facetime", () => Phone.StartCall(Peer), Ui.Green);
        ReplyRow(sheet, Glyph.Smile, "Emotes", "emotes", () => View.Push(new EmotePickerScreen(Phone, Peer)), Ui.Amber);
        if (Peer != "bot-test-buddy")
        {
            ReplyRow(sheet, Glyph.Person, "Block or report", "safety", () => View.Push(new ContactScreen(Phone, Peer)), Ui.Muted);
        }
        addRow = -1;
        if (!Data.Contacts.ContainsKey(Peer) && contact.Number != "")
        {
            addRow = ItemCount;
            if (Data.IncomingRequests.ContainsKey(Peer))
            {
                ReplyRow(sheet, Glyph.Plus, "Accept contact request", "add", () => Phone.RespondToRequest(Peer, true), Ui.Blue);
            }
            else if (Data.OutgoingRequests.ContainsKey(Peer))
            {
                ReplyRow(sheet, Glyph.Plus, "Contact request sent", "add", null, Ui.Muted);
            }
            else
            {
                ReplyRow(sheet, Glyph.Plus, "Add " + contact.Name + " to contacts", "add", () => Phone.RequestContact(contact), Ui.Blue);
            }
        }
    }

    int addRow = -1;

    int firstPill;
    int lastPill;
    int rememberedPill = 1;

    // Up/Down move between the three rows; Left/Right move along the pills.
    public override void Navigate(Nav direction)
    {
        int index = SelectedIndex;
        bool onPills = index >= firstPill && index <= lastPill;
        int typeRow = 0;
        int faceTimeRow = lastPill + 1;
        // Rows under the pills (FaceTime, Add, Block or report) are a plain vertical list.
        if (direction == Nav.Down && index >= faceTimeRow && index + 1 < ItemCount)
        {
            MoveTo(index + 1);
            return;
        }
        if (direction == Nav.Up && index > faceTimeRow)
        {
            MoveTo(index - 1);
            return;
        }
        int pill = Mathf.Clamp(rememberedPill, firstPill, lastPill);
        switch (direction)
        {
            case Nav.Left:
                if (onPills && index > firstPill)
                {
                    MoveTo(index - 1);
                }
                break;
            case Nav.Right:
                if (onPills && index < lastPill)
                {
                    MoveTo(index + 1);
                }
                break;
            case Nav.Up:
                if (onPills)
                {
                    MoveTo(typeRow);
                }
                else if (index == faceTimeRow)
                {
                    MoveTo(lastPill >= firstPill ? pill : typeRow);
                }
                break;
            case Nav.Down:
                if (index == typeRow)
                {
                    MoveTo(lastPill >= firstPill ? pill : faceTimeRow);
                }
                else if (onPills)
                {
                    MoveTo(faceTimeRow);
                }
                break;
        }
        if (SelectedIndex >= firstPill && SelectedIndex <= lastPill)
        {
            rememberedPill = SelectedIndex;
        }
    }

    void Pill(string text, string key, Action action)
    {
        VisualElement pill = Ui.Box();
        pill.style.flexShrink = 0;
        pill.style.height = 30;
        pill.style.justifyContent = Justify.Center;
        pill.style.marginRight = 6;
        Ui.Padding(pill, 0, 12);
        Ui.Radius(pill, 15);
        Label label = Ui.Label(text, 12, Ui.Text);
        pill.Add(label);
        Scroll.Add(pill);
        AddItem(pill, action, (element, on) =>
        {
            Ui.Border(element, 1.5f, on ? Ui.Blue : new Color(Ui.Text.r, Ui.Text.g, Ui.Text.b, 0.3f));
            element.style.backgroundColor = on ? Ui.Blue : new Color(0, 0, 0, 0);
            label.style.color = on ? Ui.OnAccent : Ui.Text;
        }, key);
    }

    // An outlined full-width button with an icon, tinted with `color`; filled when selected.
    void ReplyRow(VisualElement parent, Glyph glyph, string text, string key, Action action, Color color)
    {
        VisualElement row = Ui.Row(8);
        row.style.height = 36;
        row.style.flexShrink = 0;
        Ui.Padding(row, 0, 14);
        Ui.Radius(row, 18);
        Color outline = new Color(color.r, color.g, color.b, 0.55f);
        Ui.Border(row, 1.5f, outline);
        // Icons are drawn in a fixed color, so keep a white copy for the selected state.
        VisualElement icon = Icons.Make(glyph, 16, color);
        VisualElement iconOn = Icons.Make(glyph, 16, Color.white);
        iconOn.style.display = DisplayStyle.None;
        row.Add(icon);
        row.Add(iconOn);
        Label label = Ui.Label(text, 13, color);
        row.Add(label);
        parent.Add(row);
        AddItem(row, action, (element, on) =>
        {
            element.style.backgroundColor = on ? color : new Color(0, 0, 0, 0);
            Ui.Border(element, 1.5f, on ? color : outline);
            label.style.color = on ? Color.white : color;
            icon.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
            iconOn.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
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
        List<(string text, string emote)> tokens = Phone.Emotes.Tokenize(message.From, message.Body);
        if (tokens == null)
        {
            bubble.Add(Ui.Wrapped(Ui.Label(message.Body, 13, mine ? Ui.OnAccent : Ui.IncomingText)));
            return bubble;
        }
        // Words and emotes flow together; a message of only a few emotes shows them big
        // with no bubble behind them.
        bool jumbo = tokens.All(t => t.emote != null) && tokens.Count <= 5;
        if (jumbo)
        {
            bubble.style.backgroundColor = new Color(0, 0, 0, 0);
            Ui.Padding(bubble, 2, 2);
        }
        VisualElement flow = Ui.Box();
        flow.style.flexDirection = FlexDirection.Row;
        flow.style.flexWrap = Wrap.Wrap;
        flow.style.alignItems = Align.Center;
        foreach ((string text, string emote) in tokens)
        {
            VisualElement piece = emote != null
                ? Phone.Emotes.Make(message.From, emote, jumbo ? 44 : 22)
                : Ui.Label(text, 13, mine ? Ui.OnAccent : Ui.IncomingText);
            piece.style.marginRight = 4;
            flow.Add(piece);
        }
        bubble.Add(flow);
        return bubble;
    }
}
