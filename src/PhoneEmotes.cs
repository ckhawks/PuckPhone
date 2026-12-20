using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;

namespace PuckPhone;

// TRL emotes in texts. A message's :name: resolves against the sender's personal emote set on
// puckstats (the same sets TRL shows in chat), so everyone sees the sender's own :pog:.
// Sets come from /api/emotes/sets, images are the game sprite sheets, drawn and animated here.
public class PhoneEmotes
{
    class Emote
    {
        public string Name;
        public string Sheet;
        public int FrameWidth;
        public int FrameHeight;
        public int Columns;
        public int Frames;
        public int[] DelaysMs;
        public int TotalMs;
    }

    class Drawn
    {
        public VisualElement Element;
        public Emote Emote;
        public float Height;
        public int ShownFrame = -1;
    }

    const float SET_REFRESH_SECONDS = 600f;

    readonly MonoBehaviour host;
    readonly string baseUrl;
    readonly Action changed;
    readonly Dictionary<string, Dictionary<string, Emote>> sets = new Dictionary<string, Dictionary<string, Emote>>();
    readonly Dictionary<string, float> fetchedAt = new Dictionary<string, float>();
    readonly HashSet<string> pending = new HashSet<string>();
    readonly Dictionary<string, Texture2D> sheets = new Dictionary<string, Texture2D>();
    readonly HashSet<string> loadingSheets = new HashSet<string>();
    readonly List<Drawn> drawn = new List<Drawn>();
    bool fetchQueued;

    public PhoneEmotes(MonoBehaviour host, string baseUrl, Action changed)
    {
        this.host = host;
        this.baseUrl = baseUrl.TrimEnd('/');
        this.changed = changed;
    }

    public void Dispose()
    {
        Cleanup.DestroyTextures(sheets);
        drawn.Clear();
    }

    // Asks for a player's set if it is not loaded or is stale. Batched to the end of the frame.
    public void Want(string steamId)
    {
        if (string.IsNullOrEmpty(steamId) || steamId.Length != 17)
        {
            return;
        }
        if (fetchedAt.TryGetValue(steamId, out float at) && Time.unscaledTime - at < SET_REFRESH_SECONDS)
        {
            return;
        }
        pending.Add(steamId);
        if (!fetchQueued)
        {
            fetchQueued = true;
            host.StartCoroutine(FetchSets());
        }
    }

    // Names in a player's set, sorted; null while the set has not loaded.
    public List<string> NamesOf(string steamId)
    {
        if (!sets.TryGetValue(steamId, out Dictionary<string, Emote> set))
        {
            return null;
        }
        List<string> names = new List<string>(set.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    public bool Has(string steamId, string name)
    {
        return sets.TryGetValue(steamId, out Dictionary<string, Emote> set) && set.ContainsKey(name);
    }

    // Splits a message into words and emotes. Null when it has no emotes of the sender's.
    public List<(string text, string emote)> Tokenize(string senderSteamId, string body)
    {
        if (!sets.TryGetValue(senderSteamId, out Dictionary<string, Emote> set) || set.Count == 0 || body.IndexOf(':') < 0)
        {
            return null;
        }
        List<(string, string)> tokens = new List<(string, string)>();
        bool any = false;
        foreach (string word in body.Split(' '))
        {
            if (word.Length > 2 && word[0] == ':' && word[word.Length - 1] == ':' && set.ContainsKey(word.Substring(1, word.Length - 2)))
            {
                tokens.Add((null, word.Substring(1, word.Length - 2)));
                any = true;
            }
            else if (word.Length > 0)
            {
                tokens.Add((word, null));
            }
        }
        return any ? tokens : null;
    }

    // An element showing the emote at the given height; animates if the emote does.
    public VisualElement Make(string senderSteamId, string name, float height)
    {
        Emote emote = sets[senderSteamId][name];
        VisualElement element = Ui.Box();
        float width = height * emote.FrameWidth / Mathf.Max(1, emote.FrameHeight);
        Ui.Size(element, width, height);
        element.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
        drawn.Add(new Drawn { Element = element, Emote = emote, Height = height });
        if (!sheets.ContainsKey(emote.Sheet))
        {
            LoadSheet(emote.Sheet);
        }
        return element;
    }

    // Main thread, every frame: sets the visible frame of each emote on screen.
    public void Tick()
    {
        int nowMs = (int)(Time.unscaledTime * 1000f);
        for (int i = drawn.Count - 1; i >= 0; i--)
        {
            Drawn d = drawn[i];
            if (d.Element.panel == null)
            {
                drawn.RemoveAt(i);
                continue;
            }
            if (!sheets.TryGetValue(d.Emote.Sheet, out Texture2D sheet) || sheet == null)
            {
                continue;
            }
            int frame = FrameAt(d.Emote, nowMs);
            if (frame == d.ShownFrame)
            {
                continue;
            }
            if (d.ShownFrame < 0)
            {
                d.Element.style.backgroundImage = new StyleBackground(sheet);
            }
            d.ShownFrame = frame;
            float width = d.Height * d.Emote.FrameWidth / Mathf.Max(1, d.Emote.FrameHeight);
            float scaleX = width / d.Emote.FrameWidth;
            float scaleY = d.Height / d.Emote.FrameHeight;
            int col = frame % Mathf.Max(1, d.Emote.Columns);
            int row = frame / Mathf.Max(1, d.Emote.Columns);
            d.Element.style.backgroundSize = new BackgroundSize(new Length(sheet.width * scaleX), new Length(sheet.height * scaleY));
            d.Element.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Left, new Length(-col * width));
            d.Element.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top, new Length(-row * d.Height));
        }
    }

