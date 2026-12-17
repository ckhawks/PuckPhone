using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Linemate: a joke dating app for finding a linemate. Left passes, Right (or Enter) likes, with
// the top card tilting off the screen while the next one grows into place. Up reaches the
// header buttons (matches, your profile, report).
public class DatingScreen : PhoneScreen
{
    public static readonly Color Brand = new Color(1f, 0.33f, 0.45f, 1f);
    public static readonly Color BrandWarm = new Color(1f, 0.55f, 0.3f, 1f);
    public static readonly Color LikeColor = new Color(0.2f, 0.88f, 0.6f, 1f);
    public static readonly Color PassColor = new Color(1f, 0.3f, 0.4f, 1f);
    static readonly Color Backdrop = new Color(0.075f, 0.045f, 0.07f, 1f);

    const float CARD_WIDTH = 256;
    const float CARD_HEIGHT = 372;
    const float SWIPE_SECONDS = 0.34f;
    const float BACK_SCALE = 0.93f;

    PhoneDating Dating => Phone.Dating;

    // The swipe in progress: the card leaving and which way (+1 like, -1 pass).
    DatingCard leaving;
    int leavingDir;
    float leavingT;
    // The card that just moved up behind fades in.
    float appearT = 1;

    VisualElement topCard;
    VisualElement backCard;
    Label likeStamp;
    Label passStamp;
    VisualElement passButton;
    VisualElement likeButton;
    int deckItem = -1;
    int headerFirst = -1;
    int headerCount;

    public DatingScreen(PhoneRuntime phone) : base(phone)
    {
        Dating.RequestProfile();
    }

    protected override void Build()
    {
        Root.style.backgroundColor = Backdrop;
        Root.style.overflow = Overflow.Hidden;
        topCard = null;
        backCard = null;
        likeStamp = null;
        passStamp = null;
        passButton = null;
        likeButton = null;
        deckItem = -1;
        headerFirst = -1;
        headerCount = 0;

        if (!Dating.ProfileLoaded)
        {
            Logo(Root, 26);
            Centered(Data.Connected ? "Lacing up..." : "No service", 13, Ui.Muted, 120);
            return;
        }
        if (Dating.Profile == null)
        {
            BuildWelcome();
            return;
        }
        BuildDeck();
    }

    void BuildWelcome()
    {
        VisualElement top = Ui.Box();
        top.style.alignItems = Align.Center;
        top.style.marginTop = 40;
        Root.Add(top);

        VisualElement badge = Ui.Box();
        Ui.Size(badge, 84, 84);
        Ui.Radius(badge, 26);
        badge.style.backgroundImage = Textures.Vertical(BrandWarm, Brand);
        badge.style.alignItems = Align.Center;
        badge.style.justifyContent = Justify.Center;
        badge.Add(Icons.Make(Glyph.Heart, 46, Color.white));
        top.Add(badge);
        Logo(top, 30).style.marginTop = 14;
        Label tagline = Ui.Label("Find your linemate.", 14, Ui.Text);
        tagline.style.marginTop = 2;
        top.Add(tagline);

        VisualElement points = Ui.Box();
        points.style.marginTop = 28;
        points.style.marginLeft = 30;
        points.style.marginRight = 30;
        Root.Add(points);
        Point(points, Glyph.Heart, LikeColor, "Swipe right on someone who passes.");
        Point(points, Glyph.Cross, PassColor, "Swipe left on someone who doesn't.");
        Point(points, Glyph.Chat, Ui.Blue, "Match, then text them a breakout pass.");

        VisualElement spacer = Ui.Box();
        spacer.style.flexGrow = 1;
        Root.Add(spacer);

        VisualElement button = BrandButton("Make my profile");
        button.style.marginLeft = 30;
        button.style.marginRight = 30;
        Root.Add(button);
        AddItem(button, () => View.Push(new DatingProfileScreen(Phone)), BrandButtonHighlight);
        ErrorLine();

        Label fine = Ui.Wrapped(Ui.Label("A joke app for finding teammates. Keep it PG-13; profiles can be reported.", 10, Ui.Muted));
        fine.style.unityTextAlign = TextAnchor.MiddleCenter;
        fine.style.marginLeft = 30;
        fine.style.marginRight = 30;
        fine.style.marginTop = 10;
        fine.style.marginBottom = 22;
        Root.Add(fine);
    }

    void Point(VisualElement parent, Glyph glyph, Color color, string text)
    {
        VisualElement row = Ui.Row(12);
        row.style.marginBottom = 14;
        VisualElement dot = Ui.Box();
        Ui.Size(dot, 30, 30);
        Ui.Radius(dot, 15);
        dot.style.backgroundColor = new Color(color.r, color.g, color.b, 0.16f);
        dot.style.alignItems = Align.Center;
        dot.style.justifyContent = Justify.Center;
        dot.Add(Icons.Make(glyph, 16, color));
        row.Add(dot);
        Label label = Ui.Wrapped(Ui.Label(text, 13, Ui.Text));
        label.style.flexShrink = 1;
        row.Add(label);
        parent.Add(row);
    }

