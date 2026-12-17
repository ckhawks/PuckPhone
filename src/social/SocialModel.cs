using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PuckPhone;

// A 24-hour photo story. The relay sends metadata in lists; the JPEG is fetched on open.
public class Story
{
    public string Id;
    public string SteamId;
    public string Caption = "";
    // Unix ms.
    public long At;
    public long ExpiresAt;
    // Others' stories: whether I have opened it. Mine: how many people have.
    public bool Seen;
    public int Views;
}

public class StoryViewer
{
    public string SteamId;
    public string Name;
    public long At;
}

// Plain helpers for status lines and stories, kept free of Unity so tests can cover them.
public static class SocialText
{
    public const int MAX_STATUS = 60;
    public const int MAX_CAPTION = 80;

    public static readonly string[] StatusIdeas =
    {
        "Celly loading...",
        "Top shelf only",
        "In the penalty box, text me",
        "Bar down or bust",
        "Zamboni driver on weekends",
        "Five hole enjoyer",
        "Skating on thin ice",
        "Hydrating between shifts",
        "Can't talk, on a breakaway",
        "Professional bench warmer",
        "My stick is broken (it's not)",
        "Gone fishing for pucks",
    };

    // Same rules as the relay: control characters and runs of spaces become one space, trimmed, capped.
    public static string Clean(string text, int max)
    {
        StringBuilder sb = new StringBuilder();
        bool space = false;
        foreach (char raw in text ?? "")
        {
            bool blank = char.IsControl(raw) || char.IsWhiteSpace(raw);
            if (blank)
            {
                space = sb.Length > 0;
                continue;
            }
            if (space)
            {
                sb.Append(' ');
                space = false;
            }
            sb.Append(raw);
        }
        string clean = sb.ToString();
        return clean.Length > max ? clean.Substring(0, max).TrimEnd() : clean;
    }

    // "21h left", "40m left".
    public static string Remaining(long expiresAt, long now)
    {
        TimeSpan left = TimeSpan.FromMilliseconds(Math.Max(0, expiresAt - now));
        return left.TotalHours >= 1 ? (int)left.TotalHours + "h left" : Math.Max(1, (int)left.TotalMinutes) + "m left";
    }
}

public static class StoryOrder
{
    // Live stories grouped by poster, each group oldest first.
    public static Dictionary<string, List<Story>> ByOwner(IEnumerable<Story> stories, long now, Func<string, bool> visible = null)
    {
        Dictionary<string, List<Story>> groups = new Dictionary<string, List<Story>>();
        foreach (Story story in stories)
        {
            if (story.ExpiresAt <= now || (visible != null && !visible(story.SteamId)))
            {
                continue;
            }
            if (!groups.TryGetValue(story.SteamId, out List<Story> list))
            {
                list = new List<Story>();
                groups[story.SteamId] = list;
            }
            list.Add(story);
        }
        foreach (List<Story> list in groups.Values)
        {
            list.Sort((a, b) => a.At.CompareTo(b.At));
        }
        return groups;
    }

    // Posters with something unseen first, then the rest; newest post first within each.
    public static List<string> Owners(Dictionary<string, List<Story>> groups)
    {
        return groups
            .OrderByDescending(pair => pair.Value.Any(s => !s.Seen))
            .ThenByDescending(pair => pair.Value[pair.Value.Count - 1].At)
            .Select(pair => pair.Key)
            .ToList();
    }

    // Where to start watching someone: their first unseen story, or the first if all are seen.
    public static int StartIndex(List<Story> stories)
    {
        int index = stories.FindIndex(s => !s.Seen);
        return index >= 0 ? index : 0;
    }
}