    static int FrameAt(Emote emote, int nowMs)
    {
        if (emote.Frames <= 1 || emote.TotalMs <= 0)
        {
            return 0;
        }
        int t = nowMs % emote.TotalMs;
        for (int i = 0; i < emote.Frames; i++)
        {
            t -= emote.DelaysMs[i];
            if (t < 0)
            {
                return i;
            }
        }
        return emote.Frames - 1;
    }

    IEnumerator FetchSets()
    {
        yield return null;
        fetchQueued = false;
        List<string> ids = pending.ToList();
        pending.Clear();
        for (int start = 0; start < ids.Count; start += 20)
        {
            List<string> batch = ids.Skip(start).Take(20).ToList();
            foreach (string id in batch)
            {
                fetchedAt[id] = Time.unscaledTime;
            }
            using UnityWebRequest request = UnityWebRequest.Get(baseUrl + "/api/emotes/sets?steamIds=" + string.Join(",", batch));
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                continue;
            }
            try
            {
                JObject players = JObject.Parse(request.downloadHandler.text)["players"] as JObject;
                foreach (string id in batch)
                {
                    Dictionary<string, Emote> set = new Dictionary<string, Emote>();
                    if (players?[id]?["emotes"] is JArray emotes)
                    {
                        foreach (JToken e in emotes)
                        {
                            Emote emote = Parse(e);
                            if (emote != null)
                            {
                                set[emote.Name] = emote;
                            }
                        }
                    }
                    sets[id] = set;
                }
                changed();
            }
            catch (Exception e)
            {
                Plugin.LogError($"Could not read emote sets: {e.Message}");
            }
        }
    }

    static Emote Parse(JToken e)
    {
        string name = Json.Str(e, "name");
        string sheet = Json.Str(e, "sheet");
        if (name == "" || !sheet.StartsWith("/"))
        {
            return null;
        }
        int frames = e["frames"]?.Value<int>() ?? 1;
        int[] delays = (e["delaysMs"] as JArray)?.Select(d => Mathf.Max(20, d.Value<int>())).ToArray() ?? new int[0];
        if (delays.Length < frames)
        {
            delays = Enumerable.Range(0, frames).Select(i => i < delays.Length ? delays[i] : 100).ToArray();
        }
        return new Emote
        {
            Name = name,
            Sheet = sheet,
            FrameWidth = e["frameWidth"]?.Value<int>() ?? 64,
            FrameHeight = e["frameHeight"]?.Value<int>() ?? 64,
            Columns = e["columns"]?.Value<int>() ?? 1,
            Frames = frames,
            DelaysMs = delays,
            TotalMs = frames > 1 ? delays.Take(frames).Sum() : 0,
        };
    }

    void LoadSheet(string path)
    {
        if (loadingSheets.Contains(path))
        {
            return;
        }
        loadingSheets.Add(path);
        host.StartCoroutine(DownloadSheet(path));
    }

    IEnumerator DownloadSheet(string path)
    {
        using UnityWebRequest request = UnityWebRequestTexture.GetTexture(baseUrl + path, true);
        yield return request.SendWebRequest();
        if (request.result != UnityWebRequest.Result.Success)
        {
            yield break;
        }
        Texture2D texture = DownloadHandlerTexture.GetContent(request);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        sheets[path] = texture;
    }
}