    void BuildDeck()
    {
        List<DatingCard> showing = new List<DatingCard>();
        if (leaving != null)
        {
            showing.Add(leaving);
        }
        showing.AddRange(Dating.Deck.Where(c => c != leaving));

        // Header: logo, then matches / me / report.
        VisualElement header = Ui.Row();
        Ui.Padding(header, 4, 14);
        header.style.paddingBottom = 8;
        Root.Add(header);
        VisualElement brand = Ui.Row(6);
        brand.Add(Icons.Make(Glyph.Heart, 20, Brand));
        Logo(brand, 22);
        brand.style.flexGrow = 1;
        header.Add(brand);

        // Items: the deck first (selected by default), then the header buttons.
        VisualElement area = Ui.Box();
        area.style.flexGrow = 1;
        area.style.alignItems = Align.Center;
        area.style.justifyContent = Justify.Center;
        Root.Add(area);

        VisualElement controls = Ui.Row(26);
        controls.style.justifyContent = Justify.Center;
        controls.style.marginTop = 10;
        Root.Add(controls);

        Label hint = Ui.Label("", 10, Ui.Muted);
        hint.style.unityTextAlign = TextAnchor.MiddleCenter;
        hint.style.marginTop = 8;
        hint.style.marginBottom = 18;
        Root.Add(hint);

        if (showing.Count == 0)
        {
            EmptyDeck(area);
            hint.text = "Enter to look again";
            VisualElement refresh = BrandButton(Dating.DeckLoaded ? "Look again" : "Loading...");
            refresh.style.width = 180;
            controls.Add(refresh);
            deckItem = ItemCount;
            AddItem(refresh, () => Dating.RequestDeck(true), BrandButtonHighlight, "deck");
        }
        else
        {
            VisualElement stack = Ui.Box();
            Ui.Size(stack, CARD_WIDTH, CARD_HEIGHT);
            area.Add(stack);
            if (showing.Count > 1)
            {
                backCard = Card(showing[1], false);
                stack.Add(backCard);
            }
            topCard = Card(showing[0], true);
            stack.Add(topCard);

            passButton = RoundButton(Glyph.Cross, PassColor, 54);
            likeButton = RoundButton(Glyph.Heart, LikeColor, 54);
            controls.Add(passButton);
            controls.Add(likeButton);
            hint.text = "← Pass      Like →";
            deckItem = ItemCount;
            AddItem(controls, () => Swipe(true), (element, on) =>
            {
                Ui.Border(likeButton, 2, on ? LikeColor : new Color(LikeColor.r, LikeColor.g, LikeColor.b, 0.35f));
                Ui.Border(passButton, 2, on ? PassColor : new Color(PassColor.r, PassColor.g, PassColor.b, 0.35f));
            }, "deck");
        }

        headerFirst = ItemCount;
        int unseen = Dating.NewMatches.Count;
        HeaderButton(header, Glyph.Heart, Dating.Matches.Count, () => View.Push(new DatingMatchesScreen(Phone)), "matches");
        HeaderButton(header, Glyph.Person, 0, () => View.Push(new DatingProfileScreen(Phone)), "me");
        if (showing.Count > 0)
        {
            DatingCard current = showing[0];
            HeaderButton(header, Glyph.Cross, 0, () => View.Push(new DatingReportScreen(Phone, current)), "report", "!");
        }
        headerCount = ItemCount - headerFirst;

        Label error = ErrorLine();
        if (error != null)
        {
            error.style.unityTextAlign = TextAnchor.MiddleCenter;
        }
        ApplyAnimation();
    }

    void EmptyDeck(VisualElement area)
    {
        VisualElement box = Ui.Box();
        box.style.alignItems = Align.Center;
        box.style.marginLeft = 30;
        box.style.marginRight = 30;
        VisualElement circle = Ui.Box();
        Ui.Size(circle, 70, 70);
        Ui.Radius(circle, 35);
        circle.style.backgroundColor = new Color(Brand.r, Brand.g, Brand.b, 0.14f);
        circle.style.alignItems = Align.Center;
        circle.style.justifyContent = Justify.Center;
        circle.Add(Icons.Make(Glyph.Heart, 34, Brand));
        box.Add(circle);
        bool loading = !Dating.DeckLoaded;
        Label title = Ui.Label(loading ? "Finding skaters..." : "The ice is empty", 17, Ui.Text, FontStyle.Bold);
        title.style.marginTop = 14;
        box.Add(title);
        if (!loading)
        {
            Label body = Ui.Wrapped(Ui.Label("You've seen everyone for now. New profiles show up here, and passes come back after a week.", 12, Ui.Muted));
            body.style.unityTextAlign = TextAnchor.MiddleCenter;
            body.style.marginTop = 6;
            box.Add(body);
        }
        area.Add(box);
    }

