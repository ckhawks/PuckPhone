using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;

namespace PuckPhone;

// Past puckstats daily memes, newest first, with like/dislike. Buttons: previous, dislike,
// like, next.
public class MemesScreen : PhoneScreen
{
    static readonly Dictionary<int, Texture2D> images = new Dictionary<int, Texture2D>();
    static readonly HashSet<int> loading = new HashSet<int>();

    public static void Reset()
    {
        Cleanup.DestroyTextures(images);
        loading.Clear();
    }
    int index;

    public MemesScreen(PhoneRuntime phone) : base(phone)
    {
        Columns = 4;
        Phone.RequestMemes();
    }

    protected override void Build()
    {
        Header("Memes");
        List<Meme> memes = Data.Memes;
        if (memes == null)
        {
            Empty(Data.Connected ? "Loading..." : "No service");
            return;
        }
        if (memes.Count == 0)
        {
            Empty("No memes yet.");
            return;
        }
        index = Mathf.Clamp(index, 0, memes.Count - 1);
        Meme meme = memes[index];

        string total = Data.MemesMore ? memes.Count + "+" : memes.Count.ToString();
        Label when = Ui.Label("Daily meme  ·  " + (meme.ShownAt > 0 ? MessagesScreen.Ago(meme.ShownAt) + " ago" : "") + "  ·  " + (index + 1) + "/" + total, 12, Ui.Muted);
        when.style.marginLeft = 16;
        when.style.marginBottom = 8;
        Root.Add(when);

        VisualElement frame = Ui.Box();
        frame.style.flexGrow = 1;
        frame.style.marginLeft = 10;
        frame.style.marginRight = 10;
        Ui.Radius(frame, 14);
        frame.style.overflow = Overflow.Hidden;
        frame.style.backgroundColor = Color.black;
        frame.style.alignItems = Align.Center;
        frame.style.justifyContent = Justify.Center;
        if (images.TryGetValue(meme.Id, out Texture2D image) && image != null)
        {
            frame.style.backgroundImage = new StyleBackground(image);
            frame.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        }
        else
        {
            frame.Add(Ui.Label("Loading...", 12, Ui.Muted));
            Load(meme);
        }
        Root.Add(frame);
        // Fetch the neighbours too so paging feels instant.
        if (index + 1 < memes.Count)
        {
            Load(memes[index + 1]);
        }

        VisualElement buttons = Ui.Row();
        buttons.style.justifyContent = Justify.SpaceAround;
        buttons.style.marginTop = 10;
        buttons.style.marginBottom = 26;
        Root.Add(buttons);
        Button(buttons, "‹", Ui.Text, false, () => Page(-1));
        Button(buttons, "Dislike " + meme.Dislikes, Ui.Red, meme.Mine == "dislike", () => Phone.ReactToMeme(meme.Id, "dislike"));
        Button(buttons, "Like " + meme.Likes, Ui.Green, meme.Mine == "like", () => Phone.ReactToMeme(meme.Id, "like"));
        Button(buttons, "›", Ui.Text, false, () => Page(1));
        if (!chosenDefault)
        {
            chosenDefault = true;
            Select(2);
        }
    }

    bool chosenDefault;

    void Page(int delta)
    {
        if (Data.Memes == null)
        {
            return;
        }
        int next = Mathf.Clamp(index + delta, 0, Data.Memes.Count - 1);
        if (next != index)
        {
            index = next;
            Rebuild();
        }
        // Near the end of what is loaded: fetch the next page of older memes.
        if (index >= Data.Memes.Count - 3 && Data.MemesMore && !Data.MemesLoading)
        {
            Phone.RequestMemes(Data.Memes.Count);
        }
    }

    void Button(VisualElement row, string text, Color color, bool chosen, System.Action action)
    {
        VisualElement cell = Ui.Box();
        cell.style.height = 34;
        cell.style.minWidth = 40;
        Ui.Padding(cell, 0, 10);
        cell.style.justifyContent = Justify.Center;
        cell.style.alignItems = Align.Center;
        Ui.Radius(cell, 17);
        Color outline = new Color(color.r, color.g, color.b, chosen ? 1f : 0.4f);
        Ui.Border(cell, 1.5f, outline);
        if (chosen)
        {
            cell.style.backgroundColor = new Color(color.r, color.g, color.b, 0.25f);
        }
        Label label = Ui.Label(text, 13, color, FontStyle.Bold);
        cell.Add(label);
        row.Add(cell);
        AddItem(cell, action, (element, on) =>
        {
            element.style.backgroundColor = on ? color : chosen ? new Color(color.r, color.g, color.b, 0.25f) : new Color(0, 0, 0, 0);
            label.style.color = on ? (color == Ui.Text ? Ui.ScreenDark : Color.white) : color;
        });
    }

    void Load(Meme meme)
    {
        if (images.ContainsKey(meme.Id) || loading.Contains(meme.Id) || string.IsNullOrEmpty(meme.Url))
        {
            return;
        }
        loading.Add(meme.Id);
        Phone.StartCoroutine(Download(meme));
    }

    IEnumerator Download(Meme meme)
    {
        using UnityWebRequest request = UnityWebRequestTexture.GetTexture(meme.Url, true);
        yield return request.SendWebRequest();
        loading.Remove(meme.Id);
        if (request.result == UnityWebRequest.Result.Success)
        {
            images[meme.Id] = DownloadHandlerTexture.GetContent(request);
            Data.Touch();
        }
    }
}
