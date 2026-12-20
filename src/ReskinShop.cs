using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace PuckPhone;

// Read-only client for the public puckstats reskin gallery (the same data as the website's
// reskin browser). Lists Workshop reskin packs and their skins; never changes anything.
//   GET /api/reskins?view=packs&sort=..&limit=..   -> { packs: [...] }
//   GET /api/reskins/{workshopId}                  -> { pack: { ..., skins: [...] } }
//   GET /api/reskins/skin/{skinId}                 -> { commonlyUsedWith: [...] }
public class ShopPack
{
    public string WorkshopId;
    public string Name;
    public string CreatorSteamId;
    public string CreatorName;
    public string PreviewUrl;
    public long Subscriptions;
    public long Favorites;
    public long Views;
    public int SkinCount;
    public long LifetimeEquips;
    public long RecentEquips;
    public DateTime? Updated;
    // Filled by the detail request.
    public List<ShopSkin> Skins;
    public List<ShopPack> AlsoBought;
}

public class ShopSkin
{
    public long Id;
    public string Name;
    public string Type;
    public string WorkshopId;
    public string PackName;
    public long LifetimeEquips;
    public long CoUsers;
}

public static class ReskinShop
{
    // Generic client name; no player details go to the server.
    const string USER_AGENT = "PuckPhone/1.0";
    const int MAX_DOWNLOADS = 3;

    public static readonly string[] Sorts = { "subscriptions", "trending", "newest", "favorites" };

    // Pack lists per sort; null while loading, empty on failure.
    static readonly Dictionary<string, List<ShopPack>> lists = new Dictionary<string, List<ShopPack>>();
    static readonly Dictionary<string, float> listFetchedAt = new Dictionary<string, float>();
    static readonly Dictionary<string, ShopPack> details = new Dictionary<string, ShopPack>();
    static readonly HashSet<string> loading = new HashSet<string>();
    static readonly Dictionary<string, Texture2D> images = new Dictionary<string, Texture2D>();
    static readonly HashSet<string> imageLoading = new HashSet<string>();
    static readonly Queue<string> imageQueue = new Queue<string>();
    static int downloads;

    public static void Reset()
    {
        lists.Clear();
        listFetchedAt.Clear();
        details.Clear();
        loading.Clear();
        Cleanup.DestroyTextures(images);
        imageLoading.Clear();
        imageQueue.Clear();
        downloads = 0;
        LastError = "";
    }
    public static string LastError = "";

    static string BaseUrl(PhoneRuntime phone) => phone.Config.emoteBaseUrl.TrimEnd('/');

    static string CacheDir => Path.Combine(PhoneConfig.Directory, "cache", "shop");

    public static List<ShopPack> List(PhoneRuntime phone, string sort)
    {
        bool stale = !listFetchedAt.TryGetValue(sort, out float at) || Time.unscaledTime - at > 300f;
        if (stale && !loading.Contains("list:" + sort))
        {
            loading.Add("list:" + sort);
            listFetchedAt[sort] = Time.unscaledTime;
            phone.StartCoroutine(FetchList(phone, sort));
        }
        return lists.TryGetValue(sort, out List<ShopPack> packs) ? packs : null;
    }

    public static ShopPack Detail(PhoneRuntime phone, string workshopId)
    {
        if (details.TryGetValue(workshopId, out ShopPack pack))
        {
            return pack;
        }
        if (!loading.Contains("pack:" + workshopId))
        {
            loading.Add("pack:" + workshopId);
            phone.StartCoroutine(FetchDetail(phone, workshopId));
        }
        return null;
    }

    // A pack seen in any list, for showing something while its detail loads.
    public static ShopPack Known(string workshopId)
    {
        foreach (List<ShopPack> packs in lists.Values)
        {
            ShopPack found = packs.Find(p => p.WorkshopId == workshopId);
            if (found != null)
            {
                return found;
            }
        }
        return null;
    }

