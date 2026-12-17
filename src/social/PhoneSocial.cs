using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace PuckPhone;

// Status line and stories: client state, relay messages and the actions screens call.
public class PhoneSocial : IDisposable
{
    readonly PhoneRuntime phone;
    readonly Func<JObject, bool> send;

    public string MyStatus = "";
    // Contacts' live stories, and mine.
    public readonly List<Story> Others = new List<Story>();
    public readonly List<Story> Mine = new List<Story>();
    public readonly Dictionary<string, List<StoryViewer>> Viewers = new Dictionary<string, List<StoryViewer>>();
    public bool Loaded;
    public bool Posting;
    // Bumped each time one of my stories is posted, so the camera screen knows it went up.
    public int PostedCount;

    // Decoded photos by story id, newest use last; capped so memory stays small.
    readonly Dictionary<string, Texture2D> images = new Dictionary<string, Texture2D>();
    readonly List<string> imageOrder = new List<string>();
    readonly HashSet<string> requested = new HashSet<string>();
    readonly HashSet<string> gone = new HashSet<string>();
    const int MAX_IMAGES = 16;

    StoryCamera camera;
    public StoryCamera Camera => camera ??= new StoryCamera();

    public PhoneSocial(PhoneRuntime phone, Func<JObject, bool> send)
    {
        this.phone = phone;
        this.send = send;
    }

    public void Dispose()
    {
        camera?.Dispose();
        camera = null;
        foreach (Texture2D texture in images.Values)
        {
            UnityEngine.Object.Destroy(texture);
        }
        images.Clear();
    }

    PhoneData Data => phone.Data;

    static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    // ---- Reading ----

    // Live stories by contacts (not blocked), grouped by poster.
    public Dictionary<string, List<Story>> OthersByOwner()
    {
        return StoryOrder.ByOwner(Others, Now, id => Data.Contacts.ContainsKey(id) && !Data.Blocked.ContainsKey(id));
    }

    public List<Story> MyLive()
    {
        long now = Now;
        return Mine.Where(s => s.ExpiresAt > now).OrderBy(s => s.At).ToList();
    }

    public bool HasUnseen(string steamId)
    {
        long now = Now;
        return Others.Any(s => s.SteamId == steamId && !s.Seen && s.ExpiresAt > now);
    }

    // The photo, or null while it loads (asks the relay once).
    public Texture2D Image(string id)
    {
        if (images.TryGetValue(id, out Texture2D texture))
        {
            imageOrder.Remove(id);
            imageOrder.Add(id);
            return texture;
        }
        if (!gone.Contains(id) && requested.Add(id))
        {
            send(new JObject { ["type"] = "story_get", ["id"] = id });
        }
        return null;
    }

    public bool IsGone(string id) => gone.Contains(id);

    // ---- Actions ----

    public void Refresh()
    {
        send(new JObject { ["type"] = "stories" });
    }

    public void SetStatus(string text)
    {
        text = SocialText.Clean(text, SocialText.MAX_STATUS);
        if (Complain(send(new JObject { ["type"] = "set_status", ["text"] = text })))
        {
            MyStatus = text;
            Data.Touch();
        }
    }

    public void Post(byte[] jpeg, string caption)
    {
        if (jpeg == null || Posting)
        {
            return;
        }
        Data.LastError = "";
        JObject message = new JObject
        {
            ["type"] = "story_post",
            ["jpeg"] = Convert.ToBase64String(jpeg),
            ["caption"] = SocialText.Clean(caption, SocialText.MAX_CAPTION),
        };
        Posting = Complain(send(message));
        Data.Touch();
    }

    public void MarkSeen(Story story)
    {
        if (story == null || story.Seen || story.SteamId == Data.MySteamId)
        {
            return;
        }
        story.Seen = true;
        send(new JObject { ["type"] = "story_viewed", ["id"] = story.Id });
        Data.Touch();
    }

    public void RequestViewers(string id)
    {
        send(new JObject { ["type"] = "story_viewers", ["id"] = id });
    }

    public void Delete(string id)
    {
        Complain(send(new JObject { ["type"] = "story_delete", ["id"] = id }));
    }

    bool Complain(bool sent)
    {
        if (!sent)
        {
            Data.LastError = "No service. Try again in a moment.";
            Data.Touch();
        }
        return sent;
    }

    // ---- Relay messages ----

    public void OnWelcome(JObject message)
    {
        JToken me = message["me"];
        MyStatus = me != null && me.Type == JTokenType.Object ? Json.Str(me, "statusText") : "";
        Others.Clear();
        Mine.Clear();
        Viewers.Clear();
        Loaded = false;
        Posting = false;
        gone.Clear();
        requested.RemoveWhere(id => !images.ContainsKey(id));
        Refresh();
    }

