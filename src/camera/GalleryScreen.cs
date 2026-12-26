using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// The photos grid. Thumbnails load a few at a time near the selection and stay cached in
// PhotoStore; Enter opens a photo full screen. With `pick` it chooses a photo instead, and the
// first cell opens the Camera to take a new one.
public class GalleryScreen : PhoneScreen
{
    // Thumbnails this many cells either side of the selection are requested.
    const int LOAD_AHEAD = 12;

    static readonly Color Yellow = new Color(1f, 0.84f, 0.04f, 1f);

    readonly List<(string path, VisualElement image)> cells = new List<(string, VisualElement)>();
    readonly Action<string> pick;
    int shownRevision;

    public GalleryScreen(PhoneRuntime phone, Action<string> pick = null) : base(phone)
    {
        this.pick = pick;
        Columns = 3;
        PhotoStore.Refresh();
    }

    protected override void Build()
    {
        cells.Clear();
        IReadOnlyList<string> photos = PhotoStore.Photos;
        shownRevision = PhotoStore.Revision;

        VisualElement header = Header(pick != null ? "Choose a photo" : "Photos");
        if (pick == null)
        {
            header.Add(Ui.Label(photos.Count == 1 ? "1 photo" : $"{photos.Count} photos", 12, Ui.Muted));
        }

        List();
        Scroll.contentContainer.style.flexDirection = FlexDirection.Row;
        Scroll.contentContainer.style.flexWrap = Wrap.Wrap;
        Scroll.contentContainer.style.paddingLeft = 4;
        Scroll.contentContainer.style.paddingRight = 4;
        if (pick != null)
        {
            CameraCell();
        }
        else if (photos.Count == 0)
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
            AddItem(cell, () => Open(open), (element, on) =>
            {
                Ui.Border(image, 2.5f, on ? Yellow : new Color(1, 1, 1, 0));
            }, file);
            ShowThumb(file, image);
        }
        if (pick == null)
        {
            // Where the files are, so they can be found outside the game.
            Label folder = Ui.Wrapped(Ui.Label("Saved in Puck/config/PuckPhone/photos", 11, Ui.Muted));
            folder.style.width = Length.Percent(100);
            folder.style.marginTop = 10;
            folder.style.unityTextAlign = TextAnchor.MiddleCenter;
            Scroll.Add(folder);
        }
    }

    void Open(string file)
    {
        if (pick != null)
        {
            pick(file);
        }
        else
        {
            View.Push(new PhotoViewScreen(Phone, file));
        }
    }

    void CameraCell()
    {
        VisualElement cell = Ui.Box();
        cell.style.width = Length.Percent(33.33f);
        cell.style.height = 118;
        Ui.Padding(cell, 1.5f, 1.5f);
        VisualElement tile = Ui.Box();
        tile.style.flexGrow = 1;
        tile.style.alignItems = Align.Center;
        tile.style.justifyContent = Justify.Center;
        Ui.Radius(tile, 4);
        tile.style.backgroundColor = Ui.SurfaceRaised;
        tile.Add(Icons.Make(Glyph.Camera, 26, Ui.Text));
        Label label = Ui.Label("Camera", 11, Ui.Text);
        label.style.marginTop = 6;
        tile.Add(label);
        cell.Add(tile);
        Scroll.Add(cell);
        AddItem(cell, () => View.Push(new CameraScreen(Phone)), (element, on) => Ui.Border(tile, 2.5f, on ? Yellow : new Color(1, 1, 1, 0)), "camera");
    }

    public override void OnClosed()
    {
        if (pick != null)
        {
            PhotoStore.ReleaseThumbs();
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
        // The Camera cell is not in `cells`.
        int at = SelectedIndex - (pick != null ? 1 : 0);
        int from = Mathf.Max(0, at - LOAD_AHEAD);
        int to = Mathf.Min(cells.Count - 1, at + LOAD_AHEAD);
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

// One photo full screen. Left/Right browse, Enter opens the options: send, share to story, delete.
public class PhotoViewScreen : PhoneScreen
{
    // At most one full-size photo is in memory, whichever viewer loaded it.
    static Texture2D shown;
    static string shownPath;

    public static void Reset()
    {
        Release();
    }

    enum Sheet
    {
        None,
        Options,
        Delete,
    }

    string path;
    Sheet sheet;
    // The highlighted option, an index into OPTIONS.
    int option;
    static readonly string[] OPTIONS =
    {
        "Send in a message",
        "Share to story",
        "Delete",
    };
    const int OPTION_SEND = 0;
    const int OPTION_STORY = 1;

    public PhotoViewScreen(PhoneRuntime phone, string path) : base(phone)
    {
        this.path = path;
    }

    protected override void Build()
    {
        Root.style.marginTop = -PhoneShape.Current.StatusHeight;
        Root.style.backgroundColor = Color.black;
        IReadOnlyList<string> photos = PhotoStore.Photos;
        int index = IndexOf(path);

        Texture2D texture = Load(path);
        VisualElement image = Ui.Abs(Ui.Box(), top: PhoneShape.Current.StatusHeight + 34, left: 0, right: 0, bottom: PhoneShape.Current.HomeBar ? 58 : 34);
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

        VisualElement top = Ui.Abs(Ui.Box(), top: PhoneShape.Current.StatusHeight, left: 0, right: 0);
        top.style.alignItems = Align.Center;
        Label title = Ui.Label(Taken(path), 13, Color.white, FontStyle.Bold);
        top.Add(title);
        Label position = Ui.Label(index >= 0 ? $"{index + 1} of {photos.Count}" : "", 11, Ui.Muted);
        top.Add(position);
        Root.Add(top);

        VisualElement bottom = Ui.Abs(Ui.Box(), bottom: PhoneShape.Current.HomeBar ? 26 : 10, left: 0, right: 0);
        bottom.style.alignItems = Align.Center;
        Label hint = Ui.Label("Left/Right browse  \u00b7  Enter options", 11, Ui.Muted);
        bottom.Add(hint);
        Root.Add(bottom);

        bottom.style.display = sheet == Sheet.None ? DisplayStyle.Flex : DisplayStyle.None;
        if (sheet == Sheet.Options)
        {
            Root.Add(OptionsSheet());
        }
        else if (sheet == Sheet.Delete)
        {
            Root.Add(ConfirmSheet());
        }
    }

    VisualElement OptionsSheet()
    {
        VisualElement shade = Shade(out VisualElement sheet);
        for (int i = 0; i < OPTIONS.Length; i++)
        {
            VisualElement row = Option(OPTIONS[i], i == OPTIONS.Length - 1 ? Ui.Red : Ui.Blue, option == i);
            row.style.marginTop = i == 0 ? 0 : 8;
            sheet.Add(row);
        }
        Label cancel = Ui.Label(PhoneInput.KeyName(PhoneAction.Back) + "  Cancel", 12, Ui.Muted);
        cancel.style.marginTop = 8;
        sheet.Add(cancel);
        return shade;
    }

    // Outlined, filled when highlighted.
    static VisualElement Option(string text, Color color, bool on)
    {
        VisualElement row = Ui.Box();
        row.style.alignSelf = Align.Stretch;
        row.style.alignItems = Align.Center;
        Ui.Padding(row, 9, 0);
        Ui.Radius(row, 10);
        Ui.Border(row, 1.5f, color);
        if (on)
        {
            row.style.backgroundColor = color;
        }
        row.Add(Ui.Label(text, 13, on ? Color.white : color, FontStyle.Bold));
        return row;
    }

    static VisualElement Shade(out VisualElement sheet)
    {
        VisualElement shade = Ui.Abs(Ui.Box(), top: 0, left: 0, right: 0, bottom: 0);
        shade.style.backgroundColor = new Color(0, 0, 0, 0.55f);
        shade.style.justifyContent = Justify.FlexEnd;
        sheet = Ui.Box();
        sheet.style.marginLeft = 10;
        sheet.style.marginRight = 10;
        sheet.style.marginBottom = 30;
        Ui.Radius(sheet, 16);
        Ui.Padding(sheet, 14, 16);
        sheet.style.backgroundColor = Ui.SurfaceRaised;
        sheet.style.alignItems = Align.Center;
        shade.Add(sheet);
        return shade;
    }

    VisualElement ConfirmSheet()
    {
        VisualElement shade = Shade(out VisualElement sheet);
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
        Ui.PopIn(sheet, false);
        return shade;
    }

    public override void Navigate(Nav direction)
    {
        if (sheet == Sheet.Options && (direction == Nav.Up || direction == Nav.Down))
        {
            int moved = Mathf.Clamp(option + (direction == Nav.Down ? 1 : -1), 0, OPTIONS.Length - 1);
            if (moved != option)
            {
                option = moved;
                Phone.Audio.Tap();
                Rebuild();
            }
            return;
        }
        if (sheet != Sheet.None || (direction != Nav.Left && direction != Nav.Right))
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
        if (sheet == Sheet.None)
        {
            sheet = Sheet.Options;
            option = 0;
            Rebuild();
            return;
        }
        if (sheet == Sheet.Options)
        {
            if (option == OPTION_SEND)
            {
                sheet = Sheet.None;
                string file = path;
                View.Push(new ContactsScreen(Phone, ContactsMode.PickForPhoto, peer =>
                    SendPhotoScreen.Open(Phone, peer, file, () => View.ReplaceTop(new ThreadScreen(Phone, peer)), replaceTop: true)));
                return;
            }
            if (option == OPTION_STORY)
            {
                sheet = Sheet.None;
                ShareToStory();
                return;
            }
            sheet = Sheet.Delete;
            Rebuild();
            return;
        }
        sheet = Sheet.None;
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

    void ShareToStory()
    {
        Texture2D photo = Load(path);
        Texture2D still = null;
        byte[] jpeg = photo != null ? StoryCamera.Shrink(photo, out still) : null;
        if (jpeg == null)
        {
            if (still != null)
            {
                UnityEngine.Object.Destroy(still);
            }
            View.Notify("Photos", "Could not share that photo.");
            Rebuild();
            return;
        }
        View.Push(new StoryCameraScreen(Phone, jpeg, still));
    }

    public override bool OnBack()
    {
        if (sheet != Sheet.None)
        {
            sheet = Sheet.None;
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