    static IEnumerator FetchList(PhoneRuntime phone, string sort)
    {
        string url = BaseUrl(phone) + "/api/reskins?view=packs&limit=40&sort=" + sort;
        using UnityWebRequest request = Get(url);
        yield return request.SendWebRequest();
        loading.Remove("list:" + sort);
        if (request.result != UnityWebRequest.Result.Success)
        {
            LastError = "Store is closed (" + request.error + ")";
            lists[sort] = lists.TryGetValue(sort, out List<ShopPack> old) ? old : new List<ShopPack>();
            phone.Data.Touch();
            yield break;
        }
        try
        {
            List<ShopPack> packs = new List<ShopPack>();
            if (JObject.Parse(request.downloadHandler.text)["packs"] is JArray items)
            {
                foreach (JToken item in items)
                {
                    packs.Add(ParsePack(item));
                }
            }
            lists[sort] = packs;
            LastError = "";
        }
        catch (Exception e)
        {
            Plugin.LogError($"Shop list parse failed: {e.Message}");
            lists[sort] = new List<ShopPack>();
        }
        phone.Data.Touch();
    }

    static IEnumerator FetchDetail(PhoneRuntime phone, string workshopId)
    {
        using UnityWebRequest request = Get(BaseUrl(phone) + "/api/reskins/" + workshopId);
        yield return request.SendWebRequest();
        if (request.result != UnityWebRequest.Result.Success)
        {
            loading.Remove("pack:" + workshopId);
            LastError = "Could not load this listing (" + request.error + ")";
            phone.Data.Touch();
            yield break;
        }
        ShopPack pack;
        try
        {
            JToken token = JObject.Parse(request.downloadHandler.text)["pack"];
            pack = ParsePack(token);
            pack.CreatorName = Json.Str(token, "creator_name");
            pack.Skins = new List<ShopSkin>();
            if (token?["skins"] is JArray skins)
            {
                foreach (JToken skin in skins)
                {
                    pack.Skins.Add(ParseSkin(skin));
                }
            }
            pack.SkinCount = pack.Skins.Count;
        }
        catch (Exception e)
        {
            loading.Remove("pack:" + workshopId);
            Plugin.LogError($"Shop pack parse failed: {e.Message}");
            yield break;
        }

        // "Customers also bought": packs whose skins people wear alongside this pack's most
        // used skin, from the skin's co-usage stats.
        pack.AlsoBought = new List<ShopPack>();
        if (pack.Skins.Count > 0)
        {
            using UnityWebRequest also = Get(BaseUrl(phone) + "/api/reskins/skin/" + pack.Skins[0].Id);
            yield return also.SendWebRequest();
            if (also.result == UnityWebRequest.Result.Success)
            {
                try
                {
                    if (JObject.Parse(also.downloadHandler.text)["commonlyUsedWith"] is JArray others)
                    {
                        foreach (JToken other in others)
                        {
                            ShopSkin skin = ParseSkin(other);
                            if (skin.WorkshopId == workshopId || pack.AlsoBought.Exists(p => p.WorkshopId == skin.WorkshopId))
                            {
                                continue;
                            }
                            ShopPack known = Known(skin.WorkshopId);
                            pack.AlsoBought.Add(known ?? new ShopPack
                            {
                                WorkshopId = skin.WorkshopId,
                                Name = skin.PackName,
                            });
                        }
                    }
                }
                catch (Exception e)
                {
                    Plugin.LogError($"Shop also-bought parse failed: {e.Message}");
                }
            }
        }
        details[workshopId] = pack;
        loading.Remove("pack:" + workshopId);
        phone.Data.Touch();
    }

    static ShopPack ParsePack(JToken token)
    {
        string updated = Json.Str(token, "steam_time_updated");
        return new ShopPack
        {
            WorkshopId = Json.Str(token, "workshop_id"),
            Name = Json.Str(token, "name") == "" ? "Untitled pack" : Json.Str(token, "name"),
            CreatorSteamId = Json.Str(token, "creator_steam_id"),
            PreviewUrl = Json.Str(token, "preview_url"),
            Subscriptions = Num(token, "steam_subscriptions"),
            Favorites = Num(token, "steam_favorites"),
            Views = Num(token, "steam_views"),
            SkinCount = (int)Num(token, "skin_count"),
            LifetimeEquips = Num(token, "lifetime_equips"),
            RecentEquips = Num(token, "recent_equips"),
            Updated = DateTime.TryParse(updated, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime when) ? when : (DateTime?)null,
        };
    }

