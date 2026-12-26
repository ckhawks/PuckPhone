using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// The last look before a photo goes to a contact: Cancel or Send.
public class SendPhotoScreen : PhoneScreen
{
    readonly string peer;
    readonly byte[] jpeg;
    readonly Action sent;
    Texture2D still;

    // Takes ownership of the still. sent runs once it is on its way, to leave for the thread.
    public SendPhotoScreen(PhoneRuntime phone, string peer, byte[] jpeg, Texture2D still, Action sent) : base(phone)
    {
        this.peer = peer;
        this.jpeg = jpeg;
        this.still = still;
        this.sent = sent;
        Columns = 2;
        Select(1);
    }

    // Shrinks a saved photo and opens this screen with it, or says why not.
    public static void Open(PhoneRuntime phone, string peer, string path, Action sent, bool replaceTop = false)
    {
        Texture2D full = PhotoStore.LoadFull(path);
        Texture2D still = null;
        byte[] jpeg = full != null ? StoryCamera.Shrink(full, out still) : null;
        if (full != null)
        {
            UnityEngine.Object.Destroy(full);
        }
        if (jpeg == null)
        {
            if (still != null)
            {
                UnityEngine.Object.Destroy(still);
            }
            phone.View.Notify("Photos", "Could not send that photo.");
            return;
        }
        SendPhotoScreen screen = new SendPhotoScreen(phone, peer, jpeg, still, sent);
        if (replaceTop)
        {
            phone.View.ReplaceTop(screen);
        }
        else
        {
            phone.View.Push(screen);
        }
    }

    protected override void Build()
    {
        VisualElement feed = StoryUi.Backdrop(Root);
        VisualElement image = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        image.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        image.style.backgroundImage = new StyleBackground(still);
        feed.Add(image);

        Label title = Ui.Label("To " + Data.ContactOrStranger(peer).Name, 15, Color.white, FontStyle.Bold);
        Ui.Abs(title, top: 48, left: 20, right: 20);
        title.style.unityTextAlign = TextAnchor.MiddleCenter;
        feed.Add(title);
        if (!string.IsNullOrEmpty(Data.LastError))
        {
            Label error = Ui.Wrapped(Ui.Label(Data.LastError, 12, Color.white));
            Ui.Abs(error, top: 76, left: 16, right: 16);
            error.style.unityTextAlign = TextAnchor.MiddleCenter;
            error.style.backgroundColor = new Color(Ui.Red.r, Ui.Red.g, Ui.Red.b, 0.85f);
            Ui.Padding(error, 6, 10);
            Ui.Radius(error, 10);
            feed.Add(error);
        }

        VisualElement row = Ui.Abs(Ui.Row(8), bottom: 46, left: 16, right: 16);
        feed.Add(row);
        Button(row, "Cancel", View.Pop, "cancel");
        Button(row, "Send", Send, "send");
        Ui.ApplyGaps(feed);
    }

    void Button(VisualElement row, string text, Action action, string key)
    {
        VisualElement pill = Ui.Box();
        pill.style.flexGrow = 1;
        pill.style.flexBasis = 0;
        pill.style.height = 42;
        pill.style.alignItems = Align.Center;
        pill.style.justifyContent = Justify.Center;
        Ui.Radius(pill, 21);
        pill.style.backgroundColor = new Color(0, 0, 0, 0.55f);
        Ui.Border(pill, 1.5f, new Color(1, 1, 1, 0.25f));
        pill.Add(Ui.Label(text, 14, Color.white, FontStyle.Bold));
        row.Add(pill);
        AddItem(pill, action, StoryUi.PillHighlight, key);
    }

    void Send()
    {
        if (Phone.Photos.Send(peer, jpeg))
        {
            sent();
        }
    }

    public override void OnClosed()
    {
        if (still != null)
        {
            UnityEngine.Object.Destroy(still);
        }
        still = null;
    }
}

// A picture from a thread, full screen.
public class ThreadPhotoScreen : PhoneScreen
{
    readonly TextMessage message;

    public ThreadPhotoScreen(PhoneRuntime phone, TextMessage message) : base(phone)
    {
        this.message = message;
    }

    protected override void Build()
    {
        VisualElement feed = StoryUi.Backdrop(Root);
        Texture2D texture = Phone.Photos.Image(message.Photo);
        if (texture != null)
        {
            VisualElement image = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
            image.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            image.style.backgroundImage = new StyleBackground(texture);
            feed.Add(image);
        }
        else
        {
            Label note = Ui.Label(Phone.Photos.IsGone(message.Photo) ? "This photo has expired." : "Loading...", 12, new Color(1, 1, 1, 0.6f));
            Ui.Abs(note, top: 260, left: 0, right: 0);
            note.style.unityTextAlign = TextAnchor.MiddleCenter;
            feed.Add(note);
        }
        VisualElement top = Ui.Abs(Ui.Box(), top: 46, left: 20, right: 20);
        top.style.alignItems = Align.Center;
        bool mine = message.From == Data.MySteamId;
        top.Add(Ui.Label(mine ? "You" : Data.ContactOrStranger(message.From).Name, 14, Color.white, FontStyle.Bold));
        top.Add(Ui.Label(DateTimeOffset.FromUnixTimeMilliseconds(message.At).LocalDateTime.ToString("MMM d, HH:mm"), 11, new Color(1, 1, 1, 0.6f)));
        feed.Add(top);
    }
}
