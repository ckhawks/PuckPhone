using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

namespace PuckPhone;

// The phone on screen: frame, status bar, screen stack, slide animation, notifications,
// arrow-key input and the typing box. Lives in the game's UI Toolkit panel.
public class PhoneView : IDisposable
{
    // The slab's height in points. phoneScale sizes this to the screen; other shapes keep the
    // same points-per-pixel so a brick phone really is bigger than a mini.
    const float REFERENCE_HEIGHT = 620;

    // Size of the screen area for the current shape, for screens that need to fit in it.
    public float ScreenWidth => PhoneShape.Current.ScreenWidth;
    public float ScreenHeight => PhoneShape.Current.InnerHeight;

    // Typing, or an app that wants the whole keyboard (the piano): game input is blocked.
    public static bool IsTyping => instance != null && (instance.typing || instance.CapturesKeyboard || instance.keyCapture != null);

    // True while the visible screen takes letter keys for itself.
    bool CapturesKeyboard => isOpen && phone.Data.Call.Phase == CallPhase.None && Top != null && Top.CapturesKeyboard;
    public static bool IsOpenNow => instance != null && instance.isOpen;
    // Typing a message (not the piano), for the dots others see over your head.
    public static bool IsTypingText => instance != null && instance.typing;
    static PhoneView instance;

    readonly PhoneRuntime phone;
    readonly VisualElement overlay = Ui.Box("PuckPhone");
    readonly VisualElement body = Ui.Box();
    readonly VisualElement screen = Ui.Box();
    // Everything drawn on the screen. Turned back upright inside the screen when the phone is on its side.
    readonly VisualElement face = Ui.Box();
    readonly VisualElement content = Ui.Box();
    readonly VisualElement statusBar;
    readonly Label statusTime;
    readonly VisualElement statusBars;
    readonly VisualElement dndMoon;
    readonly VisualElement cutout = Ui.Box();
    readonly VisualElement homeBar = Ui.Box();
    Color statusColor = Color.white;
    Dictionary<string, VisualElement> hardwareKeys = new Dictionary<string, VisualElement>();
    int appearanceVersion;
    readonly VisualElement toast = Ui.Box();
    readonly VisualElement banner = Ui.Box();
    readonly Label bannerTitle;
    readonly Label bannerBody;
    float bannerUntil = -1;
    float bannerSlide = 1f;
    readonly Label toastTitle;
    readonly Label toastBody;
    readonly Label toastHint;
    readonly List<PhoneScreen> stack = new List<PhoneScreen>();
    CallScreen callScreen;

    bool isOpen;
    bool otherUiWasOpen;
    bool openedForCall;
    float openProgress;
    bool landscape;
    // 0 upright, 1 on its side.
    float turn;
    float toastUntil = -1;
    float toastSlide = 1f;
    int builtRevision = -1;
    CallPhase builtCallPhase = CallPhase.None;
    float lastRebuildAt;
    string shownClock = "";
    string fontSource;
    UIManager uiManager;
    float nextManagerSearch;
    float nextFontSearch;

    // Typing box.
    bool typing;
    // The visible screen draws the text in its own message field; there is no separate box.
    bool typingInline;
    // Settings > Controls waiting for the next key press.
    Action<Key> keyCapture;
    int keyCaptureFrame = -1;
    int keyCaptureEndedFrame = -1;
    int typingStartedFrame = -1;
    int typingEndedFrame = -1;
    VisualElement typeBox;
    Label typeLabel;
    string typePlaceholder = "";
    readonly System.Text.StringBuilder typeText = new System.Text.StringBuilder();
    Keyboard typingKeyboard;
    bool typeCaretOn = true;
    float backspaceRepeatAt;
    Action<string> typeSubmit;
    string typeTo;