    static ShopSkin ParseSkin(JToken token)
    {
        return new ShopSkin
        {
            Id = Num(token, "skin_id"),
            Name = Json.Str(token, "entry_name"),
            Type = Json.Str(token, "reskin_type"),
            WorkshopId = Json.Str(token, "workshop_id"),
            PackName = Json.Str(token, "pack_name"),
            LifetimeEquips = Num(token, "lifetime_equips"),
            CoUsers = Num(token, "co_users"),
        };
    }

    // Counts arrive as numbers from some routes and as strings (Postgres bigint) from others.
    static long Num(JToken token, string key)
    {
        JToken value = token?[key];
        if (value == null)
        {
            return 0;
        }
        if (value.Type == JTokenType.Integer || value.Type == JTokenType.Float)
        {
            return (long)value;
        }
        return long.TryParse(value.ToString(), out long parsed) ? parsed : 0;
    }

    static UnityWebRequest Get(string url)
    {
        UnityWebRequest request = UnityWebRequest.Get(url);
        request.SetRequestHeader("User-Agent", USER_AGENT);
        request.timeout = 15;
        return request;
    }

    // ---- Thumbnails: memory, then disk, then the network ----

    // Steam's image CDN resizes on request, so a 750 KB preview comes down as a ~6 KB JPEG.
    static string Thumb(string url, int size)
    {
        if (string.IsNullOrEmpty(url) || !url.Contains("steamusercontent.com"))
        {
            return url;
        }
        return url + (url.Contains("?") ? "&" : "?") + $"imw={size}&imh={size}&ima=fit&impolicy=Letterbox&letterbox=false";
    }

    public static Texture2D Image(PhoneRuntime phone, string previewUrl, int size)
    {
        string url = Thumb(previewUrl, size);
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }
        if (images.TryGetValue(url, out Texture2D texture))
        {
            return texture;
        }
        if (imageLoading.Add(url))
        {
            if (!LoadFromDisk(url))
            {
                imageQueue.Enqueue(url);
                PumpImages(phone);
            }
        }
        return images.TryGetValue(url, out texture) ? texture : null;
    }

    static void PumpImages(PhoneRuntime phone)
    {
        while (downloads < MAX_DOWNLOADS && imageQueue.Count > 0)
        {
            downloads++;
            phone.StartCoroutine(Download(phone, imageQueue.Dequeue()));
        }
    }

    static IEnumerator Download(PhoneRuntime phone, string url)
    {
        using UnityWebRequest request = Get(url);
        yield return request.SendWebRequest();
        downloads--;
        if (request.result == UnityWebRequest.Result.Success)
        {
            byte[] bytes = request.downloadHandler.data;
            Texture2D texture = Decode(bytes);
            images[url] = texture;
            if (texture != null)
            {
                try
                {
                    Directory.CreateDirectory(CacheDir);
                    File.WriteAllBytes(CachePath(url), bytes);
                }
                catch (Exception e)
                {
                    Plugin.LogError($"Shop thumbnail cache write failed: {e.Message}");
                }
            }
            phone.Data.Touch();
        }
        else
        {
            // Not retried this session; the card keeps its placeholder.
            images[url] = null;
        }
        PumpImages(phone);
    }

    static bool LoadFromDisk(string url)
    {
        string path = CachePath(url);
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }
            Texture2D texture = Decode(File.ReadAllBytes(path));
            if (texture == null)
            {
                return false;
            }
            images[url] = texture;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // JPEG/PNG only; anything else (WebP, GIF) stays a placeholder.
    static Texture2D Decode(byte[] bytes)
    {
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.hideFlags = HideFlags.HideAndDontSave;
        texture.wrapMode = TextureWrapMode.Clamp;
        if (bytes == null || bytes.Length == 0 || !texture.LoadImage(bytes))
        {
            UnityEngine.Object.Destroy(texture);
            return null;
        }
        return texture;
    }

    static string CachePath(string url)
    {
        using SHA1 sha = SHA1.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(url));
        StringBuilder name = new StringBuilder();
        foreach (byte b in hash)
        {
            name.Append(b.ToString("x2"));
        }
        return Path.Combine(CacheDir, name + ".img");
    }
}