    VisualElement Card(DatingCard card, bool top)
    {
        VisualElement root = Ui.Abs(Ui.Box(), top: 0, left: 0);
        Ui.Size(root, CARD_WIDTH, CARD_HEIGHT);
        Ui.Radius(root, 22);
        root.style.overflow = Overflow.Hidden;
        root.style.backgroundColor = Ui.SurfaceRaised;
        Ui.Border(root, 1, new Color(1, 1, 1, 0.08f));
        root.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(100));

        (Color a, Color b) = Ui.AvatarColors(card.SteamId);
        VisualElement hero = Ui.Box();
        hero.style.height = 132;
        hero.style.flexShrink = 0;
        hero.style.backgroundImage = Textures.Vertical(a, Color.Lerp(b, Ui.SurfaceRaised, 0.55f));
        hero.style.alignItems = Align.Center;
        hero.style.justifyContent = Justify.Center;
        VisualElement avatar = Ui.Avatar(card.SteamId, card.Name, 94);
        Ui.Border(avatar, 3, Color.white);
        hero.Add(avatar);
        if (card.Online)
        {
            Label online = Ui.Abs(Ui.Label("ONLINE", 9, Color.white, FontStyle.Bold), top: 10, right: 10);
            Ui.Padding(online, 3, 7);
            Ui.Radius(online, 8);
            online.style.backgroundColor = new Color(0.1f, 0.7f, 0.4f, 0.9f);
            online.style.letterSpacing = 1;
            hero.Add(online);
        }
        root.Add(hero);

        VisualElement body = Ui.Box();
        Ui.Padding(body, 10, 14);
        body.style.flexGrow = 1;
        root.Add(body);
        body.Add(Ui.Label(card.Name, 20, Ui.Text, FontStyle.Bold));
        Label position = Ui.Label(PhoneDating.PositionLine(card), 11, Brand, FontStyle.Bold);
        position.style.marginTop = 1;
        body.Add(position);
        if (!string.IsNullOrEmpty(card.Bio))
        {
            Label bio = Ui.Wrapped(Ui.Label(card.Bio, 12, Ui.Text));
            bio.style.marginTop = 6;
            body.Add(bio);
        }
        foreach (DatingPrompt prompt in card.Prompts.Take(3))
        {
            body.Add(PromptBox(prompt));
        }