    public PhoneView(PhoneRuntime phone)
    {
        this.phone = phone;
        instance = this;

        overlay.style.position = Position.Absolute;
        overlay.style.left = 0;
        overlay.style.right = 0;
        overlay.style.top = 0;
        overlay.style.bottom = 0;

        // Body: the case around the screen. Its shape and colors are set in ApplyFrame.
        Ui.Abs(body, bottom: 0);
        overlay.Add(body);

        screen.style.overflow = Overflow.Hidden;
        screen.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        body.Add(screen);

        // Content first so the status bar, island and home bar draw over full-bleed screens.
        screen.Add(face);
        content.style.flexGrow = 1;
        face.Add(content);

        statusBar = Ui.Abs(Ui.Row(), top: 0, left: 0, right: 0);
        statusBar.style.flexShrink = 0;
        statusBar.style.justifyContent = Justify.SpaceBetween;
        statusTime = Ui.Label("", 13, Ui.Text, FontStyle.Bold);
        statusBar.Add(statusTime);
        statusBars = Ui.Row(2);
        statusBars.style.alignItems = Align.FlexEnd;
        dndMoon = Icons.Make(Glyph.Moon, 13, new Color(0.69f, 0.55f, 1f, 1f));
        dndMoon.style.marginRight = 6;
        VisualElement right = Ui.Row();
        right.Add(dndMoon);
        right.Add(statusBars);
        statusBar.Add(right);
        for (int i = 0; i < 4; i++)
        {
            VisualElement bar = Ui.Box();
            Ui.Size(bar, 3.5f, 4 + i * 2.5f);
            Ui.Radius(bar, 1);
            statusBars.Add(bar);
        }
        face.Add(statusBar);

        Ui.Abs(cutout);
        cutout.style.backgroundColor = Color.black;
        cutout.style.left = Length.Percent(50);
        screen.Add(cutout);

        Ui.Abs(homeBar, bottom: 7);
        Ui.Size(homeBar, 100, 4);
        Ui.Radius(homeBar, 2);
        homeBar.style.left = Length.Percent(50);
        homeBar.style.marginLeft = -50;
        face.Add(homeBar);

        // In-phone notification banner, for things that happen while the phone is up.
        Ui.Abs(banner, top: 46, left: 8, right: 8);
        Ui.Radius(banner, 16);
        Ui.Padding(banner, 9, 12);
        // Solid: the game blends in linear color, where even a few percent of a bright avatar shows.
        banner.style.backgroundColor = new Color(0.17f, 0.18f, 0.22f, 1f);
        Ui.Border(banner, 1, new Color(1, 1, 1, 0.08f));
        // Notifications stay dark in every theme, so their text is fixed white.
        bannerTitle = Ui.Label("", 13, Color.white, FontStyle.Bold);
        bannerBody = Ui.Label("", 13, new Color(0.85f, 0.86f, 0.9f));
        banner.Add(bannerTitle);
        banner.Add(bannerBody);
        banner.style.display = DisplayStyle.None;
        face.Add(banner);

        // Notification banner shown above the phone's spot while it is put away.
        Ui.Abs(toast, bottom: 24);
        toast.style.width = 300;
        Ui.Radius(toast, 16);
        Ui.Padding(toast, 10, 14);
        toast.style.backgroundColor = new Color(0.12f, 0.13f, 0.16f, 1f);
        Ui.Border(toast, 1, new Color(1, 1, 1, 0.08f));
        VisualElement toastRow = Ui.Row(10);
        VisualElement toastIcon = Ui.Box();
        Ui.Size(toastIcon, 30, 30);
        Ui.Radius(toastIcon, 8);
        toastIcon.style.backgroundImage = Textures.Vertical(Ui.Hex("#5ce16b"), Ui.Hex("#1fb93a"));
        toastIcon.style.alignItems = Align.Center;
        toastIcon.style.justifyContent = Justify.Center;
        toastIcon.Add(Icons.Make(Glyph.Chat, 18, Color.white));
        toastRow.Add(toastIcon);
        VisualElement toastText = Ui.Box();
        toastText.style.flexShrink = 1;
        toastText.style.minWidth = 0;
        toastTitle = Ui.Label("", 13, Color.white, FontStyle.Bold);
        toastBody = Ui.Label("", 13, new Color(0.85f, 0.86f, 0.9f));
        toastText.Add(toastTitle);
        toastText.Add(toastBody);
        toastRow.Add(toastText);
        toast.Add(toastRow);
        toastHint = Ui.Label("", 11, new Color(0.56f, 0.58f, 0.62f, 1f));
        toastHint.style.marginTop = 4;
        toastHint.style.alignSelf = Align.FlexEnd;
        toast.Add(toastHint);
        toast.style.display = DisplayStyle.None;
        overlay.Add(toast);

        overlay.style.display = DisplayStyle.None;
        Ui.ApplyGaps(overlay);

        Theme.Set(Theme.Find(phone.Config.theme));
        PhoneShape.Set(PhoneShape.Find(phone.Config.phoneShape));
        ApplyFrame();
    }

    // Switches theme and body shape live. Screens rebuild so their colors follow.
    public void SetAppearance(PhoneTheme theme, PhoneShape shape)
    {
        if (theme == Theme.Current && shape == PhoneShape.Current)
        {
            return;
        }
        Theme.Set(theme);
        PhoneShape.Set(shape);
        ApplyFrame();
        builtRevision = -1;
        Visible?.Rebuild();
        ShowTop();
    }

