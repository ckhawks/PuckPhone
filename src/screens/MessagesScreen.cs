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

    // Items: the compose button in the header, the stories row, then the conversations.
    const int COMPOSE = 0;
    const int FIRST_STORY = 1;
    int storyCount;
    int rememberedStory;
    bool selectedOnce;

    int FirstThread => FIRST_STORY + storyCount;

    protected override void Build()
    {
        VisualElement header = Header("Messages");
        header.style.flexDirection = FlexDirection.Row;
        header.style.justifyContent = Justify.SpaceBetween;
        header.style.alignItems = Align.Center;
        VisualElement compose = Ui.Box();
        Ui.Size(compose, 32, 32);
        Ui.Radius(compose, 16);
        compose.style.alignItems = Align.Center;
        compose.style.justifyContent = Justify.Center;
        VisualElement plus = Icons.Make(Glyph.Plus, 18, Ui.Accent);
        VisualElement plusOn = Icons.Make(Glyph.Plus, 18, Ui.OnAccent);
        compose.Add(plus);
        compose.Add(plusOn);
        header.Add(compose);
        AddItem(compose, () => View.Push(new ContactsScreen(Phone, ContactsMode.PickForMessage)), (element, on) =>
        {
            element.style.backgroundColor = on ? Ui.Accent : Ui.SurfaceRaised;
            plus.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
            plusOn.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }, "compose");

        ScrollView strip = new ScrollView(ScrollViewMode.Horizontal);
        strip.pickingMode = PickingMode.Ignore;
        strip.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        strip.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        strip.style.flexShrink = 0;
        strip.style.height = 90;
        strip.style.marginBottom = 2;
        strip.contentContainer.style.flexDirection = FlexDirection.Row;
        strip.contentContainer.style.paddingLeft = 8;
        strip.contentContainer.style.paddingRight = 8;
        Root.Add(strip);
        storyCount = StoryUi.BuildStrip(Phone, strip, AddItem);
        List();

        List<string> peers = Data.ThreadOrder();
        if (!selectedOnce)
        {
            selectedOnce = true;
            Select(peers.Count > 0 ? FirstThread : COMPOSE);
        }
        if (peers.Count == 0)
        {
            Empty("No messages yet. Press + to start one.");
            return;
        }
        foreach (string peer in peers)
        {
            ThreadRow(peer);
        }
    }

    void ThreadRow(string peer)
    {
        Contact contact = Data.ContactOrStranger(peer);
        List<TextMessage> thread = Data.Threads[peer];
        TextMessage last = thread[thread.Count - 1];
        bool unread = Data.Unread.TryGetValue(peer, out int count) && count > 0;

        VisualElement row = Ui.Row(9);
        Ui.Padding(row, 7, 8);
        row.style.paddingLeft = 4;
        Ui.Radius(row, 12);
        row.style.marginBottom = 2;

        // The unread dot has its own column, so read and unread rows line up.
        VisualElement dot = Ui.Box();
        Ui.Size(dot, 8, 8);
        Ui.Radius(dot, 4);
        dot.style.flexShrink = 0;
        dot.style.marginRight = -4;
        dot.style.backgroundColor = unread ? Ui.Accent : new Color(0, 0, 0, 0);
        row.Add(dot);
        row.Add(Ui.Avatar(peer, contact.Name, 42));

        VisualElement text = Ui.Box();
        text.style.flexGrow = 1;
        text.style.flexShrink = 1;
        text.style.minWidth = 0;
        VisualElement top = Ui.Row(6);
        top.style.justifyContent = Justify.SpaceBetween;
        Label name = Ui.Label(contact.Name, 14, Ui.Text, FontStyle.Bold);
        name.style.flexShrink = 1;
        top.Add(name);
        Label when = Ui.Label(Ago(last.At), 12, unread ? Ui.Accent : Ui.Muted);
        when.style.flexShrink = 0;
        top.Add(when);
        text.Add(top);
        Label preview = Ui.Wrapped(Ui.Label(Ui.Shorten((last.From == Data.MySteamId ? "You: " : "") + last.Preview, 52), 13, unread ? Ui.Text : Ui.Muted));
        preview.style.marginTop = 1;
        text.Add(preview);
        row.Add(text);
        Scroll.Add(row);
        AddItem(row, () => View.Push(new ThreadScreen(Phone, peer)), RowHighlight, peer);
    }

    public override void Navigate(Nav direction)
    {
        int index = SelectedIndex;
        bool onStories = index >= FIRST_STORY && index < FirstThread;
        if (index == COMPOSE)
        {
            if (direction == Nav.Down)
            {
                MoveTo(Mathf.Clamp(rememberedStory, FIRST_STORY, FirstThread - 1));
            }
        }
        else if (onStories)
        {
            switch (direction)
            {
                case Nav.Left:
                    MoveTo(Mathf.Max(FIRST_STORY, index - 1));
                    break;
                case Nav.Right:
                    MoveTo(Mathf.Min(FirstThread - 1, index + 1));
                    break;
                case Nav.Up:
                    MoveTo(COMPOSE);
                    break;
                case Nav.Down:
                    MoveTo(FirstThread);
                    break;
            }
            rememberedStory = index;
        }
        else if (index == FirstThread && direction == Nav.Up)
        {
            MoveTo(Mathf.Clamp(rememberedStory, FIRST_STORY, FirstThread - 1));
        }
        else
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

    // Items: the message field, the + button, the row above them (canned replies, or the tools once
    // + is open), the Add row for strangers, then every message shown.
    const int FIELD = 0;
    const int PLUS = 1;
    int firstAbove;
    int lastAbove;
    int rememberedAbove;
    int addRow = -1;
    int firstMessage;
    bool toolsOpen;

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

        // One compact bar that runs up behind the status bar. Their number and status line are on Info.
        VisualElement header = Ui.Row(9);
        Ui.Padding(header, 4, 14);
        header.style.paddingBottom = 9;
        header.style.flexShrink = 0;
        header.style.marginTop = -PhoneShape.Current.StatusHeight;
        header.style.paddingTop = PhoneShape.Current.StatusHeight + 4;
        header.style.borderBottomWidth = 1;
        header.style.borderBottomColor = Ui.Divider;
        header.style.backgroundColor = Ui.Surface;
        VisualElement avatar = Ui.Avatar(Peer, contact.Name, 34);
        header.Add(avatar);
        VisualElement who = Ui.Box();
        who.style.flexShrink = 1;
        who.style.minWidth = 0;
        who.Add(Ui.Label(contact.Name, 15, Ui.Text, FontStyle.Bold));
        who.Add(Ui.Label(contact.Presence(), 12, Ui.StatusTextColor(contact)));
        header.Add(who);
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

        // Registered as items after the controls below, which keep the first indexes.
        List<(VisualElement bubble, TextMessage message)> shown = new List<(VisualElement, TextMessage)>();
        int start = Math.Max(0, thread.Count - 40);
        for (int i = start; i < thread.Count; i++)
        {
            // A time line where the conversation paused, like a phone's.
            bool paused = i == start || thread[i].At - thread[i - 1].At > PAUSE_MS;
            if (paused)
            {
                bubbles.Add(TimeLine(thread[i].At));
            }
            VisualElement bubble = Bubble(thread[i], !paused && thread[i - 1].From == thread[i].From);
            bubbles.Add(bubble);
            shown.Add((bubble, thread[i]));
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
            Label empty = Ui.Label("Say something.", 13, Ui.Muted);
            empty.style.alignSelf = Align.Center;
            empty.style.marginTop = 20;
            bubbles.Add(empty);
        }
        ScrollView view = bubbles;
        view.contentContainer.RegisterCallback<GeometryChangedEvent>(_ =>
        {
            // At the newest message, unless you are reading back.
            if (SelectedIndex >= firstMessage && SelectedIndex < ItemCount)
            {
                ShowSelectedMessage();
            }
            else
            {
                view.verticalScroller.value = view.verticalScroller.highValue;
            }
        });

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
                Select(FIELD);
            }
        }

        BuildControls(contact);

        firstMessage = ItemCount;
        foreach ((VisualElement bubble, TextMessage message) in shown)
        {
            TextMessage open = message;
            AddItem(bubble, () =>
            {
                if (open.Photo != "")
                {
                    View.Push(new ThreadPhotoScreen(Phone, open));
                }
            }, (element, on) => Ui.Border(element, 2, on ? Ui.Text : new Color(0, 0, 0, 0)), "msg:" + message.Id);
        }
        shownBubbles = shown.ConvertAll(pair => pair.bubble);
    }

    const long PAUSE_MS = 60 * 60 * 1000;
    List<VisualElement> shownBubbles = new List<VisualElement>();

    static Label TimeLine(long at)
    {
        DateTime when = DateTimeOffset.FromUnixTimeMilliseconds(at).LocalDateTime;
        string time = when.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
        string day = when.Date == DateTime.Today ? "Today"
            : when.Date == DateTime.Today.AddDays(-1) ? "Yesterday"
            : when.ToString(when > DateTime.Today.AddDays(-6) ? "dddd" : "MMM d", System.Globalization.CultureInfo.InvariantCulture);
        Label label = Ui.Label(day + " " + time, 11, Ui.Muted);
        label.style.alignSelf = Align.Center;
        label.style.marginTop = 10;
        label.style.marginBottom = 4;
        return label;
    }

    // The bottom of the screen: a row of canned replies (or the tools), then + and the message field.
    void BuildControls(Contact contact)
    {
        VisualElement sheet = Ui.Box();
        sheet.style.flexShrink = 0;
        sheet.style.backgroundColor = Ui.Surface;
        sheet.style.borderTopWidth = 1;
        sheet.style.borderTopColor = Ui.Divider;
        sheet.style.paddingTop = 8;
        sheet.style.paddingBottom = PhoneShape.Current.HomeBar ? 20 : 8;
        sheet.style.paddingLeft = 8;
        sheet.style.paddingRight = 8;
        Root.Add(sheet);
        VisualElement above = Ui.Box();
        above.style.marginBottom = 8;
        sheet.Add(above);
        VisualElement row = Ui.Row(7);
        row.style.alignItems = Align.FlexEnd;
        sheet.Add(row);

        VisualElement plus = Ui.Box();
        Ui.Size(plus, 34, 34);
        Ui.Radius(plus, 17);
        plus.style.flexShrink = 0;
        plus.style.alignItems = Align.Center;
        plus.style.justifyContent = Justify.Center;
        VisualElement plusOff = Icons.Make(Glyph.Plus, 18, Ui.Muted);
        VisualElement plusOn = Icons.Make(Glyph.Plus, 18, Ui.OnAccent);
        plus.Add(plusOff);
        plus.Add(plusOn);
        // Turned into an x while the tools are open.
        plus.style.rotate = new Rotate(new Angle(toolsOpen ? 45 : 0, AngleUnit.Degree));
        row.Add(plus);

        bool writing = View.TypingInline;
        AddItem(MessageField(row, "Message", writing), () => View.BeginTyping("Message", typed => Phone.SendText(Peer, typed), Peer, inline: true), writing ? (_, _) => { } : FieldHighlight, "type");
        AddItem(plus, () => ShowTools(!toolsOpen), (element, on) =>
        {
            element.style.backgroundColor = on ? Ui.Accent : Ui.SurfaceRaised;
            plusOff.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
            plusOn.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }, "plus");

        firstAbove = ItemCount;
        if (writing)
        {
            Label hint = Ui.Label("Enter to send  \u00b7  Esc to cancel", 11, Ui.Muted);
            hint.style.alignSelf = Align.Center;
            // As tall as the replies it stands in for, so the conversation stays put.
            hint.style.height = 30;
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            above.Add(hint);
        }
        else if (toolsOpen)
        {
            Tools(above);
        }
        else
        {
            Suggestions(above);
        }
        lastAbove = ItemCount - 1;
        rememberedAbove = Mathf.Clamp(rememberedAbove, firstAbove, Mathf.Max(firstAbove, lastAbove));

        addRow = -1;
        if (!writing && !Data.Contacts.ContainsKey(Peer) && contact.Number != "")
        {
            addRow = ItemCount;
            if (Data.IncomingRequests.ContainsKey(Peer))
            {
                AddRow(sheet, "Accept contact request", () => Phone.RespondToRequest(Peer, true));
            }
            else if (Data.OutgoingRequests.ContainsKey(Peer))
            {
                AddRow(sheet, "Contact request sent", null);
            }
            else
            {
                AddRow(sheet, "Add " + contact.Name + " to contacts", () => Phone.RequestContact(contact));
            }
        }
    }

    // The rounded field text is typed in, right in its place. Also used by Chat.
    public static VisualElement MessageField(VisualElement row, string placeholder, bool writing, PhoneView view)
    {
        VisualElement field = Ui.Row(6);
        field.style.flexGrow = 1;
        field.style.flexShrink = 1;
        field.style.minWidth = 0;
        field.style.minHeight = 34;
        Ui.Padding(field, 5, 12);
        Ui.Radius(field, 17);
        field.style.backgroundColor = Ui.ScreenDark;
        Label text = Ui.Label(placeholder, 14, Ui.Muted);
        text.style.flexGrow = 1;
        text.style.flexShrink = 1;
        field.Add(text);
        if (writing)
        {
            Ui.Wrapped(text);
            Ui.Border(field, 1.5f, Ui.Accent);
            field.style.paddingRight = 5;
            VisualElement send = Ui.Box();
            Ui.Size(send, 22, 22);
            Ui.Radius(send, 11);
            send.style.flexShrink = 0;
            send.style.alignSelf = Align.FlexEnd;
            send.style.backgroundColor = Ui.Accent;
            send.style.alignItems = Align.Center;
            send.style.justifyContent = Justify.Center;
            send.Add(Icons.Make(Glyph.Send, 14, Ui.OnAccent));
            field.Add(send);
            view.ShowTypingIn(text);
        }
        row.Add(field);
        return field;
    }

    VisualElement MessageField(VisualElement row, string placeholder, bool writing) => MessageField(row, placeholder, writing, View);

    public static void FieldHighlight(VisualElement element, bool on)
    {
        Ui.Border(element, 1.5f, on ? Ui.Accent : Ui.Divider);
    }

    void Suggestions(VisualElement parent)
    {
        Scroll = new ScrollView(ScrollViewMode.Horizontal);
        Scroll.pickingMode = PickingMode.Ignore;
        Scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        Scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        Scroll.style.flexShrink = 0;
        // A horizontal ScrollView does not grow to its content's height; without this the
        // pills collapse to empty bars.
        Scroll.style.height = 30;
        Scroll.contentContainer.style.flexDirection = FlexDirection.Row;
        Scroll.contentContainer.style.alignItems = Align.Center;
        Scroll.contentContainer.style.paddingRight = 8;
        parent.Add(Scroll);
        foreach (string reply in replies)
        {
            string text = reply;
            Pill(text, "reply:" + text, () => Phone.SendText(Peer, text));
        }
    }

    void Tools(VisualElement parent)
    {
        VisualElement tools = Ui.Row(6);
        parent.Add(tools);
        if (Data.Contacts.ContainsKey(Peer))
        {
            Tool(tools, Glyph.Photo, "Photo", "photo", PickPhoto);
        }
        Tool(tools, Glyph.Smile, "Emotes", "emotes", () => View.Push(new EmotePickerScreen(Phone, Peer)));
        Tool(tools, Glyph.Video, "Call", "facetime", () => Phone.StartCall(Peer));
        if (Peer != "bot-test-buddy")
        {
            // Block and report are on their contact page.
            Tool(tools, Glyph.Person, "Info", "info", () => View.Push(new ContactScreen(Phone, Peer)));
        }
    }

    void ShowTools(bool open)
    {
        toolsOpen = open;
        rememberedAbove = 0;
        Rebuild();
        // Straight to the first tool; back on + when closing.
        MoveTo(open ? firstAbove : PLUS);
    }

    public override bool OnBack()
    {
        if (toolsOpen)
        {
            ShowTools(false);
            return true;
        }
        return false;
    }

    void PickPhoto()
    {
        View.Push(new GalleryScreen(Phone, path => SendPhotoScreen.Open(Phone, Peer, path, () =>
        {
            // The preview and the picker, back to this thread with the tools put away.
            toolsOpen = false;
            Select(FIELD);
            View.Pop();
            View.Pop();
        })));
    }

    void ShowSelectedMessage()
    {
        int bubble = SelectedIndex - firstMessage;
        if (bubble >= 0 && bubble < shownBubbles.Count)
        {
            bubbles.ScrollTo(shownBubbles[bubble]);
        }
    }

    // From the bottom up: the field (Left to +), the row above, the Add row, then back through the messages.
    public override void Navigate(Nav direction)
    {
        int index = SelectedIndex;
        int next = index;
        bool hasAbove = lastAbove >= firstAbove;
        bool onAbove = hasAbove && index >= firstAbove && index <= lastAbove;
        bool onMessages = index >= firstMessage;
        int newest = ItemCount > firstMessage ? ItemCount - 1 : -1;
        switch (direction)
        {
            case Nav.Left:
                next = index == FIELD ? PLUS : onAbove && index > firstAbove ? index - 1 : index;
                break;
            case Nav.Right:
                next = index == PLUS ? FIELD : onAbove && index < lastAbove ? index + 1 : index;
                break;
            case Nav.Up:
                if (onMessages)
                {
                    next = Mathf.Max(firstMessage, index - 1);
                }
                else if (index <= PLUS && hasAbove)
                {
                    next = rememberedAbove;
                }
                else if (index != addRow && addRow >= 0)
                {
                    next = addRow;
                }
                else
                {
                    next = newest;
                }
                break;
            case Nav.Down:
                if (onMessages && index + 1 < ItemCount)
                {
                    next = index + 1;
                }
                else if (onMessages && addRow >= 0)
                {
                    next = addRow;
                }
                else if ((onMessages || index == addRow) && hasAbove)
                {
                    next = rememberedAbove;
                }
                else
                {
                    next = FIELD;
                }
                break;
        }
        MoveTo(next);
        if (next >= firstMessage)
        {
            ShowSelectedMessage();
        }
        else if (hasAbove && next >= firstAbove && next <= lastAbove)
        {
            rememberedAbove = next;
        }
    }

    // Icon over label, equal widths.
    void Tool(VisualElement row, Glyph glyph, string text, string key, Action action)
    {
        VisualElement button = Ui.Box();
        button.style.flexGrow = 1;
        button.style.flexBasis = 0;
        button.style.height = 48;
        button.style.alignItems = Align.Center;
        button.style.justifyContent = Justify.Center;
        Ui.Radius(button, 12);
        // Icons are drawn in a fixed color, so keep a second copy for the selected state.
        VisualElement icon = Icons.Make(glyph, 18, Ui.Accent);
        VisualElement iconOn = Icons.Make(glyph, 18, Ui.OnAccent);
        button.Add(icon);
        button.Add(iconOn);
        Label label = Ui.Label(text, 11, Ui.Muted);
        label.style.marginTop = 3;
        button.Add(label);
        row.Add(button);
        AddItem(button, action, (element, on) =>
        {
            element.style.backgroundColor = on ? Ui.Accent : Ui.SurfaceRaised;
            label.style.color = on ? Ui.OnAccent : Ui.Muted;
            icon.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
            iconOn.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }, key);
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
        Label label = Ui.Label(text, 13, Ui.Text);
        pill.Add(label);
        Scroll.Add(pill);
        AddItem(pill, action, (element, on) =>
        {
            element.style.backgroundColor = on ? Ui.Accent : Ui.SurfaceRaised;
            label.style.color = on ? Ui.OnAccent : Ui.Text;
        }, key);
    }

    // For strangers, above the replies.
    void AddRow(VisualElement sheet, string text, Action action)
    {
        VisualElement row = Ui.Row(6);
        row.style.height = 32;
        row.style.justifyContent = Justify.Center;
        row.style.marginBottom = 8;
        Ui.Radius(row, 10);
        Color color = action != null ? Ui.Accent : Ui.Muted;
        row.Add(Icons.Make(Glyph.Person, 14, color));
        row.Add(Ui.Label(text, 13, color, FontStyle.Bold));
        sheet.Insert(0, row);
        AddItem(row, action, action != null ? RowHighlight : QuietHighlight, "add");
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

    // The picture is the bubble. A fixed frame in the camera's shape, so loading moves nothing.
    void PhotoBubble(VisualElement bubble, TextMessage message)
    {
        Ui.Padding(bubble, 0, 0);
        Ui.Size(bubble, 138, 184);
        bubble.style.flexShrink = 0;
        bubble.style.overflow = Overflow.Hidden;
        bubble.style.backgroundColor = Ui.SurfaceRaised;
        bubble.style.justifyContent = Justify.Center;
        Texture2D texture = Phone.Photos.Image(message.Photo);
        if (texture != null)
        {
            bubble.style.backgroundImage = new StyleBackground(texture);
            bubble.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            return;
        }
        Label note = Ui.Label(Phone.Photos.IsGone(message.Photo) ? "Photo expired" : "Loading...", 12, Ui.Muted);
        note.style.unityTextAlign = TextAnchor.MiddleCenter;
        bubble.Add(note);
    }

    VisualElement Bubble(TextMessage message, bool sameSenderAsPrevious)
    {
        bool mine = message.From == Data.MySteamId;
        VisualElement bubble = Ui.Box();
        bubble.style.maxWidth = Length.Percent(78);
        bubble.style.alignSelf = mine ? Align.FlexEnd : Align.FlexStart;
        bubble.style.marginTop = sameSenderAsPrevious ? 2 : 7;
        Ui.Padding(bubble, 5, 9);
        // The border shows the selection; always there so nothing moves.
        Ui.Border(bubble, 2, new Color(0, 0, 0, 0));
        float tail = sameSenderAsPrevious ? 17 : 5;
        if (mine)
        {
            Ui.Radius(bubble, 17, 17, tail, 17);
            bubble.style.backgroundColor = Ui.Accent;
        }
        else
        {
            Ui.Radius(bubble, 17, 17, 17, tail);
            bubble.style.backgroundColor = Ui.IncomingBubble;
        }
        if (message.Photo != "")
        {
            PhotoBubble(bubble, message);
            return bubble;
        }
        List<(string text, string emote)> tokens = Phone.Emotes.Tokenize(message.From, message.Body);
        if (tokens == null)
        {
            bubble.Add(Ui.Wrapped(Ui.Label(message.Body, 14, mine ? Ui.OnAccent : Ui.IncomingText)));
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
                : Ui.Label(text, 14, mine ? Ui.OnAccent : Ui.IncomingText);
            piece.style.marginRight = 4;
            flow.Add(piece);
        }
        bubble.Add(flow);
        return bubble;
    }
}
