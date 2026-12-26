using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

public enum StoryRing
{
    None,
    Unseen,
    Seen,
}

// Avatars with a story ring, and the row of them at the top of Messages.
public static class StoryUi
{
    static readonly Color RingTop = Ui.Hex("#ffb347");
    static readonly Color RingBottom = Ui.Hex("#d63cff");

    // The avatar inside a ring: a warm gradient for unseen stories, gray once seen.
    public static VisualElement Ringed(string seed, string name, float size, StoryRing ring)
    {
        if (ring == StoryRing.None)
        {
            return Ui.Avatar(seed, name, size);
        }
        float outer = size + 8;
        VisualElement circle = Ui.Box();
        Ui.Size(circle, outer, outer);
        Ui.Radius(circle, outer / 2);
        circle.style.alignItems = Align.Center;
        circle.style.justifyContent = Justify.Center;
        if (ring == StoryRing.Unseen)
        {
            circle.style.backgroundImage = Textures.Vertical(RingTop, RingBottom);
        }
        else
        {
            circle.style.backgroundColor = new Color(1, 1, 1, 0.25f);
        }
        VisualElement gap = Ui.Box();
        Ui.Size(gap, size + 4, size + 4);
        Ui.Radius(gap, (size + 4) / 2);
        gap.style.backgroundColor = Ui.ScreenDark;
        gap.style.alignItems = Align.Center;
        gap.style.justifyContent = Justify.Center;
        gap.Add(Ui.Avatar(seed, name, size));
        circle.Add(gap);
        return circle;
    }

    // Fills the strip and registers one item per bubble. Returns how many it added.
    public static int BuildStrip(PhoneRuntime phone, ScrollView strip, Action<VisualElement, Action, Action<VisualElement, bool>, string> addItem)
    {
        PhoneData data = phone.Data;
        PhoneSocial social = phone.Social;
        int count = 0;

        List<Story> mine = social.MyLive();
        VisualElement me = Ringed(data.MySteamId, data.MyName, 50, mine.Count > 0 ? StoryRing.Seen : StoryRing.None);
        if (mine.Count == 0)
        {
            // A small blue plus, like adding to your story.
            VisualElement plus = Ui.Abs(Ui.Box(), bottom: -2, right: -2);
            Ui.Size(plus, 20, 20);
            Ui.Radius(plus, 10);
            plus.style.backgroundColor = Ui.Blue;
            Ui.Border(plus, 2, Ui.ScreenDark);
            plus.style.alignItems = Align.Center;
            plus.style.justifyContent = Justify.Center;
            plus.Add(Icons.Make(Glyph.Plus, 11, Color.white));
            me.Add(plus);
        }
        Bubble(strip, me, "Your story", () => phone.View.Push(new MyStoryScreen(phone)), "story:me", addItem);
        count++;

        Dictionary<string, List<Story>> groups = social.OthersByOwner();
        List<string> owners = StoryOrder.Owners(groups);
        for (int i = 0; i < owners.Count; i++)
        {
            string id = owners[i];
            Contact contact = data.ContactOrStranger(id);
            bool unseen = groups[id].Any(s => !s.Seen);
            int index = i;
            VisualElement avatar = Ringed(id, contact.Name, 50, unseen ? StoryRing.Unseen : StoryRing.Seen);
            Bubble(strip, avatar, FirstWord(contact.Name), () => phone.View.Push(new StoryViewerScreen(phone, owners, index)), "story:" + id, addItem);
            count++;
        }
        return count;
    }

    static void Bubble(ScrollView strip, VisualElement avatar, string label, Action open, string key, Action<VisualElement, Action, Action<VisualElement, bool>, string> addItem)
    {
        VisualElement cell = Ui.Box();
        cell.style.width = 66;
        cell.style.flexShrink = 0;
        cell.style.alignItems = Align.Center;
        Ui.Padding(cell, 5, 0);
        Ui.Radius(cell, 14);
        cell.Add(avatar);
        Label name = Ui.Label(label.Length > 10 ? Ui.Shorten(label, 7) : label, 11, Ui.Text);
        name.style.marginTop = 3;
        name.style.maxWidth = 62;
        cell.Add(name);
        strip.Add(cell);
        addItem(cell, open, (element, on) =>
        {
            PhoneScreen.RowHighlight(element, on);
            avatar.style.scale = new Scale(on ? new Vector2(1.06f, 1.06f) : Vector2.one);
            if (on)
            {
                strip.schedule.Execute(() => strip.ScrollTo(element));
            }
        }, key);
    }