    // Lays out the case, bezels, cutout and hardware for the current shape and theme.
    void ApplyFrame()
    {
        PhoneShape shape = PhoneShape.Current;
        PhoneTheme theme = Theme.Current;
        appearanceVersion++;

        // Drop the last shape's hardware; the screen stays.
        for (int i = body.childCount - 1; i >= 0; i--)
        {
            if (body[i] != screen)
            {
                body.RemoveAt(i);
            }
        }
        Ui.Size(body, shape.Width, shape.Height);
        float bottomRadius = shape.BottomRadius >= 0 ? shape.BottomRadius : shape.Radius;
        Ui.Radius(body, shape.Radius, shape.Radius, bottomRadius, bottomRadius);
        body.style.paddingTop = shape.PadTop;
        body.style.paddingBottom = shape.PadBottom;
        body.style.paddingLeft = shape.PadSide;
        body.style.paddingRight = shape.PadSide;
        body.style.backgroundImage = Textures.Vertical(theme.CaseTop, theme.CaseBottom);
        Ui.Border(body, PhoneShape.CASE_BORDER, theme.CaseEdge);

        Ui.Radius(screen, shape.ScreenRadius);
        Ui.Border(screen, 0, Color.clear);
        screen.style.marginBottom = 0;
        screen.style.backgroundColor = theme.Screen;
        if (shape.ScreenHeight > 0)
        {
            screen.style.flexGrow = 0;
            screen.style.flexShrink = 0;
            screen.style.height = shape.ScreenHeight;
        }
        else
        {
            // Shrink back too: a screen left at flexShrink 0 by a flip phone grows to fit its
            // content, spills out of the case, and its scroll views never get to scroll.
            screen.style.flexGrow = 1;
            screen.style.flexShrink = 1;
            screen.style.height = StyleKeyword.Auto;
        }
        screen.style.minHeight = 0;
        content.style.minHeight = 0;

        statusBar.style.height = shape.StatusHeight;
        float statusPad = Mathf.Max(14, shape.ScreenRadius * 0.75f);
        statusBar.style.paddingLeft = statusPad + 2;
        statusBar.style.paddingRight = statusPad - 2;

        switch (shape.Cutout)
        {
            case Cutout.Island:
                cutout.style.display = DisplayStyle.Flex;
                cutout.style.top = 11;
                Ui.Size(cutout, 86, 25);
                Ui.Radius(cutout, 13);
                cutout.style.marginLeft = -43;
                break;
            case Cutout.Notch:
                cutout.style.display = DisplayStyle.Flex;
                cutout.style.top = 0;
                Ui.Size(cutout, 110, 24);
                Ui.Radius(cutout, 0, 0, 14, 14);
                cutout.style.marginLeft = -55;
                break;
            case Cutout.Punch:
                cutout.style.display = DisplayStyle.Flex;
                cutout.style.top = 10;
                Ui.Size(cutout, 13, 13);
                Ui.Radius(cutout, 6.5f);
                cutout.style.marginLeft = -6.5f;
                break;
            default:
                cutout.style.display = DisplayStyle.None;
                break;
        }
        ApplyOrientation();

        PhoneFrame frame = new PhoneFrame(body, screen, shape, theme);
        shape.Decorate?.Invoke(frame);
        hardwareKeys = frame.Keys;
        Ui.ApplyGaps(body);
        lastPose = "";
        barsState = -1;
    }

    // Turns the phone when the visible screen wants the other way round. Checked every frame, so an
    // app can offer both, and a call turns it back.
    void UpdateOrientation()
    {
        bool wanted = Visible != null && Visible.Landscape;
        if (wanted != landscape)
        {
            // The typing box is laid out for the old way round.
            CancelTyping();
            landscape = wanted;
            ApplyOrientation();
        }
    }

    // Animate turns the case a quarter to the left; this turns what is on the screen back. The cutout
    // stays with the case. On its side there is no status or home bar, so games get all the height.
    void ApplyOrientation()
    {
        PhoneShape shape = PhoneShape.Current;
        float inset = landscape ? shape.LandscapeInset : 0;
        face.style.position = Position.Absolute;
        face.style.left = 0;
        face.style.top = 0;
        face.style.width = landscape ? shape.InnerHeight : Length.Percent(100);
        face.style.height = landscape ? shape.ScreenWidth : Length.Percent(100);
        face.style.transformOrigin = new TransformOrigin(0, 0);
        face.style.rotate = new Rotate(new Angle(landscape ? 90 : 0, AngleUnit.Degree));
        face.style.translate = new Translate(landscape ? shape.ScreenWidth : 0, 0);
        content.style.paddingTop = landscape ? 0 : shape.StatusHeight;
        content.style.paddingLeft = inset;
        statusBar.style.display = landscape ? DisplayStyle.None : DisplayStyle.Flex;
        homeBar.style.display = shape.HomeBar && !landscape ? DisplayStyle.Flex : DisplayStyle.None;
        banner.style.top = landscape ? 8 : shape.StatusHeight + 6;
        banner.style.left = inset + 8;
    }

    // Presses a keypad key on phones that have one, for a moment.
    void PressKey(string key)
    {
        if (!hardwareKeys.TryGetValue(key, out VisualElement element))
        {
            return;
        }
        element.style.scale = new Scale(new Vector2(0.86f, 0.86f));
        element.style.opacity = 0.65f;
        element.schedule.Execute(() =>
        {
            element.style.scale = new Scale(Vector2.one);
            element.style.opacity = 1f;
        }).StartingIn(110);
    }

    public void Dispose()
    {
        EndTyping();
        ClearStack();
        overlay.RemoveFromHierarchy();
        if (instance == this)
        {
            instance = null;
        }
    }

    // ---- Public API for the runtime ----

    public void Open()
    {
        if (isOpen || phone.Jammer.Active)
        {
            return;
        }
        isOpen = true;
        toastUntil = -1;
        if (stack.Count == 0)
        {
            ResetToHome();
        }
        builtRevision = -1;
    }

    public void Close()
    {
        if (typing)
        {
            CancelTyping();
        }
        isOpen = false;
        openedForCall = false;
    }

    public void ShowCall()
    {
        CancelTyping();
        if (!isOpen)
        {
            openedForCall = true;
        }
        Open();
    }