        if (top)
        {
            likeStamp = Stamp("TAPE TO TAPE", LikeColor, -14);
            likeStamp.style.left = 14;
            root.Add(likeStamp);
            passStamp = Stamp("OFFSIDE", PassColor, 14);
            passStamp.style.right = 14;
            root.Add(passStamp);
        }
        return root;
    }

    public static VisualElement PromptBox(DatingPrompt prompt)
    {
        VisualElement box = Ui.Box();
        box.style.marginTop = 6;
        Ui.Padding(box, 5, 9);
        Ui.Radius(box, 10);
        box.style.backgroundColor = new Color(1, 1, 1, 0.05f);
        Label q = Ui.Label(prompt.Question.ToUpperInvariant(), 8, Ui.Muted, FontStyle.Bold);
        q.style.letterSpacing = 1;
        box.Add(q);
        Label answer = Ui.Wrapped(Ui.Label(prompt.Answer, 12, Ui.Text, FontStyle.Bold));
        answer.style.marginTop = 1;
        box.Add(answer);
        return box;
    }

    static Label Stamp(string text, Color color, float degrees)
    {
        Label stamp = Ui.Abs(Ui.Label(text, 17, color, FontStyle.Bold), top: 26);
        Ui.Padding(stamp, 3, 8);
        Ui.Radius(stamp, 6);
        Ui.Border(stamp, 3, color);
        stamp.style.backgroundColor = new Color(0, 0, 0, 0.25f);
        stamp.style.letterSpacing = 1;
        stamp.style.rotate = new Rotate(Angle.Degrees(degrees));
        stamp.style.opacity = 0;
        return stamp;
    }

    static VisualElement RoundButton(Glyph glyph, Color color, float size)
    {
        VisualElement button = Ui.Box();
        Ui.Size(button, size, size);
        Ui.Radius(button, size / 2);
        button.style.backgroundColor = Ui.Surface;
        Ui.Border(button, 2, new Color(color.r, color.g, color.b, 0.35f));
        button.style.alignItems = Align.Center;
        button.style.justifyContent = Justify.Center;
        button.Add(Icons.Make(glyph, size * 0.46f, color));
        return button;
    }

    void HeaderButton(VisualElement header, Glyph glyph, int count, Action action, string key, string text = null)
    {
        VisualElement button = Ui.Box();
        Ui.Size(button, 32, 32);
        Ui.Radius(button, 16);
        button.style.marginLeft = 6;
        button.style.backgroundColor = Ui.Surface;
        button.style.alignItems = Align.Center;
        button.style.justifyContent = Justify.Center;
        if (text != null)
        {
            button.Add(Ui.Label(text, 15, Ui.Muted, FontStyle.Bold));
        }
        else
        {
            button.Add(Icons.Make(glyph, 16, Ui.Muted));
        }
        if (count > 0)
        {
            VisualElement dot = Ui.Abs(Ui.Box(), top: -4, right: -4);
            dot.style.minWidth = 16;
            dot.style.height = 16;
            Ui.Radius(dot, 8);
            dot.style.backgroundColor = Brand;
            dot.style.alignItems = Align.Center;
            dot.style.justifyContent = Justify.Center;
            Ui.Padding(dot, 0, 4);
            dot.Add(Ui.Label(count > 99 ? "99+" : count.ToString(), 9, Color.white, FontStyle.Bold));
            button.Add(dot);
        }
        header.Add(button);
        AddItem(button, action, (element, on) => element.style.backgroundColor = on ? Ui.Blue : Ui.Surface, key);
    }

    public static Label Logo(VisualElement parent, float size)
    {
        Label logo = Ui.Label("linemate", size, Brand, FontStyle.BoldAndItalic);
        logo.style.unityTextAlign = TextAnchor.MiddleCenter;
        parent.Add(logo);
        return logo;
    }

    void Centered(string text, float size, Color color, float marginTop)
    {
        Label label = Ui.Wrapped(Ui.Label(text, size, color));
        label.style.unityTextAlign = TextAnchor.MiddleCenter;
        label.style.marginTop = marginTop;
        Root.Add(label);
    }

    public static VisualElement BrandButton(string text)
    {
        VisualElement button = Ui.Box();
        button.style.height = 44;
        button.style.flexShrink = 0;
        Ui.Radius(button, 22);
        button.style.backgroundImage = Textures.Vertical(BrandWarm, Brand);
        button.style.alignItems = Align.Center;
        button.style.justifyContent = Justify.Center;
        Ui.Border(button, 2, new Color(1, 1, 1, 0));
        button.Add(Ui.Label(text, 15, Color.white, FontStyle.Bold));
        return button;
    }

    public static void BrandButtonHighlight(VisualElement element, bool on)
    {
        Ui.Border(element, 2, on ? Color.white : new Color(1, 1, 1, 0));
        element.style.scale = new Scale(on ? new Vector2(1.03f, 1.03f) : Vector2.one);
    }

    // ---- Swiping ----

    void Swipe(bool like)
    {
        if (leaving != null)
        {
            FinishSwipe();
        }
        if (Dating.Deck.Count == 0)
        {
            return;
        }
        leaving = Dating.Deck[0];
        leavingDir = like ? 1 : -1;
        leavingT = 0;
        Dating.Swipe(leaving, like);
        Phone.Audio.Tap();
        ApplyAnimation();
    }

    void FinishSwipe()
    {
        DatingCard card = leaving;
        leaving = null;
        appearT = 0;
        Dating.Commit(card);
        Rebuild();
    }

    void ApplyAnimation()
    {
        if (topCard != null)
        {
            if (leaving != null)
            {
                float t = Mathf.Clamp01(leavingT);
                // Tilts quickly, then slides off faster and faster.
                float slide = t * t;
                topCard.style.translate = new Translate(leavingDir * slide * 380f, slide * 50f);
                topCard.style.rotate = new Rotate(Angle.Degrees(leavingDir * 22f * Mathf.Sqrt(t)));
                Label stamp = leavingDir > 0 ? likeStamp : passStamp;
                if (stamp != null)
                {
                    stamp.style.opacity = Mathf.Clamp01(t * 5f);
                }
                VisualElement pressed = leavingDir > 0 ? likeButton : passButton;
                if (pressed != null)
                {
                    float pop = 1f + 0.18f * Mathf.Sin(t * Mathf.PI);
                    pressed.style.scale = new Scale(new Vector2(pop, pop));
                }
            }
            else
            {
                topCard.style.translate = new Translate(0, 0);
                topCard.style.rotate = new Rotate(Angle.Degrees(0));
            }
        }
        if (backCard != null)
        {
            float t = leaving != null ? Mathf.Clamp01(leavingT) : 0f;
            float grow = 1f - (1f - t) * (1f - t);
            float scale = Mathf.Lerp(BACK_SCALE, 1f, grow);
            backCard.style.scale = new Scale(new Vector2(scale, scale));
            backCard.style.translate = new Translate(0, Mathf.Lerp(14f, 0f, grow));
            backCard.style.opacity = Mathf.Lerp(0.55f, 1f, grow) * Mathf.Clamp01(appearT);
        }
    }

    public override void Tick()
    {
        Dating.ScreenFrame = Time.frameCount;
        Dating.RetryProfile();
        if (Dating.Profile != null && !Dating.DeckLoaded)
        {
            Dating.RequestDeck(true);
        }
        bool animate = false;
        if (leaving != null)
        {
            leavingT += Time.unscaledDeltaTime / SWIPE_SECONDS;
            if (leavingT >= 1f)
            {
                FinishSwipe();
            }
            animate = true;
        }
        if (appearT < 1f)
        {
            appearT = Mathf.Min(1f, appearT + Time.unscaledDeltaTime / 0.25f);
            animate = true;
        }
        if (animate)
        {
            ApplyAnimation();
        }
        if (leaving == null && Dating.NewMatches.Count > 0)
        {
            View.Push(new DatingMatchScreen(Phone, Dating.NewMatches.Dequeue(), true));
        }
    }

    public override void Navigate(Nav direction)
    {
        if (deckItem < 0)
        {
            base.Navigate(direction);
            return;
        }
        int index = SelectedIndex;
        bool onHeader = index >= headerFirst && index < headerFirst + headerCount;
        switch (direction)
        {
            case Nav.Left:
                if (onHeader)
                {
                    MoveTo(Math.Max(headerFirst, index - 1));
                }
                else if (topCard != null)
                {
                    Swipe(false);
                }
                break;
            case Nav.Right:
                if (onHeader)
                {
                    MoveTo(Math.Min(headerFirst + headerCount - 1, index + 1));
                }
                else if (topCard != null)
                {
                    Swipe(true);
                }
                break;
            case Nav.Up:
                if (!onHeader && headerCount > 0)
                {
                    MoveTo(headerFirst);
                }
                break;
            case Nav.Down:
                if (onHeader)
                {
                    MoveTo(deckItem);
                }
                break;
        }
    }
}