    static string FirstWord(string name)
    {
        string trimmed = (name ?? "").Trim();
        int space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed.Substring(0, space) : trimmed;
    }

    // Full-bleed black backdrop, the same reach as the call screen's video.
    public static VisualElement Backdrop(VisualElement root)
    {
        VisualElement feed = Ui.Abs(Ui.Box(), top: -PhoneShape.Current.StatusHeight, right: 0, bottom: -26, left: 0);
        feed.style.backgroundColor = Color.black;
        root.Add(feed);
        return feed;
    }

    // A dark pill button over a photo.
    public static VisualElement OverlayButton(string text, Glyph glyph, Color tint)
    {
        VisualElement pill = Ui.Row(7);
        pill.style.height = 38;
        pill.style.justifyContent = Justify.Center;
        Ui.Padding(pill, 0, 12);
        Ui.Radius(pill, 19);
        pill.style.backgroundColor = new Color(0, 0, 0, 0.55f);
        Ui.Border(pill, 1.5f, new Color(1, 1, 1, 0.25f));
        pill.Add(Icons.Make(glyph, 15, tint));
        pill.Add(Ui.Label(text, 12, Color.white, FontStyle.Bold));
        return pill;
    }

    public static void PillHighlight(VisualElement element, bool on)
    {
        element.style.backgroundColor = on ? Ui.Blue : new Color(0, 0, 0, 0.55f);
        Ui.Border(element, 1.5f, on ? Ui.Blue : new Color(1, 1, 1, 0.25f));
    }
}

// Full-screen story player: segmented progress bar, auto-advance, Left/Right to skip.
public class StoryViewerScreen : PhoneScreen
{
    const float SECONDS_PER_STORY = 5f;

    readonly List<string> owners;
    int ownerIndex;
    // -1: start at the first unseen; -2: start at the last (going back into someone).
    int storyIndex = -1;
    string startId;
    string shownId = "";
    float shownFor;
    VisualElement currentFill;
    List<Story> stories = new List<Story>();

    public StoryViewerScreen(PhoneRuntime phone, List<string> owners, int ownerIndex, string startId = null) : base(phone)
    {
        this.owners = owners;
        this.ownerIndex = ownerIndex;
        this.startId = startId;
    }

    string Owner => ownerIndex >= 0 && ownerIndex < owners.Count ? owners[ownerIndex] : "";
    bool Mine => Owner == Data.MySteamId;
    Story Current => storyIndex >= 0 && storyIndex < stories.Count ? stories[storyIndex] : null;

    List<Story> StoriesOf(string owner)
    {
        if (owner == Data.MySteamId)
        {
            return Phone.Social.MyLive();
        }
        return Phone.Social.OthersByOwner().TryGetValue(owner, out List<Story> list) ? list : new List<Story>();
    }

