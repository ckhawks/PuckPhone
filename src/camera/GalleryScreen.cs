using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// The photos grid. Thumbnails load a few at a time near the selection and stay cached in
// PhotoStore; Enter opens a photo full screen.
public class GalleryScreen : PhoneScreen
{
    // Thumbnails this many cells either side of the selection are requested.
    const int LOAD_AHEAD = 12;

    static readonly Color Yellow = new Color(1f, 0.84f, 0.04f, 1f);

    readonly List<(string path, VisualElement image)> cells = new List<(string, VisualElement)>();
    int shownRevision;

    public GalleryScreen(PhoneRuntime phone) : base(phone)
    {
        Columns = 3;
        PhotoStore.Refresh();
    }

    protected override void Build()
    {
        cells.Clear();
        IReadOnlyList<string> photos = PhotoStore.Photos;
        shownRevision = PhotoStore.Revision;

        VisualElement header = Header("Photos");
        Label count = Ui.Label(photos.Count == 1 ? "1 photo" : $"{photos.Count} photos", 12, Ui.Muted);
        header.Add(count);
        // Where the files are, so they can be found outside the game.
        Label path = Ui.Wrapped(Ui.Label(PhotoStore.Folder, 9, new Color(1, 1, 1, 0.35f)));
        path.style.marginTop = 2;
        header.Add(path);

        List();
        Scroll.contentContainer.style.flexDirection = FlexDirection.Row;
        Scroll.contentContainer.style.flexWrap = Wrap.Wrap;
        Scroll.contentContainer.style.paddingLeft = 4;
        Scroll.contentContainer.style.paddingRight = 4;
        if (photos.Count == 0)
        {
            Empty("No photos yet. Take one with the Camera.");
            return;
        }
        foreach (string file in photos)
        {
            VisualElement cell = Ui.Box();
            cell.style.width = Length.Percent(33.33f);
            cell.style.height = 118;
            Ui.Padding(cell, 1.5f, 1.5f);
            VisualElement image = Ui.Box();
            image.style.flexGrow = 1;
            Ui.Radius(image, 4);
            image.style.backgroundColor = Ui.Surface;
            image.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            Ui.Border(image, 2.5f, new Color(1, 1, 1, 0));
            cell.Add(image);
            Scroll.Add(cell);
            cells.Add((file, image));
            string open = file;
            AddItem(cell, () => View.Push(new PhotoViewScreen(Phone, open)), (element, on) =>
            {
                Ui.Border(image, 2.5f, on ? Yellow : new Color(1, 1, 1, 0));
            }, file);
            ShowThumb(file, image);
        }
    }

    static void ShowThumb(string file, VisualElement image)
    {
        if (PhotoStore.HasThumb(file))
        {
            Texture2D texture = PhotoStore.Thumb(file);
            if (texture != null)
            {
                image.style.backgroundImage = new StyleBackground(texture);
            }
            image.userData = true;
        }
    }

    public override void Tick()
    {
        PhotoStore.Tick();
        if (PhotoStore.Revision != shownRevision)
        {
            Rebuild();
            return;
        }
        int from = Mathf.Max(0, SelectedIndex - LOAD_AHEAD);
        int to = Mathf.Min(cells.Count - 1, SelectedIndex + LOAD_AHEAD);
        for (int i = from; i <= to; i++)
        {
            (string file, VisualElement image) = cells[i];
            if (image.userData is bool)
            {
                continue;
            }
            // Queues the load; PhotoStore.Tick loads one per frame.
            PhotoStore.Thumb(file);
            ShowThumb(file, image);
        }
    }
}

// One photo full screen. Left/Right browse, Enter asks to delete.
public class PhotoViewScreen : PhoneScreen
{
    // At most one full-size photo is in memory, whichever viewer loaded it.
    static Texture2D shown;
    static string shownPath;

    public static void Reset()
    {
        Release();
    }

    string path;
    bool confirming;

    public PhotoViewScreen(PhoneRuntime phone, string path) : base(phone)
    {
        this.path = path;
    }

    protected override void Build()
    {
        Root.style.marginTop = -40;
        Root.style.backgroundColor = Color.black;
        IReadOnlyList<string> photos = PhotoStore.Photos;
        int index = IndexOf(path);

        Texture2D texture = Load(path);
        VisualElement image = Ui.Abs(Ui.Box(), top: 72, left: 0, right: 0, bottom: 84);
        image.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        if (texture != null)
        {
            image.style.backgroundImage = new StyleBackground(texture);
        }
        else
        {
            Label missing = Ui.Abs(Ui.Label("Could not open this photo.", 12, Ui.Muted), top: 200, left: 0, right: 0);
            missing.style.unityTextAlign = TextAnchor.MiddleCenter;
            image.Add(missing);
        }
        Root.Add(image);

        VisualElement top = Ui.Abs(Ui.Box(), top: 42, left: 0, right: 0);
        top.style.alignItems = Align.Center;
        Label title = Ui.Label(Taken(path), 12, Color.white, FontStyle.Bold);
        top.Add(title);
        Label position = Ui.Label(index >= 0 ? $"{index + 1} of {photos.Count}" : "", 10, Ui.Muted);
        top.Add(position);
        Root.Add(top);

        VisualElement bottom = Ui.Abs(Ui.Box(), bottom: 26, left: 0, right: 0);
        bottom.style.alignItems = Align.Center;
        bottom.Add(Ui.Label(Path.GetFileName(path), 10, new Color(1, 1, 1, 0.45f)));
        Label hint = Ui.Label("Left/Right browse   Enter delete", 10, Ui.Muted);
        hint.style.marginTop = 4;
        bottom.Add(hint);
        Root.Add(bottom);

        if (confirming)
        {
            Root.Add(ConfirmSheet());
        }
    }