    // The call screen went away. If the phone only came up for the call, put it back down.
    void OnCallGone()
    {
        if (openedForCall)
        {
            openedForCall = false;
            Close();
        }
    }

    // Banner inside the phone when it is up, toast above its spot when it is down.
    // force shows it even on Do Not Disturb or a jammed server.
    public void Notify(string title, string text, bool force = false)
    {
        if (!force && (phone.Config.doNotDisturb || phone.Jammer.Active))
        {
            return;
        }
        if (isOpen)
        {
            bannerTitle.text = title;
            bannerBody.text = text;
            bannerUntil = Time.unscaledTime + 3.5f;
            return;
        }
        toastTitle.text = title;
        toastBody.text = text;
        toastHint.text = phone.Jammer.Active ? "" : PhoneInput.KeyName(PhoneAction.Open) + " to open";
        toastUntil = Time.unscaledTime + 4f;
    }

    public bool IsChatVisible => isOpen && Top is ChatScreen && phone.Data.Call.Phase == CallPhase.None;

    public bool IsThreadVisible(string peer)
    {
        return isOpen && Top is ThreadScreen thread && thread.Peer == peer && phone.Data.Call.Phase == CallPhase.None;
    }

    public void Push(PhoneScreen next)
    {
        phone.Data.LastError = "";
        stack.Add(next);
        next.Rebuild();
        ShowTop();
    }

    public void Pop()
    {
        if (stack.Count > 1)
        {
            phone.Data.LastError = "";
            RemoveTop();
            Top.Rebuild();
            ShowTop();
        }
    }

    public void ReplaceTop(PhoneScreen next)
    {
        if (stack.Count > 0)
        {
            RemoveTop();
        }
        Push(next);
    }

    void RemoveTop()
    {
        PhoneScreen top = Top;
        stack.RemoveAt(stack.Count - 1);
        top.OnClosed();
    }

    void ClearStack()
    {
        while (stack.Count > 0)
        {
            RemoveTop();
        }
    }

    public bool IsTop(PhoneScreen candidate) => Top == candidate;

    // Takes screens out from anywhere in the stack, for an app that crashed or whose mod went away.
    public void RemoveScreens(Predicate<PhoneScreen> match)
    {
        List<PhoneScreen> gone = stack.FindAll(match);
        if (gone.Count == 0)
        {
            return;
        }
        bool wasTop = gone.Contains(Top);
        stack.RemoveAll(match);
        foreach (PhoneScreen old in gone)
        {
            old.OnClosed();
        }
        if (stack.Count == 0)
        {
            ResetToHome();
        }
        else if (wasTop)
        {
            EndTyping();
            Top.Rebuild();
            ShowTop();
        }
    }

    public void ResetToHome()
    {
        ClearStack();
        Push(phone.Data.HasNumber || !phone.Data.Connected ? new HomeScreen(phone) : new SetupScreen(phone, false));
    }

    PhoneScreen Top => stack.Count > 0 ? stack[stack.Count - 1] : null;

    PhoneScreen Visible => phone.Data.Call.Phase != CallPhase.None ? callScreen ??= new CallScreen(phone) : Top;

    void ShowTop()
    {
        PhoneScreen visible = Visible;
        if (visible == null)
        {
            return;
        }
        if (content.childCount != 1 || content[0] != visible.Root)
        {
            content.Clear();
            content.Add(visible.Root);
        }
        // Over the wallpaper the status bar uses the wallpaper's text color; video calls are
        // always dark; everything else sits on the theme's screen color.
        bool wallpaper = !visible.DarkBackground;
        Color color = visible.StatusBarColor ?? (visible is CallScreen ? Color.white : wallpaper ? Theme.Current.WallpaperText : Ui.Text);
        if (color != statusColor)
        {
            statusColor = color;
            barsState = -1;
        }
        statusTime.style.color = statusColor;
        homeBar.style.backgroundColor = new Color(statusColor.r, statusColor.g, statusColor.b, 0.55f);
        screen.style.backgroundColor = Theme.Current.Screen;
        if (visible is HomeScreen)
        {
            screen.style.backgroundImage = Theme.Current.Wallpaper();
        }
        else
        {
            screen.style.backgroundImage = StyleKeyword.None;
        }
    }

    // ---- Typing ----