// Your Linemate profile: bio, positions and up to three prompt answers.
public class DatingProfileScreen : PhoneScreen
{
    const int MAX_BIO = 120;

    PhoneDating Dating => Phone.Dating;
    string bio;
    string position;
    string lookingFor;
    readonly DatingPrompt[] prompts = new DatingPrompt[3];
    readonly bool exists;
    bool confirmDelete;
    int playItem = -1;
    int wantItem = -1;

    public DatingProfileScreen(PhoneRuntime phone) : base(phone)
    {
        DatingCard profile = Dating.Profile;
        exists = profile != null;
        bio = profile?.Bio ?? "";
        position = profile?.Position ?? "any";
        lookingFor = profile?.LookingFor ?? "any";
        if (profile != null)
        {
            for (int i = 0; i < prompts.Length && i < profile.Prompts.Count; i++)
            {
                DatingPrompt p = profile.Prompts[i];
                prompts[i] = new DatingPrompt { Id = p.Id, Question = p.Question, Answer = p.Answer };
            }
        }
    }

    public void SetPrompt(int slot, DatingPrompt prompt)
    {
        prompts[slot] = prompt;
    }

    public IEnumerable<string> UsedPromptIds(int exceptSlot)
    {
        for (int i = 0; i < prompts.Length; i++)
        {
            if (i != exceptSlot && prompts[i] != null)
            {
                yield return prompts[i].Id;
            }
        }
    }