    protected override void Build()
    {
        stories = StoriesOf(Owner);
        // Follow the story being shown when the list changes under us.
        int byId = stories.FindIndex(s => s.Id == (startId ?? shownId));
        if (byId >= 0)
        {
            storyIndex = byId;
        }
        else if (storyIndex == -1)
        {
            storyIndex = Mine ? 0 : StoryOrder.StartIndex(stories);
        }
        else if (storyIndex == -2)
        {
            storyIndex = stories.Count - 1;
        }
        startId = null;
        storyIndex = Mathf.Clamp(storyIndex, 0, Math.Max(0, stories.Count - 1));

        VisualElement feed = StoryUi.Backdrop(Root);
        Story story = Current;
        currentFill = null;
        if (story == null)
        {
            return;
        }
        Texture2D image = Phone.Social.Image(story.Id);
        if (storyIndex + 1 < stories.Count)
        {
            // Fetch the next one now so it shows without a wait.
            Phone.Social.Image(stories[storyIndex + 1].Id);
        }
        if (image != null)
        {
            VisualElement photo = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
            photo.style.backgroundImage = new StyleBackground(image);
            photo.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            feed.Add(photo);
        }
        else
        {
            Label wait = Ui.Label(Phone.Social.IsGone(story.Id) ? "This story is gone." : "Loading...", 12, new Color(1, 1, 1, 0.6f));
            wait.style.alignSelf = Align.Center;
            wait.style.marginTop = 270;
            feed.Add(wait);
        }

        // Shades so the bars, name and caption read over a bright photo.
        VisualElement topShade = Ui.Abs(Ui.Box(), top: 0, right: 0, left: 0);
        topShade.style.height = 120;
        topShade.style.backgroundImage = Textures.Vertical(new Color(0, 0, 0, 0.6f), new Color(0, 0, 0, 0));
        feed.Add(topShade);

        VisualElement bars = Ui.Abs(Ui.Row(), top: 44, left: 10, right: 10);
        for (int i = 0; i < stories.Count; i++)
        {
            VisualElement track = Ui.Box();
            track.style.flexGrow = 1;
            track.style.height = 3;
            Ui.Radius(track, 1.5f);
            track.style.marginLeft = i == 0 ? 0 : 3;
            track.style.backgroundColor = new Color(1, 1, 1, 0.3f);
            track.style.overflow = Overflow.Hidden;
            VisualElement fill = Ui.Box();
            fill.style.height = 3;
            fill.style.backgroundColor = Color.white;
            fill.style.width = Length.Percent(i < storyIndex ? 100 : 0);
            track.Add(fill);
            bars.Add(track);
            if (i == storyIndex)
            {
                currentFill = fill;
                fill.style.width = Length.Percent(Mathf.Clamp01(shownFor / SECONDS_PER_STORY) * 100f);
            }
        }
        feed.Add(bars);

        Contact who = Mine ? new Contact { SteamId = Data.MySteamId, Name = "My story" } : Data.ContactOrStranger(Owner);
        VisualElement header = Ui.Abs(Ui.Row(8), top: 56, left: 12, right: 12);
        header.Add(Ui.Avatar(Mine ? Data.MySteamId : Owner, Mine ? Data.MyName : who.Name, 30));
        header.Add(Ui.Label(who.Name, 13, Color.white, FontStyle.Bold));
        header.Add(Ui.Label(MessagesScreen.Ago(story.At), 12, new Color(1, 1, 1, 0.7f)));
        feed.Add(header);

        VisualElement bottomShade = Ui.Abs(Ui.Box(), right: 0, bottom: 0, left: 0);
        bottomShade.style.height = 170;
        bottomShade.style.backgroundImage = Textures.Vertical(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.65f));
        feed.Add(bottomShade);

        if (story.Caption != "")
        {
            VisualElement captionBox = Ui.Abs(Ui.Box(), bottom: CaptionBottom(), left: 0, right: 0);
            captionBox.style.backgroundColor = new Color(0, 0, 0, 0.5f);
            Ui.Padding(captionBox, 7, 14);
            Label caption = Ui.Wrapped(Ui.Label(story.Caption, 14, Color.white));
            caption.style.unityTextAlign = TextAnchor.MiddleCenter;
            captionBox.Add(caption);
            feed.Add(captionBox);
        }