    // The typing box draws its own text and reads characters straight from the keyboard.
    // A UI Toolkit TextField never gets keyboard focus here: the game only routes key events to
    // its panel while one of its own views has focus.
    // typingTo: the thread peer to show a "..." bubble to while the box is open.
    // inline: the screen has a field of its own. It rebuilds now and calls ShowTypingIn from Build.
    public void BeginTyping(string placeholder, Action<string> submit, string typingTo = null, bool inline = false)
    {
        CancelTyping();
        typeSubmit = submit;
        typeTo = typingTo;
        phone.SetTyping(typeTo, true);
        typeText.Clear();
        typePlaceholder = placeholder;
        typingInline = inline;
        if (!inline)
        {
            MakeTypeBox();
        }

        typing = true;
        typingStartedFrame = Time.frameCount;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            keyboard.onTextInput += OnTextInput;
            typingKeyboard = keyboard;
        }
        RefreshTypeLabel();
        if (inline)
        {
            Visible?.Rebuild();
        }
    }

    void MakeTypeBox()
    {
        typeBox = Ui.Abs(Ui.Box(), left: 10 + (landscape ? PhoneShape.Current.LandscapeInset : 0), right: 10, bottom: landscape ? 10 : 18);
        Ui.Radius(typeBox, 18);
        Ui.Padding(typeBox, 9, 12);
        typeBox.style.backgroundColor = Ui.SurfaceRaised;
        Ui.Border(typeBox, 1, Ui.Blue);

        typeLabel = Ui.Wrapped(Ui.Label("", 14, Ui.Text));
        // Typed text is shown as-is, never parsed as rich text tags.
        typeLabel.enableRichText = false;
        typeBox.Add(typeLabel);
        Label hint = Ui.Label("Enter to send  ·  Esc to cancel", 11, Ui.Muted);
        hint.style.marginTop = 4;
        typeBox.Add(hint);
        face.Add(typeBox);
    }

    // Whether the visible screen should draw its field as the one being typed in.
    public bool TypingInline => typing && typingInline;

    // From a screen's Build, while TypingInline: the label that shows the text.
    public void ShowTypingIn(Label label)
    {
        // Typed text is shown as-is, never parsed as rich text tags.
        label.enableRichText = false;
        typeLabel = label;
        RefreshTypeLabel();
    }

    void OnTextInput(char c)
    {
        // Control characters (Enter, Backspace, Escape, Tab) are handled as keys in TickTyping.
        if (!typing || char.IsControl(c) || Time.frameCount == typingStartedFrame)
        {
            return;
        }
        if (typeText.Length < 300)
        {
            typeText.Append(c);
            RefreshTypeLabel();
        }
    }

    void TickTyping()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || Time.frameCount == typingStartedFrame)
        {
            return;
        }
        if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
        {
            SubmitTyping();
            return;
        }
        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            CancelTyping();
            return;
        }
        if (keyboard.ctrlKey.isPressed && keyboard.vKey.wasPressedThisFrame)
        {
            Paste();
        }
        // Backspace deletes once, then repeats while held.
        if (keyboard.backspaceKey.wasPressedThisFrame)
        {
            DeleteChar(keyboard.ctrlKey.isPressed);
            backspaceRepeatAt = Time.unscaledTime + 0.45f;
        }
        else if (keyboard.backspaceKey.isPressed && Time.unscaledTime >= backspaceRepeatAt)
        {
            DeleteChar(false);
            backspaceRepeatAt = Time.unscaledTime + 0.04f;
        }
        // Blink the caret.
        bool caretOn = Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0;
        if (caretOn != typeCaretOn)
        {
            typeCaretOn = caretOn;
            RefreshTypeLabel();
        }
    }

    void Paste()
    {
        string clip = GUIUtility.systemCopyBuffer ?? "";
        foreach (char raw in clip)
        {
            if (typeText.Length >= 300)
            {
                break;
            }
            // Line breaks become spaces; other control characters are dropped.
            char c = raw == '\n' || raw == '\r' || raw == '\t' ? ' ' : raw;
            if (!char.IsControl(c))
            {
                typeText.Append(c);
            }
        }
        RefreshTypeLabel();
    }

    void DeleteChar(bool wholeWord)
    {
        if (typeText.Length == 0)
        {
            return;
        }
        if (!wholeWord)
        {
            typeText.Length--;
        }
        else
        {
            int end = typeText.Length;
            while (end > 0 && typeText[end - 1] == ' ')
            {
                end--;
            }
            while (end > 0 && typeText[end - 1] != ' ')
            {
                end--;
            }
            typeText.Length = end;
        }
        RefreshTypeLabel();
    }

    void RefreshTypeLabel()
    {
        if (typeLabel == null)
        {
            return;
        }
        string caret = typeCaretOn ? "|" : " ";
        if (typeText.Length == 0)
        {
            typeLabel.text = caret + typePlaceholder;
            typeLabel.style.color = Ui.Muted;
        }
        else
        {
            typeLabel.text = typeText + caret;
            typeLabel.style.color = Ui.Text;
        }
    }

    void SubmitTyping()
    {
        if (!typing)
        {
            return;
        }
        string text = typeText.ToString();
        Action<string> submit = typeSubmit;
        EndTyping();
        submit?.Invoke(text);
    }

    // Called from the pause patch: Escape cancels typing, or goes to the app, instead of opening the pause menu.
    public static bool ConsumeEscape()
    {
        if (instance == null)
        {
            return false;
        }
        if (instance.keyCapture != null)
        {
            instance.EndKeyCapture(Key.None);
            return true;
        }
        if (instance.keyCaptureEndedFrame == Time.frameCount)
        {
            return true;
        }
        // TickTyping may have already handled this Escape earlier in the frame.
        if (!instance.typing)
        {
            return instance.typingEndedFrame == Time.frameCount || instance.OfferEscape();
        }
        instance.CancelTyping();
        return true;
    }

    // Not while chat or the pause menu is up, or Escape could not close those.
    bool OfferEscape()
    {
        return isOpen && Visible != null && !KeyboardTakenElsewhere() && Visible.OnEscape();
    }

    // The next key pressed goes to done; Escape gives Key.None (cancelled).
    public void CaptureKey(Action<Key> done)
    {
        keyCapture = done;
        keyCaptureFrame = Time.frameCount;
    }

    void EndKeyCapture(Key key)
    {
        Action<Key> done = keyCapture;
        keyCapture = null;
        keyCaptureEndedFrame = Time.frameCount;
        done?.Invoke(key);
    }

    void TickKeyCapture(Keyboard keyboard)
    {
        if (Time.frameCount == keyCaptureFrame)
        {
            return;
        }
        foreach (KeyControl control in keyboard.allKeys)
        {
            if (control != null && control.wasPressedThisFrame)
            {
                EndKeyCapture(control.keyCode == Key.Escape ? Key.None : control.keyCode);
                return;
            }
        }
    }

    public void CancelTyping()
    {
        if (typing)
        {
            phone.Audio.Back();
        }
        EndTyping();
    }

    void EndTyping()
    {
        if (!typing)
        {
            return;
        }
        typing = false;
        typingEndedFrame = Time.frameCount;
        phone.SetTyping(typeTo, false);
        typeTo = null;
        if (typingKeyboard != null)
        {
            typingKeyboard.onTextInput -= OnTextInput;
            typingKeyboard = null;
        }
        typeBox?.RemoveFromHierarchy();
        typeBox = null;
        typeLabel = null;
        typeSubmit = null;
        typeText.Clear();
        if (typingInline)
        {
            typingInline = false;
            // Back to an ordinary field.
            Visible?.Rebuild();
        }
    }

    // ---- Per frame ----

    public void Tick()
    {
        if (!Attach())
        {
            return;
        }

        PhoneData data = phone.Data;
        bool callChanged = data.Call.Phase != builtCallPhase;
        bool rebuildDue = callChanged || Time.unscaledTime - lastRebuildAt >= 0.15f;
        if (data.Revision != builtRevision && isOpen && rebuildDue)
        {
            builtRevision = data.Revision;
            builtCallPhase = data.Call.Phase;
            lastRebuildAt = Time.unscaledTime;
            if (data.Call.Phase == CallPhase.None && callScreen != null)
            {
                callScreen = null;
                OnCallGone();
            }
            // First number assigned while on the setup screen: go home.
            if (Top is SetupScreen setup && !setup.IsChange && data.HasNumber)
            {
                ResetToHome();
            }
            else if (Top is HomeScreen && !data.HasNumber && data.Connected && data.AreaCodes.Count > 0)
            {
                ResetToHome();
            }
            if (Visible != null && Visible.FollowsPhoneData)
            {
                Visible.Rebuild();
            }
            ShowTop();
        }

        if (typing)
        {
            TickTyping();
        }
        HandleInput();
        Visible?.Tick();
        UpdateOrientation();
        string clock = Ui.Clock();
        if (clock != shownClock)
        {
            shownClock = clock;
            statusTime.text = clock;
        }
        DisplayStyle moon = phone.Config.doNotDisturb ? DisplayStyle.Flex : DisplayStyle.None;
        if (dndMoon.resolvedStyle.display != moon)
        {
            dndMoon.style.display = moon;
        }
        UpdateBars();
        Animate();
    }

    // Adds the overlay to the game's UI root, again if the game rebuilt its UI.
    bool Attach()
    {
        if (uiManager == null && Time.unscaledTime >= nextManagerSearch)
        {
            nextManagerSearch = Time.unscaledTime + 1f;
            uiManager = UnityEngine.Object.FindAnyObjectByType<UIManager>();
        }
        VisualElement root = uiManager != null ? uiManager.RootVisualElement : null;
        if (root == null)
        {
            return false;
        }
        if (overlay.parent != root)
        {
            overlay.RemoveFromHierarchy();
            root.Add(overlay);
            fontSource = null;
        }
        if (fontSource == null && Time.unscaledTime >= nextFontSearch)
        {
            nextFontSearch = Time.unscaledTime + 1f;
            CopyGameFont(root);
        }
        if (root.IndexOf(overlay) != root.childCount - 1)
        {
            overlay.BringToFront();
        }
        return true;
    }

    void CopyGameFont(VisualElement root)
    {
        TextElement withFont = root.Query<TextElement>().Where(t => t != null && t.panel != null && (t.resolvedStyle.unityFontDefinition.fontAsset != null || t.resolvedStyle.unityFontDefinition.font != null)).First();
        if (withFont != null)
        {
            PhoneFont.Apply(overlay, withFont.resolvedStyle.unityFontDefinition);
            fontSource = withFont.name ?? "found";
        }
    }

    void HandleInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || typing || Time.frameCount == typingEndedFrame)
        {
            return;
        }
        if (keyCapture != null)
        {
            // A call or closing the phone cancels, so Enter on a ringing call still answers.
            if (!isOpen || phone.Data.Call.Phase != CallPhase.None)
            {
                EndKeyCapture(Key.None);
            }
            else
            {
                TickKeyCapture(keyboard);
                return;
            }
        }
        if (Time.frameCount == keyCaptureEndedFrame)
        {
            return;
        }
        CallState call = phone.Data.Call;
        // Another UI (chat, pause menu, menus) owns the keyboard. Also skip the frame right after
        // it lets go: the Enter that sends a chat message closes chat before this runs, and must
        // not also press a button on the phone.
        bool otherUi = KeyboardTakenElsewhere();
        bool otherUiLastFrame = otherUiWasOpen;
        otherUiWasOpen = otherUi;
        if (otherUi || otherUiLastFrame)
        {
            // A ringing or live call still answers to Enter/Backspace over a menu screen (not chat),
            // or it could ring out over the pause menu with no way to answer.
            bool menuScreen = GlobalStateManager.UINavigation.Screen != UIScreen.None;
            if (otherUi && menuScreen && isOpen && Visible is CallScreen callView)
            {
                if (PhoneInput.Pressed(keyboard, PhoneAction.Select))
                {
                    callView.Activate();
                }
                else if (PhoneInput.Pressed(keyboard, PhoneAction.Back))
                {
                    callView.OnBack();
                }
            }
            return;
        }

        if (!isOpen)
        {
            if (PhoneInput.Pressed(keyboard, PhoneAction.Open) && phone.Jammer.Active)
            {
                Notify("No service", "This server jams phones", force: true);
            }
            else if (PhoneInput.Pressed(keyboard, PhoneAction.Open))
            {
                Open();
                phone.Audio.Tap();
            }
            else if (call.Phase == CallPhase.Incoming && PhoneInput.Pressed(keyboard, PhoneAction.Select))
            {
                Open();
                phone.AnswerCall();
            }
            return;
        }

        PhoneScreen visible = Visible;
        if (PhoneInput.Pressed(keyboard, PhoneAction.Up))
        {
            PressKey("up");
            visible?.Navigate(Nav.Up);
        }
        if (PhoneInput.Pressed(keyboard, PhoneAction.Down))
        {
            PressKey("down");
            visible?.Navigate(Nav.Down);
        }
        if (PhoneInput.Pressed(keyboard, PhoneAction.Left))
        {
            PressKey("left");
            visible?.Navigate(Nav.Left);
        }
        if (PhoneInput.Pressed(keyboard, PhoneAction.Right))
        {
            PressKey("right");
            visible?.Navigate(Nav.Right);
        }
        if (PhoneInput.Pressed(keyboard, PhoneAction.Select))
        {
            PressKey("ok");
            PressKey("enter");
            visible?.Activate();
        }
        if (PhoneInput.Pressed(keyboard, PhoneAction.Back))
        {
            PressKey("back");
            phone.Audio.Back();
            if (visible != null && visible.OnBack())
            {
                return;
            }
            if (visible is CallScreen)
            {
                return;
            }
            if (stack.Count > 1)
            {
                Pop();
            }
            else
            {
                Close();
            }
        }
    }

    // Keys the phone used this frame, so the game's own bindings on them can be ignored.
    public static bool UsedKeyThisFrame()
    {
        Keyboard keyboard = Keyboard.current;
        if (instance == null || keyboard == null)
        {
            return false;
        }
        if (instance.typing || instance.CapturesKeyboard || instance.keyCapture != null || instance.keyCaptureEndedFrame == Time.frameCount)
        {
            return true;
        }
        if (!instance.isOpen)
        {
            // Enter answers a ringing call even with the phone down.
            return instance.phone.Data.Call.Phase == CallPhase.Incoming && PhoneInput.Pressed(keyboard, PhoneAction.Select);
        }
        return PhoneInput.Pressed(keyboard, PhoneAction.Select)
            || PhoneInput.Pressed(keyboard, PhoneAction.Back)
            || PhoneInput.Pressed(keyboard, PhoneAction.Up)
            || PhoneInput.Pressed(keyboard, PhoneAction.Down)
            || PhoneInput.Pressed(keyboard, PhoneAction.Left)
            || PhoneInput.Pressed(keyboard, PhoneAction.Right);
    }

    int barsState = -1;
    string lastPose = "";

    // Only touch styles when something changed; setting them every frame forces a redraw.
    void UpdateBars()
    {
        bool connected = phone.Data.Connected;
        if (barsState == (connected ? 1 : 0))
        {
            return;
        }
        barsState = connected ? 1 : 0;
        for (int i = 0; i < statusBars.childCount; i++)
        {
            float alpha = connected ? 1f : i == 0 ? 1f : 0.3f;
            statusBars[i].style.backgroundColor = new Color(statusColor.r, statusColor.g, statusColor.b, alpha);
        }
    }

    void Animate()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        VisualElement root = overlay.parent;
        float rootHeight = root != null ? root.resolvedStyle.height : 0;
        if (float.IsNaN(rootHeight) || rootHeight <= 0)
        {
            rootHeight = 1080;
        }
        PhoneShape shape = PhoneShape.Current;
        float margin = 24;
        float scale = Mathf.Clamp(rootHeight * phone.Config.phoneScale / REFERENCE_HEIGHT, 0.4f, 2f);
        // Tall shapes still have to fit on screen, antenna and all.
        scale = Mathf.Min(scale, (rootHeight - margin * 2) / (shape.Height + shape.Above));

        // Slides up with a slight overshoot, drops away faster.
        openProgress = Mathf.MoveTowards(openProgress, isOpen ? 1f : 0f, dt / (isOpen ? 0.3f : 0.2f));
        // No turning while it is away: it comes up the right way round.
        turn = openProgress <= 0f ? (landscape ? 1f : 0f) : Mathf.MoveTowards(turn, landscape ? 1f : 0f, dt / 0.25f);
        float turned = Mathf.SmoothStep(0f, 1f, turn);
        float shown = isOpen ? EaseOutBack(openProgress) : openProgress * openProgress;
        float eased = 1f - shown;

        bool toastVisible = !isOpen && toastUntil > Time.unscaledTime;
        toastSlide = Mathf.MoveTowards(toastSlide, toastVisible ? 0f : 1f, dt * 5f);

        bool anything = openProgress > 0f || toastSlide < 1f;
        if (!anything && !isOpen && lastPose == "hidden")
        {
            return;
        }
        // Nothing moved since last frame: leave every style alone.
        bool bannerMoving = bannerSlide < 1f || (isOpen && bannerUntil > Time.unscaledTime);
        string pose = $"{anything}|{openProgress:0.0000}|{turn:0.0000}|{toastSlide:0.0000}|{scale:0.0000}|{phone.Config.leftSide}|{bannerMoving}|{appearanceVersion}";
        if (pose == lastPose && !bannerMoving)
        {
            return;
        }
        lastPose = anything ? pose : "hidden";
        overlay.style.display = anything ? DisplayStyle.Flex : DisplayStyle.None;
        if (!anything)
        {
            return;
        }

        body.style.display = openProgress > 0f ? DisplayStyle.Flex : DisplayStyle.None;
        body.style.transformOrigin = new TransformOrigin(Length.Percent(phone.Config.leftSide ? 0 : 100), Length.Percent(100));
        body.style.scale = new Scale(new Vector2(scale, scale));
        body.style.bottom = margin;
        if (phone.Config.leftSide)
        {
            body.style.left = margin;
            body.style.right = StyleKeyword.Auto;
        }
        else
        {
            body.style.right = margin;
            body.style.left = StyleKeyword.Auto;
        }
        // The case turns around its bottom corner, which swings it off its spot: down on the right
        // side, off to the left on the left side. Put it back as it turns.
        body.style.rotate = new Rotate(new Angle(-90f * turned, AngleUnit.Degree));
        float x = phone.Config.leftSide ? (shape.Height + shape.Above) * scale * turned : 0;
        float y = phone.Config.leftSide ? 0 : -shape.Width * scale * turned;
        float tall = Mathf.Lerp(shape.Height + shape.Above, shape.Width, turned);
        body.style.translate = new Translate(x, y + (tall + 40) * scale * eased);

        toast.style.display = toastSlide < 1f ? DisplayStyle.Flex : DisplayStyle.None;
        toast.style.transformOrigin = body.style.transformOrigin;
        toast.style.scale = new Scale(new Vector2(scale, scale));
        if (phone.Config.leftSide)
        {
            toast.style.left = margin;
            toast.style.right = StyleKeyword.Auto;
        }
        else
        {
            toast.style.right = margin;
            toast.style.left = StyleKeyword.Auto;
        }
        float t = toastSlide * toastSlide;
        toast.style.translate = new Translate(0, 140 * scale * t);
        toast.style.opacity = 1f - t;

        bool bannerVisible = isOpen && bannerUntil > Time.unscaledTime;
        bannerSlide = Mathf.MoveTowards(bannerSlide, bannerVisible ? 0f : 1f, dt * 6f);
        banner.style.display = bannerSlide < 1f ? DisplayStyle.Flex : DisplayStyle.None;
        float b = bannerSlide * bannerSlide;
        banner.style.translate = new Translate(0, -90 * b);
        banner.style.opacity = 1f - b;
    }

    // Whether another UI owns the keyboard right now. In game that is any UI that shows the
    // mouse (chat, pause menu). In the main menu the mouse is always shown, so there the phone
    // only steps aside while a text box (server search, chat) has focus.
    bool KeyboardTakenElsewhere()
    {
        if (TextFieldFocused())
        {
            return true;
        }
        if (GlobalStateManager.UIPhase == UIPhase.LockerRoom)
        {
            return false;
        }
        return GlobalStateManager.UIState.IsMouseRequired;
    }

    bool TextFieldFocused()
    {
        if (!(overlay.panel?.focusController?.focusedElement is VisualElement focused))
        {
            return false;
        }
        // Any text input counts, numeric settings fields (FloatField, IntegerField) included.
        for (VisualElement element = focused; element != null; element = element.parent)
        {
            if (element.ClassListContains(TextInputBaseField<string>.ussClassName))
            {
                return true;
            }
        }
        return false;
    }

    static float EaseOutBack(float x)
    {
        const float c1 = 1.2f;
        const float c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3) + c1 * Mathf.Pow(x - 1f, 2);
    }
}
