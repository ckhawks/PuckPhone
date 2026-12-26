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

    readonly RemoteImages images;

    StoryCamera camera;
    public StoryCamera Camera => camera ??= new StoryCamera();

    public PhoneSocial(PhoneRuntime phone, Func<JObject, bool> send)
    {
        this.phone = phone;
        this.send = send;
        images = new RemoteImages(16, id => send(new JObject { ["type"] = "story_get", ["id"] = id }));
    }

    public void Dispose()
    {
        camera?.Dispose();
        camera = null;
        images.Dispose();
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

    // The photo, or null while it loads.
    public Texture2D Image(string id) => images.Get(id);

    public bool IsGone(string id) => images.IsGone(id);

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
        images.Reconnected();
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
                images.Receive(Json.Str(message["story"], "id"), Json.Str(message, "jpeg"));
                break;
            case "story_gone":
            case "story_deleted":
                string id = Json.Str(message, "id");
                images.MarkGone(id);
                Others.RemoveAll(s => s.Id == id);
                Mine.RemoveAll(s => s.Id == id);
                Viewers.Remove(id);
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