    protected override void Build()
    {
        Header(exists ? "My profile" : "New profile");
        List();

        VisualElement me = Ui.Row(12);
        Ui.Padding(me, 4, 10);
        me.style.marginBottom = 6;
        me.Add(Ui.Avatar(Data.MySteamId, Data.MyName, 54));
        VisualElement who = Ui.Box();
        who.style.flexShrink = 1;
        who.Add(Ui.Label(Data.MyName == "" ? "You" : Data.MyName, 17, Ui.Text, FontStyle.Bold));
        Label note = Ui.Wrapped(Ui.Label("Your picture and name come from the game.", 11, Ui.Muted));
        note.style.marginTop = 2;
        who.Add(note);
        me.Add(who);
        Scroll.Add(me);

        SectionLabel("About you");
        string bioText = bio == "" ? "Say what kind of linemate you are" : bio;
        ListRow(null, "Bio", bioText, bio.Length + "/" + MAX_BIO, () => View.BeginTyping("Your bio (" + MAX_BIO + " characters)", typed =>
        {
            typed = (typed ?? "").Trim();
            bio = typed.Length > MAX_BIO ? typed.Substring(0, MAX_BIO) : typed;
            Rebuild();
        }), "bio");
        playItem = ItemCount;
        ListRow(null, "I play", null, PhoneDating.PositionName(position) + "  ‹ ›", () => position = Cycle(position, 1), "play");
        wantItem = ItemCount;
        ListRow(null, "Looking for", null, PhoneDating.PositionName(lookingFor) + "  ‹ ›", () => lookingFor = Cycle(lookingFor, 1), "want");

        SectionLabel("Prompts (pick up to 3)");
        for (int i = 0; i < prompts.Length; i++)
        {
            int slot = i;
            DatingPrompt prompt = prompts[i];
            if (prompt == null)
            {
                ListRow(null, "Add a prompt", "Favorite penalty, shot of choice...", "+", () => View.Push(new DatingPromptPickerScreen(Phone, this, slot)), "prompt" + i);
            }
            else
            {
                ListRow(null, prompt.Question, prompt.Answer, "Edit", () => View.Push(new DatingPromptPickerScreen(Phone, this, slot)), "prompt" + i);
            }
        }

        VisualElement save = DatingScreen.BrandButton(exists ? "Save profile" : "Start swiping");
        save.style.marginTop = 14;
        save.style.marginLeft = 10;
        save.style.marginRight = 10;
        Scroll.Add(save);
        AddItem(save, Save, DatingScreen.BrandButtonHighlight, "save");

        if (exists)
        {
            VisualElement delete = Ui.Row();
            delete.style.height = 40;
            delete.style.marginTop = 14;
            Ui.Padding(delete, 0, 14);
            Ui.Radius(delete, 12);
            delete.style.backgroundColor = Ui.Surface;
            Label label = Ui.Label(confirmDelete ? "Press Enter again to delete" : "Delete my profile", 13, Ui.Red);
            delete.Add(label);
            Scroll.Add(delete);
            AddItem(delete, () =>
            {
                if (!confirmDelete)
                {
                    confirmDelete = true;
                    Rebuild();
                    return;
                }
                Dating.DeleteProfile();
                View.Notify("Profile deleted", "You've hung up the skates.");
                View.Pop();
            }, (element, on) =>
            {
                element.style.backgroundColor = on ? Ui.Red : Ui.Surface;
                label.style.color = on ? Color.white : Ui.Red;
            }, "delete");
        }
        Label fine = Ui.Wrapped(Ui.Label("Everyone with a Linemate profile can see it. Bios are filtered and can be reported.", 10, Ui.Muted));
        fine.style.marginTop = 12;
        fine.style.marginLeft = 10;
        fine.style.marginRight = 10;
        Scroll.Add(fine);
        ErrorLine();
    }

    void Save()
    {
        List<DatingPrompt> chosen = prompts.Where(p => p != null).ToList();
        Dating.SaveProfile(bio, position, lookingFor, chosen);
        View.Notify("Linemate", exists ? "Profile saved" : "You're on the ice. Start swiping!");
        View.Pop();
    }

    static string Cycle(string value, int step)
    {
        int index = Array.IndexOf(PhoneDating.Positions, value);
        int count = PhoneDating.Positions.Length;
        return PhoneDating.Positions[((index < 0 ? count - 1 : index) + step + count) % count];
    }

    public override void Activate()
    {
        base.Activate();
        if (SelectedIndex == playItem || SelectedIndex == wantItem)
        {
            Rebuild();
        }
    }

    public override void Navigate(Nav direction)
    {
        int index = SelectedIndex;
        if ((direction == Nav.Left || direction == Nav.Right) && (index == playItem || index == wantItem))
        {
            int step = direction == Nav.Right ? 1 : -1;
            if (index == playItem)
            {
                position = Cycle(position, step);
            }
            else
            {
                lookingFor = Cycle(lookingFor, step);
            }
            Phone.Audio.Tap();
            Rebuild();
            return;
        }
        if (direction != Nav.Up && direction != Nav.Down)
        {
            return;
        }
        if (confirmDelete)
        {
            confirmDelete = false;
            Rebuild();
        }
        base.Navigate(direction);
    }
}

// Picks a question and canned answer for one prompt slot.
public class DatingPromptPickerScreen : PhoneScreen
{
    readonly DatingProfileScreen editor;
    readonly int slot;

    public DatingPromptPickerScreen(PhoneRuntime phone, DatingProfileScreen editor, int slot) : base(phone)
    {
        this.editor = editor;
        this.slot = slot;
    }