    VisualElement ConfirmSheet()
    {
        VisualElement shade = Ui.Abs(Ui.Box(), top: 0, left: 0, right: 0, bottom: 0);
        shade.style.backgroundColor = new Color(0, 0, 0, 0.55f);
        shade.style.justifyContent = Justify.FlexEnd;
        VisualElement sheet = Ui.Box();
        sheet.style.marginLeft = 10;
        sheet.style.marginRight = 10;
        sheet.style.marginBottom = 30;
        Ui.Radius(sheet, 16);
        Ui.Padding(sheet, 14, 16);
        sheet.style.backgroundColor = Ui.SurfaceRaised;
        sheet.style.alignItems = Align.Center;
        sheet.Add(Ui.Label("Delete this photo?", 14, Color.white, FontStyle.Bold));
        Label note = Ui.Label("It is removed from your computer.", 11, Ui.Muted);
        note.style.marginTop = 4;
        sheet.Add(note);
        VisualElement delete = Ui.Box();
        delete.style.marginTop = 12;
        delete.style.alignSelf = Align.Stretch;
        delete.style.alignItems = Align.Center;
        Ui.Padding(delete, 9, 0);
        Ui.Radius(delete, 10);
        delete.style.backgroundColor = Ui.Red;
        delete.Add(Ui.Label(PhoneInput.KeyName(PhoneAction.Select) + "  Delete", 13, Color.white, FontStyle.Bold));
        sheet.Add(delete);
        Label cancel = Ui.Label(PhoneInput.KeyName(PhoneAction.Back) + "  Cancel", 12, Ui.Muted);
        cancel.style.marginTop = 8;
        sheet.Add(cancel);
        shade.Add(sheet);
        Ui.PopIn(sheet, false);
        return shade;
    }

    public override void Navigate(Nav direction)
    {
        if (confirming || (direction != Nav.Left && direction != Nav.Right))
        {
            return;
        }
        // Newest first, so Right goes back in time like swiping left in a phone gallery.
        int index = IndexOf(path);
        int next = index + (direction == Nav.Right ? 1 : -1);
        IReadOnlyList<string> photos = PhotoStore.Photos;
        if (index < 0 || next < 0 || next >= photos.Count)
        {
            return;
        }
        path = photos[next];
        Phone.Audio.Tap();
        Rebuild();
    }

    public override void Activate()
    {
        Phone.Audio.Tap();
        if (!confirming)
        {
            confirming = true;
            Rebuild();
            return;
        }
        confirming = false;
        int index = IndexOf(path);
        Release();
        if (!PhotoStore.Delete(path))
        {
            View.Notify("Photos", "Could not delete that photo.");
            Rebuild();
            return;
        }
        IReadOnlyList<string> photos = PhotoStore.Photos;
        if (photos.Count == 0)
        {
            View.Pop();
            return;
        }
        path = photos[Mathf.Clamp(index, 0, photos.Count - 1)];
        Rebuild();
    }

    public override bool OnBack()
    {
        if (confirming)
        {
            confirming = false;
            Rebuild();
            return true;
        }
        Release();
        return false;
    }

    static int IndexOf(string file)
    {
        IReadOnlyList<string> photos = PhotoStore.Photos;
        for (int i = 0; i < photos.Count; i++)
        {
            if (photos[i] == file)
            {
                return i;
            }
        }
        return -1;
    }

    static Texture2D Load(string file)
    {
        if (shownPath == file && shown != null)
        {
            return shown;
        }
        Release();
        shown = PhotoStore.LoadFull(file);
        shownPath = file;
        return shown;
    }

    static void Release()
    {
        if (shown != null)
        {
            UnityEngine.Object.Destroy(shown);
        }
        shown = null;
        shownPath = null;
    }

    // "Today 14:32" style from the timestamped name, falling back to the file time.
    static string Taken(string file)
    {
        DateTime when;
        string name = Path.GetFileNameWithoutExtension(file);
        if (!(name.StartsWith("IMG_") && DateTime.TryParseExact(name.Substring(4), "yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out when)))
        {
            try
            {
                when = File.GetLastWriteTime(file);
            }
            catch
            {
                return "";
            }
        }
        string day = when.Date == DateTime.Today ? "Today" : when.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : when.ToString("MMM d, yyyy");
        return $"{day}  {when:HH:mm}";
    }
}