        VisualElement footer = Ui.Abs(Ui.Box(), bottom: 44, left: 14, right: 14);
        footer.style.alignItems = Align.Center;
        VisualElement action = Mine
            ? StoryUi.OverlayButton(story.Views == 1 ? "1 view" : story.Views + " views", Glyph.Person, Color.white)
            : StoryUi.OverlayButton("Reply to " + who.Name, Glyph.Chat, Color.white);
        StoryUi.PillHighlight(action, false);
        footer.Add(action);
        Label hint = Ui.Label("Left/Right skip  ·  " + PhoneInput.KeyName(PhoneAction.Back) + " close", 11, new Color(1, 1, 1, 0.55f));
        hint.style.marginTop = 8;
        footer.Add(hint);
        feed.Add(footer);
        Ui.ApplyGaps(feed);
    }

    // Just inside the bottom edge of a camera-shaped photo, which sits centered in the feed; never
    // over the buttons on short phones.
    public static float CaptionBottom()
    {
        PhoneShape shape = PhoneShape.Current;
        float height = shape.InnerHeight + 26;
        float photo = Mathf.Min(shape.ScreenWidth * 4f / 3f, height);
        return Mathf.Max(100, (height - photo) / 2f + 12);
    }

    public override void Navigate(Nav direction)
    {
        if (direction == Nav.Right)
        {
            Phone.Audio.Tap();
            Next();
        }
        else if (direction == Nav.Left)
        {
            Phone.Audio.Tap();
            Previous();
        }
    }

    public override void Activate()
    {
        Story story = Current;
        if (story == null)
        {
            return;
        }
        Phone.Audio.Tap();
        if (Mine)
        {
            View.Push(new StoryDetailScreen(Phone, story.Id));
            return;
        }
        string owner = Owner;
        string name = Data.ContactOrStranger(owner).Name;
        View.BeginTyping("Reply to " + name, text =>
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                Phone.SendText(owner, "Replied to your story: " + text.Trim());
                View.Notify("Sent", "Reply sent to " + name);
            }
        }, owner);
    }

    void Next()
    {
        shownFor = 0;
        shownId = "";
        if (storyIndex + 1 < stories.Count)
        {
            storyIndex++;
        }
        else if (ownerIndex + 1 < owners.Count)
        {
            ownerIndex++;
            storyIndex = -1;
        }
        else
        {
            View.Pop();
            return;
        }
        Rebuild();
    }

    void Previous()
    {
        shownFor = 0;
        shownId = "";
        if (storyIndex > 0)
        {
            storyIndex--;
        }
        else if (ownerIndex > 0)
        {
            ownerIndex--;
            storyIndex = -2;
        }
        Rebuild();
    }

    public override void Tick()
    {
        // Paused while the phone is down or a reply is being typed.
        if (!PhoneView.IsOpenNow || PhoneView.IsTypingText)
        {
            return;
        }
        Story story = Current;
        if (story == null || Phone.Social.IsGone(story.Id))
        {
            // Nothing (left) to show for this person: move on.
            Next();
            return;
        }
        if (Phone.Social.Image(story.Id) == null)
        {
            return;
        }
        if (shownId != story.Id)
        {
            shownId = story.Id;
            shownFor = 0;
            Phone.Social.MarkSeen(story);
        }
        shownFor += Time.unscaledDeltaTime;
        if (currentFill != null)
        {
            currentFill.style.width = Length.Percent(Mathf.Clamp01(shownFor / SECONDS_PER_STORY) * 100f);
        }
        if (shownFor >= SECONDS_PER_STORY)
        {
            Next();
        }
    }
}

// Take a photo with the phone camera (or start from a saved one), add a caption, post it.
public class StoryCameraScreen : PhoneScreen
{
    byte[] jpeg;
    Texture2D still;
    string caption = "";
    VisualElement viewfinder;
    float nextRender;
    int postedBefore;
    bool waiting;
    // Opened from Photos: no viewfinder, so leaving the review leaves the screen.
    readonly bool fromPhotos;

    public StoryCameraScreen(PhoneRuntime phone) : base(phone)
    {
        Columns = 3;
    }

    // Takes ownership of the still.
    public StoryCameraScreen(PhoneRuntime phone, byte[] jpeg, Texture2D still) : this(phone)
    {
        this.jpeg = jpeg;
        this.still = still;
        fromPhotos = true;
    }

    StoryCamera Camera => Phone.Social.Camera;

    protected override void Build()
    {
        VisualElement feed = StoryUi.Backdrop(Root);
        viewfinder = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        viewfinder.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        if (still != null)
        {
            viewfinder.style.backgroundImage = new StyleBackground(still);
        }
        else if (Camera.Preview != null)
        {
            viewfinder.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(Camera.Preview));
        }
        feed.Add(viewfinder);

        VisualElement topShade = Ui.Abs(Ui.Box(), top: 0, right: 0, left: 0);
        topShade.style.height = 110;
        topShade.style.backgroundImage = Textures.Vertical(new Color(0, 0, 0, 0.55f), new Color(0, 0, 0, 0));
        feed.Add(topShade);
        Label title = Ui.Label(still == null ? (Camera.Selfie ? "Selfie" : "Forward camera") : "New story", 15, Color.white, FontStyle.Bold);
        Ui.Abs(title, top: 48, left: 0, right: 0);
        title.style.unityTextAlign = TextAnchor.MiddleCenter;
        feed.Add(title);

