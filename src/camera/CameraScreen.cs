using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace PuckPhone;

// The Camera app: a live viewfinder from the same camera rig as FaceTime video, zoom, a
// shutter that saves to the photos folder, and the last photo in the corner.
// Left/Right move along the bottom: the photos thumbnail, the camera modes, the filter
// button. Up/Down zoom (hold for a smooth zoom). Enter takes the picture.
public class CameraScreen : PhoneScreen
{
    // Viewfinder size in points; the preview texture is a bit under this to keep it cheap.
    const float VIEW_WIDTH = 282;
    const float VIEW_HEIGHT = 376;
    const int PREVIEW_WIDTH = 270;
    const int PREVIEW_HEIGHT = 360;
    const float PREVIEW_FPS = 15f;
    const float TAP_ZOOM = 1.25f;
    const float HOLD_ZOOM_PER_SECOND = 1.7f;

    static readonly Color Yellow = new Color(1f, 0.84f, 0.04f, 1f);
    static readonly string[] ModeNames =
    {
        "SELFIE",
        "FORWARD",
        "STICK",
    };

    // Kept for the session, so the app reopens the way it was left.
    static PhoneCameraMode mode = PhoneCameraMode.Forward;
    static float zoomTarget = 1f;
    static PhotoFilter filter = PhotoFilter.None;
    // Only one viewfinder exists at a time, whichever screen made it.
    static VideoCapture activePreview;

    // Its camera and render texture live on their own GameObject.
    public static void Reset()
    {
        activePreview?.Dispose();
        activePreview = null;
    }

    // Bottom row focus: 0 photos, then one per offered mode, then filters.
    const int FOCUS_PHOTOS = 0;
    static readonly int FOCUS_FILTER = 1 + VideoCapture.Offered.Length;
    int focus = 1 + Math.Max(0, Array.IndexOf(VideoCapture.Offered, mode));

    VideoCapture capture;
    float zoom = zoomTarget;
    int holdDirection;
    float holdStartedAt;
    float flashAt = -10f;
    float shutterAt = -10f;
    int shownRevision = -1;
    string shownZoom;
    bool shownUnavailable;

    VisualElement preview;
    VisualElement flash;
    VisualElement shutterInner;
    VisualElement shutter;
    VisualElement thumb;
    VisualElement filterButton;
    Label filterChip;
    Label savingLabel;
    Label hint;
    Label unavailable;
    readonly Label[] modeLabels = new Label[VideoCapture.Offered.Length];
    readonly VisualElement[] zoomStops = new VisualElement[3];
    readonly Label[] zoomLabels = new Label[3];

    public CameraScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        // Full bleed: black behind the status bar too.
        Root.style.marginTop = -40;
        Root.style.backgroundColor = Color.black;

        filterChip = Ui.Abs(Ui.Label("", 10, Color.black, FontStyle.Bold), top: 46, left: 14);
        Ui.Padding(filterChip, 3, 8);
        Ui.Radius(filterChip, 9);
        filterChip.style.letterSpacing = 1;
        Root.Add(filterChip);

        savingLabel = Ui.Abs(Ui.Label("Saving", 10, Ui.Muted, FontStyle.Bold), top: 49, right: 16);
        savingLabel.style.display = DisplayStyle.None;
        Root.Add(savingLabel);

        VisualElement view = Ui.Abs(Ui.Box(), top: 72, left: 0);
        Ui.Size(view, VIEW_WIDTH, VIEW_HEIGHT);
        view.style.overflow = Overflow.Hidden;
        view.style.backgroundColor = new Color(0.05f, 0.05f, 0.06f, 1f);
        Root.Add(view);

        preview = Ui.Abs(Ui.Box(), top: 0, left: 0, right: 0, bottom: 0);
        preview.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        view.Add(preview);
        AttachPreview();