    protected override void Build()
    {
        Header("Pick a prompt");
        List();
        HashSet<string> used = new HashSet<string>(editor.UsedPromptIds(slot));
        ListRow(null, "No prompt", "Leave this one empty", "", () =>
        {
            editor.SetPrompt(slot, null);
            View.Pop();
        }, "none");
        List<DatingPromptChoice> catalog = Phone.Dating.Catalog;
        if (catalog.Count == 0)
        {
            Empty("No prompts loaded. Try again in a moment.");
        }
        foreach (DatingPromptChoice choice in catalog)
        {
            if (used.Contains(choice.Id))
            {
                continue;
            }
            SectionLabel(choice.Question);
            foreach (string option in choice.Options)
            {
                DatingPromptChoice c = choice;
                string answer = option;
                ListRow(null, answer, null, "", () =>
                {
                    editor.SetPrompt(slot, new DatingPrompt { Id = c.Id, Question = c.Question, Answer = answer });
                    View.Pop();
                }, c.Id + ":" + answer);
            }
        }
    }
}

// "It's a match!" right after a mutual like, and the same page for a match from the list.
public class DatingMatchScreen : PhoneScreen
{
    readonly DatingCard match;
    readonly bool celebrate;
    bool animated;

    public DatingMatchScreen(PhoneRuntime phone, DatingCard match, bool celebrate) : base(phone)
    {
        this.match = match;
        this.celebrate = celebrate;
    }

    protected override void Build()
    {
        Root.style.backgroundImage = Textures.Vertical(new Color(0.55f, 0.12f, 0.32f, 1f), new Color(0.12f, 0.04f, 0.1f, 1f));
        Root.style.overflow = Overflow.Hidden;

        Label title = Ui.Label(celebrate ? "It's a match!" : match.Name, celebrate ? 34 : 26, Color.white, FontStyle.BoldAndItalic);
        title.style.unityTextAlign = TextAnchor.MiddleCenter;
        title.style.marginTop = celebrate ? 34 : 22;
        Root.Add(title);
        string line = celebrate
            ? "You and " + match.Name + " both want to run a line together."
            : PhoneDating.PositionLine(match) + (match.At > 0 ? "  ·  matched " + Contact.Ago(match.At) + " ago" : "");
        Label sub = Ui.Wrapped(Ui.Label(line, 12, new Color(1, 1, 1, 0.8f)));
        sub.style.unityTextAlign = TextAnchor.MiddleCenter;
        sub.style.marginTop = 4;
        sub.style.marginLeft = 26;
        sub.style.marginRight = 26;
        Root.Add(sub);

        VisualElement pair = Ui.Row();
        pair.style.justifyContent = Justify.Center;
        pair.style.marginTop = 24;
        pair.style.height = 112;
        Root.Add(pair);
        VisualElement mine = Ui.Avatar(Data.MySteamId, Data.MyName, 104);
        VisualElement theirs = Ui.Avatar(match.SteamId, match.Name, 104);
        Ui.Border(mine, 3, Color.white);
        Ui.Border(theirs, 3, Color.white);
        mine.style.rotate = new Rotate(Angle.Degrees(-8));
        theirs.style.rotate = new Rotate(Angle.Degrees(8));
        theirs.style.marginLeft = -18;
        pair.Add(mine);
        pair.Add(theirs);
        VisualElement heart = Ui.Abs(Ui.Box(), top: 76);
        heart.style.left = Length.Percent(50);
        heart.style.marginLeft = -17;
        Ui.Size(heart, 34, 34);
        Ui.Radius(heart, 17);
        heart.style.backgroundColor = Color.white;
        heart.style.alignItems = Align.Center;
        heart.style.justifyContent = Justify.Center;
        heart.Add(Icons.Make(Glyph.Heart, 20, DatingScreen.Brand));
        pair.Add(heart);
        if (!animated)
        {
            animated = true;
            Ui.PopIn(mine, false);
            Ui.PopIn(theirs, true);
        }

        if (!celebrate)
        {
            VisualElement details = Ui.Box();
            details.style.marginTop = 10;
            details.style.marginLeft = 22;
            details.style.marginRight = 22;
            if (!string.IsNullOrEmpty(match.Bio))
            {
                Label bio = Ui.Wrapped(Ui.Label(match.Bio, 12, Color.white));
                bio.style.unityTextAlign = TextAnchor.MiddleCenter;
                details.Add(bio);
            }
            foreach (DatingPrompt prompt in match.Prompts.Take(2))
            {
                details.Add(DatingScreen.PromptBox(prompt));
            }
            Root.Add(details);
        }

        VisualElement spacer = Ui.Box();
        spacer.style.flexGrow = 1;
        Root.Add(spacer);

        VisualElement buttons = Ui.Box();
        buttons.style.marginLeft = 26;
        buttons.style.marginRight = 26;
        buttons.style.marginBottom = 22;
        Root.Add(buttons);

        Button(buttons, "Send a text", true, () =>
        {
            if (!Data.Contacts.ContainsKey(match.SteamId))
            {
                // So the thread shows their name, not "Unknown".
                Data.People[match.SteamId] = new Contact
                {
                    SteamId = match.SteamId,
                    Name = match.Name,
                    Number = match.Number,
                    Online = match.Online,
                    Status = match.Online ? "available" : "offline",
                };
            }
            if (celebrate)
            {
                View.ReplaceTop(new ThreadScreen(Phone, match.SteamId));
            }
            else
            {
                View.Push(new ThreadScreen(Phone, match.SteamId));
            }
        });
        if (Data.Contacts.ContainsKey(match.SteamId))
        {
            Button(buttons, "In your contacts", false, null);
        }
        else if (Data.OutgoingRequests.ContainsKey(match.SteamId))
        {
            Button(buttons, "Contact request sent", false, null);
        }
        else if (Data.IncomingRequests.ContainsKey(match.SteamId))
        {
            Button(buttons, "Accept their contact request", false, () => Phone.RespondToRequest(match.SteamId, true));
        }
        else if (match.Number != "")
        {
            Button(buttons, "Add as contact", false, () => Phone.RequestContact(new Contact { SteamId = match.SteamId, Name = match.Name, Number = match.Number }));
        }
        if (celebrate)
        {
            Button(buttons, "Keep swiping", false, () => View.Pop());
        }
        else
        {
            Button(buttons, "Report profile", false, () => View.Push(new DatingReportScreen(Phone, match)));
        }
    }