        VisualElement bottomShade = Ui.Abs(Ui.Box(), right: 0, bottom: 0, left: 0);
        bottomShade.style.height = 190;
        bottomShade.style.backgroundImage = Textures.Vertical(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.7f));
        feed.Add(bottomShade);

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

        if (still == null)
        {
            BuildShutter(feed);
        }
        else
        {
            BuildReview(feed);
        }
        Ui.ApplyGaps(feed);
    }

    void BuildShutter(VisualElement feed)
    {
        Columns = 1;
        VisualElement bottom = Ui.Abs(Ui.Box(), bottom: 42, left: 0, right: 0);
        bottom.style.alignItems = Align.Center;
        VisualElement ring = Ui.Box();
        Ui.Size(ring, 70, 70);
        Ui.Radius(ring, 35);
        Ui.Border(ring, 4, Color.white);
        ring.style.alignItems = Align.Center;
        ring.style.justifyContent = Justify.Center;
        VisualElement button = Ui.Box();
        Ui.Size(button, 54, 54);
        Ui.Radius(button, 27);
        button.style.backgroundColor = Color.white;
        ring.Add(button);
        bottom.Add(ring);
        Label hint = Ui.Label("Enter to snap  ·  Left / Right to flip", 11, new Color(1, 1, 1, 0.7f));
        hint.style.marginTop = 10;
        bottom.Add(hint);
        feed.Add(bottom);
        AddItem(ring, Snap, (element, on) => button.style.scale = new Scale(on ? new Vector2(0.94f, 0.94f) : Vector2.one), "shutter");
    }

    void BuildReview(VisualElement feed)
    {
        Columns = 3;
        if (caption != "")
        {
            VisualElement captionBox = Ui.Abs(Ui.Box(), bottom: StoryViewerScreen.CaptionBottom(), left: 0, right: 0);
            captionBox.style.backgroundColor = new Color(0, 0, 0, 0.5f);
            Ui.Padding(captionBox, 7, 14);
            Label text = Ui.Wrapped(Ui.Label(caption, 14, Color.white));
            text.style.unityTextAlign = TextAnchor.MiddleCenter;
            captionBox.Add(text);
            feed.Add(captionBox);
        }
        VisualElement row = Ui.Abs(Ui.Row(6), bottom: 46, left: 10, right: 10);
        row.style.justifyContent = Justify.Center;
        feed.Add(row);
        if (Phone.Social.Posting)
        {
            row.Add(StoryUi.OverlayButton("Posting...", Glyph.Clock, Color.white));
            return;
        }
        if (fromPhotos)
        {
            Button(row, "Cancel", Glyph.Cross, View.Pop, "retake");
        }
        else
        {
            Button(row, "Retake", Glyph.Swap, Retake, "retake");
        }
        Button(row, caption == "" ? "Caption" : "Edit", Glyph.Chat, EditCaption, "caption");
        Button(row, "Post", Glyph.Plus, Post, "post");
        if (ItemCount == 3 && SelectedIndex == 0 && !reviewSelected)
        {
            reviewSelected = true;
            Select(2);
        }
    }

    bool reviewSelected;

    void Button(VisualElement row, string text, Glyph glyph, Action action, string key)
    {
        // Icon over label, equal widths: three side-by-side pills don't fit a phone-wide row.
        VisualElement pill = Ui.Box();
        pill.style.flexGrow = 1;
        pill.style.flexBasis = 0;
        pill.style.height = 50;
        pill.style.alignItems = Align.Center;
        pill.style.justifyContent = Justify.Center;
        Ui.Radius(pill, 14);
        pill.style.backgroundColor = new Color(0, 0, 0, 0.55f);
        Ui.Border(pill, 1.5f, new Color(1, 1, 1, 0.25f));
        pill.Add(Icons.Make(glyph, 16, Color.white));
        Label label = Ui.Label(text, 12, Color.white, FontStyle.Bold);
        label.style.marginTop = 3;
        pill.Add(label);
        row.Add(pill);
        AddItem(pill, action, StoryUi.PillHighlight, key);
    }

    void Snap()
    {
        Data.LastError = "";
        jpeg = Camera.Snap(out Texture2D taken);
        if (jpeg == null)
        {
            if (taken != null)
            {
                UnityEngine.Object.Destroy(taken);
            }
            Data.LastError = "Couldn't take the photo. Try again in a moment.";
            Data.Touch();
            return;
        }
        Phone.Audio.Send();
        still = taken;
        reviewSelected = false;
        Rebuild();
    }

    void Retake()
    {
        if (still != null)
        {
            UnityEngine.Object.Destroy(still);
        }
        still = null;
        jpeg = null;
        Data.LastError = "";
        Rebuild();
    }

    void EditCaption()
    {
        View.BeginTyping("Caption (" + SocialText.MAX_CAPTION + " characters)", text =>
        {
            caption = SocialText.Clean(text, SocialText.MAX_CAPTION);
            Rebuild();
        });
    }

    void Post()
    {
        postedBefore = Phone.Social.PostedCount;
        waiting = true;
        Phone.Social.Post(jpeg, caption);
        if (!Phone.Social.Posting)
        {
            waiting = false;
        }
    }

    public override void Navigate(Nav direction)
    {
        if (still == null && (direction == Nav.Left || direction == Nav.Right))
        {
            Camera.Selfie = !Camera.Selfie;
            Phone.Audio.Tap();
            Rebuild();
            return;
        }
        base.Navigate(direction);
    }

    // Backspace on a taken photo goes back to the viewfinder instead of leaving.
    public override bool OnBack()
    {
        if (still != null && !fromPhotos && !Phone.Social.Posting)
        {
            Retake();
            return true;
        }
        return false;
    }

    public override void OnClosed()
    {
        if (still != null)
        {
            UnityEngine.Object.Destroy(still);
        }
        still = null;
    }

    public override void Tick()
    {
        if (waiting && Phone.Social.PostedCount != postedBefore)
        {
            waiting = false;
            if (still != null)
            {
                UnityEngine.Object.Destroy(still);
            }
            still = null;
            jpeg = null;
            View.Pop();
            return;
        }
        if (waiting && !Phone.Social.Posting)
        {
            // Refused; the error shows and the photo stays so it can be retried.
            waiting = false;
        }
        if (still != null || !PhoneView.IsOpenNow || Time.unscaledTime < nextRender)
        {
            return;
        }
        nextRender = Time.unscaledTime + 1f / 15f;
        bool hadTexture = Camera.Preview != null;
        if (Camera.Render())
        {
            if (!hadTexture)
            {
                // The texture is created on the first render.
                viewfinder.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(Camera.Preview));
            }
            viewfinder.MarkDirtyRepaint();
        }
    }
}