        // Rule-of-thirds grid, faint like the real thing.
        for (int i = 1; i <= 2; i++)
        {
            VisualElement vertical = Ui.Abs(Ui.Box(), top: 0, bottom: 0, left: VIEW_WIDTH * i / 3f);
            vertical.style.width = 0.75f;
            vertical.style.backgroundColor = new Color(1, 1, 1, 0.16f);
            view.Add(vertical);
            VisualElement horizontal = Ui.Abs(Ui.Box(), left: 0, right: 0, top: VIEW_HEIGHT * i / 3f);
            horizontal.style.height = 0.75f;
            horizontal.style.backgroundColor = new Color(1, 1, 1, 0.16f);
            view.Add(horizontal);
        }

        unavailable = Ui.Wrapped(Ui.Abs(Ui.Label("Camera unavailable here.", 12, Ui.Muted), top: 170, left: 30, right: 30));
        unavailable.style.unityTextAlign = TextAnchor.MiddleCenter;
        unavailable.style.display = DisplayStyle.None;
        view.Add(unavailable);

        view.Add(ZoomPill());

        flash = Ui.Abs(Ui.Box(), top: 0, left: 0, right: 0, bottom: 0);
        flash.style.backgroundColor = Color.white;
        flash.style.opacity = 0;
        view.Add(flash);

        VisualElement modes = Ui.Abs(Ui.Row(18), top: 458, left: 0, right: 0);
        modes.style.justifyContent = Justify.Center;
        for (int i = 0; i < ModeNames.Length; i++)
        {
            modeLabels[i] = Ui.Label(ModeNames[i], 11, Color.white, FontStyle.Bold);
            modeLabels[i].style.letterSpacing = 1;
            modes.Add(modeLabels[i]);
        }
        Root.Add(modes);

        VisualElement controls = Ui.Abs(Ui.Row(), top: 486, left: 0, right: 0);
        controls.style.height = 72;
        controls.style.justifyContent = Justify.SpaceBetween;
        controls.style.paddingLeft = 26;
        controls.style.paddingRight = 26;
        Root.Add(controls);

        thumb = Ui.Box();
        Ui.Size(thumb, 46, 46);
        Ui.Radius(thumb, 9);
        thumb.style.backgroundColor = new Color(0.16f, 0.16f, 0.18f, 1f);
        thumb.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        controls.Add(thumb);

        shutter = Ui.Box();
        Ui.Size(shutter, 70, 70);
        Ui.Radius(shutter, 35);
        Ui.Border(shutter, 4, Color.white);
        shutter.style.alignItems = Align.Center;
        shutter.style.justifyContent = Justify.Center;
        shutterInner = Ui.Box();
        Ui.Size(shutterInner, 54, 54);
        Ui.Radius(shutterInner, 27);
        shutterInner.style.backgroundColor = Color.white;
        shutter.Add(shutterInner);
        controls.Add(shutter);

        filterButton = Ui.Box();
        Ui.Size(filterButton, 46, 46);
        Ui.Radius(filterButton, 23);
        filterButton.style.backgroundColor = new Color(1, 1, 1, 0.14f);
        filterButton.style.alignItems = Align.Center;
        filterButton.style.justifyContent = Justify.Center;
        filterButton.Add(FilterGlyph(24));
        controls.Add(filterButton);

        hint = Ui.Abs(Ui.Label("", 10, Ui.Muted), top: 566, left: 0, right: 0);
        hint.style.unityTextAlign = TextAnchor.MiddleCenter;
        Root.Add(hint);