    void Button(VisualElement parent, string text, bool primary, Action action)
    {
        VisualElement button = Ui.Box();
        button.style.height = 42;
        button.style.marginTop = 8;
        Ui.Radius(button, 21);
        button.style.alignItems = Align.Center;
        button.style.justifyContent = Justify.Center;
        Color fill = primary ? Color.white : new Color(1, 1, 1, 0.12f);
        Color ink = primary ? DatingScreen.Brand : Color.white;
        button.style.backgroundColor = fill;
        Ui.Border(button, 2, new Color(1, 1, 1, 0));
        Label label = Ui.Label(text, 14, action == null ? new Color(1, 1, 1, 0.6f) : ink, FontStyle.Bold);
        button.Add(label);
        parent.Add(button);
        AddItem(button, action, (element, on) =>
        {
            Ui.Border(element, 2, on ? Color.white : new Color(1, 1, 1, 0));
            element.style.backgroundColor = on && !primary ? new Color(1, 1, 1, 0.24f) : fill;
        }, text);
    }
}

// Everyone you matched with, newest first.
public class DatingMatchesScreen : PhoneScreen
{
    public DatingMatchesScreen(PhoneRuntime phone) : base(phone)
    {
        Phone.Dating.RequestMatches();
    }

    protected override void Build()
    {
        Header("Matches");
        List();
        PhoneDating dating = Phone.Dating;
        if (dating.Matches.Count == 0)
        {
            Empty(dating.MatchesLoaded ? "No matches yet. Get out there and swipe." : Data.Connected ? "Loading..." : "No service");
            return;
        }
        foreach (DatingCard match in dating.Matches)
        {
            DatingCard m = match;
            VisualElement avatar = Ui.Avatar(m.SteamId, m.Name, 44);
            string subtitle = m.Prompts.Count > 0 ? m.Prompts[0].Answer : PhoneDating.PositionLine(m);
            string trailing = m.Online ? "Online" : m.At > 0 ? Contact.Ago(m.At) : "";
            ListRow(avatar, m.Name, subtitle, trailing, () => View.Push(new DatingMatchScreen(Phone, m, false)), m.SteamId);
        }
    }
}

// Confirms reporting a Linemate profile. The relay keeps the bio as evidence.
public class DatingReportScreen : PhoneScreen
{
    readonly DatingCard card;

    public DatingReportScreen(PhoneRuntime phone, DatingCard card) : base(phone)
    {
        this.card = card;
    }

    protected override void Build()
    {
        Header("Report profile");
        Label intro = Ui.Wrapped(Ui.Label("Report " + card.Name + "'s Linemate profile to puckstats staff? Their bio and prompts are sent along, and you won't see them here again.", 12, Ui.Muted));
        intro.style.marginLeft = 16;
        intro.style.marginRight = 16;
        intro.style.marginBottom = 10;
        Root.Add(intro);
        List();
        ListRow(null, "Report", null, "", () =>
        {
            Phone.Dating.Report(card.SteamId);
            View.Pop();
            // Only matches carry a number: reported from a match page, which is now stale too.
            if (card.Number != "")
            {
                View.Pop();
            }
        }, "report");
        ListRow(null, "Cancel", null, "", () => View.Pop(), "cancel");
    }
}