// Your story: add to it, watch it, and see who looked.
public class MyStoryScreen : PhoneScreen
{
    public MyStoryScreen(PhoneRuntime phone) : base(phone)
    {
        phone.Social.Refresh();
    }

    protected override void Build()
    {
        Header("My story");
        ErrorLine();
        List();

        VisualElement camera = Ui.Box();
        Ui.Size(camera, 40, 40);
        Ui.Radius(camera, 20);
        camera.style.backgroundColor = Ui.SurfaceRaised;
        camera.style.alignItems = Align.Center;
        camera.style.justifyContent = Justify.Center;
        camera.Add(Icons.Make(Glyph.Camera, 20, Ui.Blue));
        ListRow(camera, "Add to story", "Snap a photo for your contacts, gone in 24 hours", "", () => View.Push(new StoryCameraScreen(Phone)), "add");

        List<Story> live = Phone.Social.MyLive();
        if (live.Count == 0)
        {
            Empty("Nothing posted in the last 24 hours.");
            return;
        }
        int views = live.Sum(s => s.Views);
        string me = Data.MySteamId;
        ListRow(StoryUi.Ringed(me, Data.MyName, 40, StoryRing.Seen), "Watch my story", live.Count + (live.Count == 1 ? " photo" : " photos") + "  ·  " + views + (views == 1 ? " view" : " views"), "", () => View.Push(new StoryViewerScreen(Phone, new List<string> { me }, 0)), "watch");

        SectionLabel("Last 24 hours");
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (Story story in live.OrderByDescending(s => s.At))
        {
            string id = story.Id;
            string title = story.Caption != "" ? story.Caption : "Photo";
            string sub = (story.Views == 1 ? "1 view" : story.Views + " views") + "  ·  " + SocialText.Remaining(story.ExpiresAt, now);
            ListRow(Thumbnail(id), title, sub, MessagesScreen.Ago(story.At), () => View.Push(new StoryDetailScreen(Phone, id)), "story:" + id);
        }
    }