    public void Handle(string type, JObject message)
    {
        switch (type)
        {
            case "status":
                MyStatus = Json.Str(message, "text");
                break;
            case "stories":
                Others.Clear();
                Mine.Clear();
                foreach (JToken token in message["stories"] as JArray ?? new JArray())
                {
                    Others.Add(Parse(token));
                }
                foreach (JToken token in message["mine"] as JArray ?? new JArray())
                {
                    Mine.Add(Parse(token));
                }
                Loaded = true;
                break;
            case "story_new":
                Story fresh = Parse(message["story"]);
                if (fresh.Id != "" && !Others.Any(s => s.Id == fresh.Id))
                {
                    Others.Add(fresh);
                }
                break;
            case "story_posted":
                Story posted = Parse(message["story"]);
                Mine.Add(posted);
                Posting = false;
                PostedCount++;
                phone.View.Notify("Story posted", "Your contacts can see it for 24 hours");
                break;
            case "story":
                OnImage(message);
                break;
            case "story_gone":
            case "story_deleted":
                string id = Json.Str(message, "id");
                gone.Add(id);
                Others.RemoveAll(s => s.Id == id);
                Mine.RemoveAll(s => s.Id == id);
                Viewers.Remove(id);
                DropImage(id);
                break;
            case "story_view":
                string viewed = Json.Str(message, "id");
                Story mine = Mine.Find(s => s.Id == viewed);
                if (mine != null)
                {
                    mine.Views++;
                }
                if (Viewers.TryGetValue(viewed, out List<StoryViewer> list))
                {
                    list.Insert(0, ParseViewer(message["viewer"], message["at"]));
                }
                break;
            case "story_viewers":
                List<StoryViewer> viewers = new List<StoryViewer>();
                foreach (JToken token in message["viewers"] as JArray ?? new JArray())
                {
                    viewers.Add(ParseViewer(token, token["at"]));
                }
                Viewers[Json.Str(message, "id")] = viewers;
                Story counted = Mine.Find(s => s.Id == Json.Str(message, "id"));
                if (counted != null)
                {
                    counted.Views = viewers.Count;
                }
                break;
            case "error":
                // A refused post (bad photo, daily limit, rate limit) ends the posting state.
                string code = Json.Str(message, "code");
                if (code.StartsWith("story_") || code == "rate_limited" || code == "no_number")
                {
                    Posting = false;
                }
                break;
        }
        Data.Touch();
    }

    void OnImage(JObject message)
    {
        Story meta = Parse(message["story"]);
        byte[] jpeg;
        try
        {
            jpeg = Convert.FromBase64String(Json.Str(message, "jpeg"));
        }
        catch (FormatException)
        {
            return;
        }
        // Checked before decoding so a bad upload cannot make us allocate something huge.
        if (meta.Id == "" || jpeg.Length > 96 * 1024 || !JpegSizeOk(jpeg))
        {
            gone.Add(meta.Id);
            return;
        }
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        if (!texture.LoadImage(jpeg, true))
        {
            UnityEngine.Object.Destroy(texture);
            gone.Add(meta.Id);
            return;
        }
        DropImage(meta.Id);
        images[meta.Id] = texture;
        imageOrder.Add(meta.Id);
        while (imageOrder.Count > MAX_IMAGES)
        {
            DropImage(imageOrder[0]);
        }
    }

    void DropImage(string id)
    {
        if (images.TryGetValue(id, out Texture2D texture))
        {
            UnityEngine.Object.Destroy(texture);
            images.Remove(id);
            // Asked again if it is shown again.
            requested.Remove(id);
        }
        imageOrder.Remove(id);
    }

    // Reads width and height from the SOFn marker; stories are 360x480, allow up to 1024.
    static bool JpegSizeOk(byte[] data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return false;
        }
        int i = 2;
        while (i + 9 < data.Length)
        {
            if (data[i] != 0xFF)
            {
                return false;
            }
            byte marker = data[i + 1];
            int length = (data[i + 2] << 8) | data[i + 3];
            bool sof = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
            if (sof)
            {
                int height = (data[i + 5] << 8) | data[i + 6];
                int width = (data[i + 7] << 8) | data[i + 8];
                return width > 0 && height > 0 && width <= 1024 && height <= 1024;
            }
            i += 2 + length;
        }
        return false;
    }

    static Story Parse(JToken token)
    {
        return new Story
        {
            Id = Json.Str(token, "id"),
            SteamId = Json.Str(token, "steamId"),
            Caption = Json.Str(token, "caption"),
            At = token?["at"]?.Type == JTokenType.Integer ? (long)token["at"] : 0,
            ExpiresAt = token?["expiresAt"]?.Type == JTokenType.Integer ? (long)token["expiresAt"] : 0,
            Seen = token?["seen"]?.Type == JTokenType.Boolean && (bool)token["seen"],
            Views = token?["views"]?.Type == JTokenType.Integer ? (int)token["views"] : 0,
        };
    }

    static StoryViewer ParseViewer(JToken token, JToken at)
    {
        return new StoryViewer
        {
            SteamId = Json.Str(token, "steamId"),
            Name = Json.Str(token, "name"),
            At = at?.Type == JTokenType.Integer ? (long)at : 0,
        };
    }
}