        shownRevision = -1;
        shownZoom = null;
        ShowFocus();
        ShowFilter();
    }

    VisualElement ZoomPill()
    {
        VisualElement pill = Ui.Abs(Ui.Row(4), bottom: 12, left: 0, right: 0);
        pill.style.justifyContent = Justify.Center;
        VisualElement back = Ui.Row(4);
        Ui.Padding(back, 3, 4);
        Ui.Radius(back, 20);
        back.style.backgroundColor = new Color(0, 0, 0, 0.35f);
        for (int i = 0; i < 3; i++)
        {
            VisualElement stop = Ui.Box();
            stop.style.alignItems = Align.Center;
            stop.style.justifyContent = Justify.Center;
            stop.style.backgroundColor = new Color(0.1f, 0.1f, 0.12f, 0.75f);
            zoomLabels[i] = Ui.Label("", 10, Color.white, FontStyle.Bold);
            stop.Add(zoomLabels[i]);
            zoomStops[i] = stop;
            back.Add(stop);
        }
        pill.Add(back);
        return pill;
    }

    // Three overlapping rings, the usual filters icon.
    static VisualElement FilterGlyph(float size)
    {
        VisualElement element = Ui.Box();
        Ui.Size(element, size, size);
        element.generateVisualContent += context =>
        {
            Painter2D p = context.painter2D;
            float s = size / 24f;
            p.strokeColor = Color.white;
            p.lineWidth = 1.6f * s;
            Vector2[] centers =
            {
                new Vector2(12, 8.5f),
                new Vector2(8.2f, 15f),
                new Vector2(15.8f, 15f),
            };
            foreach (Vector2 c in centers)
            {
                p.BeginPath();
                p.Arc(c * s, 5.2f * s, Angle.Degrees(0), Angle.Degrees(360));
                p.Stroke();
            }
        };
        return element;
    }

    // ---- Input ----

    public override void Navigate(Nav direction)
    {
        switch (direction)
        {
            case Nav.Left:
            case Nav.Right:
                int next = Mathf.Clamp(focus + (direction == Nav.Right ? 1 : -1), FOCUS_PHOTOS, FOCUS_FILTER);
                if (next == focus)
                {
                    return;
                }
                focus = next;
                if (focus >= 1 && focus < FOCUS_FILTER)
                {
                    mode = VideoCapture.Offered[focus - 1];
                }
                Phone.Audio.Tap();
                ShowFocus();
                break;
            case Nav.Up:
            case Nav.Down:
                int sign = direction == Nav.Up ? 1 : -1;
                zoomTarget = Snap(PhotoMath.ClampZoom(zoomTarget * Mathf.Pow(TAP_ZOOM, sign)));
                holdDirection = sign;
                holdStartedAt = Time.unscaledTime;
                break;
        }
    }

    // Taps land on the pill's stops when they pass close by.
    static float Snap(float zoom)
    {
        foreach (float stop in new[] { 0.5f, 1f, 2f })
        {
            if (Mathf.Abs(zoom - stop) < stop * 0.1f)
            {
                return stop;
            }
        }
        return zoom;
    }

    public override void Activate()
    {
        if (focus == FOCUS_PHOTOS)
        {
            Phone.Audio.Tap();
            View.Push(new GalleryScreen(Phone));
            return;
        }
        if (focus == FOCUS_FILTER)
        {
            Phone.Audio.Tap();
            filter = (PhotoFilter)(((int)filter + 1) % Enum.GetValues(typeof(PhotoFilter)).Length);
            ShowFilter();
            return;
        }
        TakePhoto();
    }

    public override bool OnBack()
    {
        StopPreview();
        PhotoStore.ReleaseThumbs();
        return false;
    }

    void TakePhoto()
    {
        if (capture == null)
        {
            return;
        }
        capture.Mode = mode;
        capture.Zoom = zoom;
        byte[] pixels;
        try
        {
            pixels = capture.CapturePhoto(PhotoStore.PHOTO_WIDTH, PhotoStore.PHOTO_HEIGHT);
        }
        catch (Exception e)
        {
            Plugin.LogError($"Photo capture failed: {e.Message}");
            pixels = null;
        }
        if (pixels == null)
        {
            View.Notify("Camera", "Could not take a photo here.");
            return;
        }
        PhotoStore.Save(pixels, PhotoStore.PHOTO_WIDTH, PhotoStore.PHOTO_HEIGHT, filter);
        Phone.Audio.ShutterClick();
        flashAt = Time.unscaledTime;
        shutterAt = Time.unscaledTime;
    }

    // ---- Per frame ----

    public override void Tick()
    {
        PhotoStore.Tick();
        if (!PhoneView.IsOpenNow || Root.panel == null)
        {
            StopPreview();
            return;
        }
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        TickZoom(dt);

        if (capture == null)
        {
            StartPreview();
        }
        if (capture != null)
        {
            capture.Mode = mode;
            capture.Zoom = zoom;
            watchdog.LastUsed = Time.unscaledTime;
            if (capture.PreviewTick(PREVIEW_FPS))
            {
                // Same texture, new pixels: the panel has to be told to redraw it.
                preview.MarkDirtyRepaint();
            }
        }
        bool failed = capture == null || capture.Failed;
        if (failed != shownUnavailable)
        {
            shownUnavailable = failed;
            unavailable.style.display = failed ? DisplayStyle.Flex : DisplayStyle.None;
        }

        string label = PhotoMath.ZoomLabel(zoom);
        if (label != shownZoom)
        {
            shownZoom = label;
            ShowZoom();
        }

        // Only touch styles while animating; setting them every frame forces a redraw.
        float sinceFlash = Time.unscaledTime - flashAt;
        if (sinceFlash < 0.4f)
        {
            flash.style.opacity = sinceFlash < 0.3f ? 1f - sinceFlash / 0.3f : 0f;
        }
        float sinceShutter = Time.unscaledTime - shutterAt;
        if (sinceShutter < 0.25f)
        {
            float press = sinceShutter < 0.16f ? 0.86f + 0.14f * (sinceShutter / 0.16f) : 1f;
            shutterInner.style.scale = new Scale(new Vector2(press, press));
        }

        DisplayStyle saving = PhotoStore.Saving ? DisplayStyle.Flex : DisplayStyle.None;
        if (savingLabel.resolvedStyle.display != saving)
        {
            savingLabel.style.display = saving;
        }
        string latest = PhotoStore.Latest;
        if (PhotoStore.Revision != shownRevision || (latest != null && !PhotoStore.HasThumb(latest)))
        {
            ShowLatest();
        }
    }

    void TickZoom(float dt)
    {
        if (holdDirection != 0)
        {
            Keyboard keyboard = Keyboard.current;
            bool held = keyboard != null && PhoneInput.Held(keyboard, holdDirection > 0 ? PhoneAction.Up : PhoneAction.Down);
            if (!held)
            {
                holdDirection = 0;
            }
            else if (Time.unscaledTime - holdStartedAt > 0.25f)
            {
                zoomTarget = PhotoMath.ClampZoom(zoomTarget * Mathf.Exp(holdDirection * HOLD_ZOOM_PER_SECOND * dt));
            }
        }
        // Ease in log space so each doubling takes the same time.
        float k = 1f - Mathf.Exp(-12f * dt);
        zoom = Mathf.Exp(Mathf.Lerp(Mathf.Log(zoom), Mathf.Log(zoomTarget), k));
        if (Mathf.Abs(zoom - zoomTarget) < 0.002f)
        {
            zoom = zoomTarget;
        }
    }

    // ---- Preview lifetime ----

    PreviewWatchdog watchdog;

    void StartPreview()
    {
        if (activePreview != null)
        {
            activePreview.Dispose();
            activePreview = null;
        }
        capture = new VideoCapture(Phone.Config, PREVIEW_WIDTH, PREVIEW_HEIGHT, "PuckPhoneCameraApp");
        capture.Mode = mode;
        activePreview = capture;
        // Leaving the screen any other way than Backspace (a call, a reset) stops ticking it;
        // the watchdog then frees the camera and its texture.
        watchdog = capture.GameObject.AddComponent<PreviewWatchdog>();
        watchdog.LastUsed = Time.unscaledTime;
        watchdog.Expire = StopPreview;
        AttachPreview();
    }

    void StopPreview()
    {
        if (capture == null)
        {
            return;
        }
        if (activePreview == capture)
        {
            activePreview = null;
        }
        capture.Dispose();
        capture = null;
        watchdog = null;
        if (preview != null)
        {
            preview.style.backgroundImage = StyleKeyword.None;
        }
    }

    void AttachPreview()
    {
        if (preview == null)
        {
            return;
        }
        preview.style.backgroundImage = capture != null
            ? new StyleBackground(Background.FromRenderTexture(capture.Preview))
            : (StyleBackground)StyleKeyword.None;
    }

    // ---- Display ----

    void ShowFocus()
    {
        for (int i = 0; i < modeLabels.Length; i++)
        {
            modeLabels[i].style.color = VideoCapture.Offered[i] == mode ? Yellow : new Color(1, 1, 1, focus == i + 1 ? 1f : 0.75f);
        }
        bool onMode = focus >= 1 && focus <= 4;
        shutter.style.opacity = onMode ? 1f : 0.45f;
        Ui.Border(thumb, focus == FOCUS_PHOTOS ? 2.5f : 1.5f, focus == FOCUS_PHOTOS ? Yellow : new Color(1, 1, 1, 0.5f));
        Ui.Border(filterButton, 2.5f, focus == FOCUS_FILTER ? Yellow : new Color(1, 1, 1, 0));
        filterButton.style.scale = new Scale(focus == FOCUS_FILTER ? new Vector2(1.08f, 1.08f) : Vector2.one);
        thumb.style.scale = new Scale(focus == FOCUS_PHOTOS ? new Vector2(1.08f, 1.08f) : Vector2.one);
        hint.text = focus == FOCUS_PHOTOS
            ? "Enter open Photos   Right back to camera"
            : focus == FOCUS_FILTER
                ? "Enter change filter   Left back to camera"
                : "Enter shoot   Up/Down zoom   Left/Right mode";
    }

    void ShowFilter()
    {
        bool on = filter != PhotoFilter.None;
        filterChip.text = PhotoMath.FilterName(filter).ToUpperInvariant();
        filterChip.style.color = on ? Color.black : Color.white;
        filterChip.style.backgroundColor = on ? Yellow : new Color(1, 1, 1, 0.14f);
    }

    void ShowZoom()
    {
        // The stop nearest the current zoom shows the exact value, in yellow and a bit larger.
        int active = zoom < 0.95f ? 0 : zoom < 1.95f ? 1 : 2;
        string[] rest =
        {
            ".5",
            "1",
            "2",
        };
        for (int i = 0; i < 3; i++)
        {
            bool on = i == active;
            float size = on ? 34 : 26;
            Ui.Size(zoomStops[i], size, size);
            Ui.Radius(zoomStops[i], size / 2f);
            zoomLabels[i].text = on ? shownZoom : rest[i];
            zoomLabels[i].style.color = on ? Yellow : Color.white;
            zoomLabels[i].style.fontSize = on ? 11 : 10;
        }
    }

    void ShowLatest()
    {
        shownRevision = PhotoStore.Revision;
        Texture2D latest = PhotoStore.Thumb(PhotoStore.Latest);
        thumb.style.backgroundImage = latest != null ? new StyleBackground(latest) : (StyleBackground)StyleKeyword.None;
    }
}

// Lives on the preview camera's GameObject and frees it once the Camera screen stops using it.
public class PreviewWatchdog : MonoBehaviour
{
    public float LastUsed;
    public Action Expire;

    void Update()
    {
        if (Time.unscaledTime - LastUsed > 0.75f)
        {
            Action expire = Expire;
            Expire = null;
            expire?.Invoke();
        }
    }
}