    VisualElement Thumbnail(string id)
    {
        VisualElement thumb = Ui.Box();
        Ui.Size(thumb, 36, 48);
        Ui.Radius(thumb, 6);
        thumb.style.backgroundColor = Ui.SurfaceRaised;
        Texture2D image = Phone.Social.Image(id);
        if (image != null)
        {
            thumb.style.backgroundImage = new StyleBackground(image);
            thumb.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        }
        return thumb;
    }
}

// One of my stories: who has seen it, watch it again, or delete it.
public class StoryDetailScreen : PhoneScreen
{
    readonly string id;

    public StoryDetailScreen(PhoneRuntime phone, string id) : base(phone)
    {
        this.id = id;
        phone.Social.RequestViewers(id);
    }

    protected override void Build()
    {
        Story story = Phone.Social.Mine.Find(s => s.Id == id);
        Header("Viewers");
        List();
        if (story == null)
        {
            Empty("This story is gone.");
            return;
        }
        string me = Data.MySteamId;
        ListRow(Icons.Make(Glyph.Video, 20, Ui.Blue), "Watch", story.Caption != "" ? story.Caption : "Photo", MessagesScreen.Ago(story.At), () => View.Push(new StoryViewerScreen(Phone, new List<string> { me }, 0, id)), "watch");
        ListRow(Icons.Make(Glyph.Cross, 20, Ui.Red), "Delete story", "Removes it for everyone", "", () =>
        {
            Phone.Social.Delete(id);
            View.Pop();
        }, "delete");
        if (LastSubtitle != null)
        {
            LastSubtitle.style.color = Ui.Red;
        }

        if (!Phone.Social.Viewers.TryGetValue(id, out List<StoryViewer> viewers))
        {
            SectionLabel("Seen by");
            Empty("Loading...");
            return;
        }
        SectionLabel("Seen by " + viewers.Count);
        if (viewers.Count == 0)
        {
            Empty("No one yet.");
            return;
        }
        foreach (StoryViewer viewer in viewers)
        {
            string who = viewer.SteamId;
            ListRow(Ui.Avatar(who, viewer.Name, 36), viewer.Name, null, MessagesScreen.Ago(viewer.At), () => View.Push(new ContactScreen(Phone, who)), "viewer:" + who);
        }
    }
}

// Pick or write the short line contacts see under your name.
public class StatusScreen : PhoneScreen
{
    public StatusScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        Header("Status");
        string current = Phone.Social.MyStatus;

        VisualElement card = Ui.Box();
        card.style.marginLeft = 12;
        card.style.marginRight = 12;
        card.style.marginBottom = 8;
        Ui.Padding(card, 12, 14);
        Ui.Radius(card, 16);
        card.style.backgroundColor = Ui.Surface;
        VisualElement row = Ui.Row(12);
        row.Add(Ui.Avatar(Data.MySteamId, Data.MyName, 42));
        VisualElement text = Ui.Box();
        text.style.flexShrink = 1;
        text.style.minWidth = 0;
        text.Add(Ui.Label(Data.MyName, 15, Ui.Text, FontStyle.Bold));
        Label line = Ui.Wrapped(Ui.Label(current != "" ? current : "No status", 13, current != "" ? Ui.Text : Ui.Muted));
        line.style.marginTop = 2;
        line.style.unityFontStyleAndWeight = FontStyle.Italic;
        text.Add(line);
        row.Add(text);
        card.Add(row);
        Root.Add(card);
        Label note = Ui.Wrapped(Ui.Label("Your contacts see this next to your name.", 12, Ui.Muted));
        note.style.marginLeft = 18;
        note.style.marginBottom = 4;
        Root.Add(note);
        ErrorLine();

        List();
        ListRow(Icons.Make(Glyph.Chat, 20, Ui.Blue), "Write your own", "Up to " + SocialText.MAX_STATUS + " characters", "", () =>
        {
            View.BeginTyping("What's up?", typed =>
            {
                if (!string.IsNullOrWhiteSpace(typed))
                {
                    Phone.Social.SetStatus(typed);
                }
            });
        }, "write");
        if (current != "")
        {
            ListRow(Icons.Make(Glyph.Cross, 20, Ui.Red), "Clear status", null, "", () => Phone.Social.SetStatus(""), "clear");
        }
        SectionLabel("Ideas");
        foreach (string idea in SocialText.StatusIdeas)
        {
            string pick = idea;
            ListRow(null, pick, null, pick == current ? "Current" : "", () => Phone.Social.SetStatus(pick), "idea:" + pick);
        }
    }
}
