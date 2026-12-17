using System;
using System.Collections.Generic;

namespace PuckPhone;

// Everything the reply rules look at, captured once when the reply menu opens.
// Plain data so the rules can be tested without the game.
public struct ReplyContext
{
    public bool InGame;
    public bool IsSpectator;
    public bool IsGoalie;
    public bool GameOver;
    public bool LastMinute;
    public int MyScore;
    public int TheirScore;
    // Seconds since the event, or a negative number when it has not happened this game.
    public float SinceIScored;
    public float SinceMyTeamScored;
    public float SinceTheyScored;
    public bool SenderOnSameServer;
    public bool SenderInDifferentArea;
    public string SenderAreaTag;
    // Incoming messages from them since my last reply.
    public int UnansweredCount;
    public string LastIncoming;
}

public static class QuickReplies
{
    public const int MAX_CONTEXTUAL = 4;

    static readonly string[] Always =
    {
        "omw",
        "lol",
        "k",
        "busy",
        "who is this",
    };

    class Rule
    {
        public int Priority;
        public Func<ReplyContext, bool> When;
        public string[] Texts;
    }

    static readonly Rule[] Rules =
    {
        new Rule { Priority = 100, When = c => c.SinceIScored >= 0 && c.SinceIScored < 30, Texts = new[] { "i just scored", "did u see that (u didnt)", "im him" } },
        new Rule { Priority = 95, When = c => c.SinceTheyScored >= 0 && c.SinceTheyScored < 20, Texts = new[] { "that one wasnt my fault", "dont talk to me rn" } },
        new Rule { Priority = 90, When = c => c.GameOver && c.MyScore > c.TheirScore, Texts = new[] { "gg ez", "ask me how the game went" } },
        new Rule { Priority = 90, When = c => c.GameOver && c.MyScore < c.TheirScore, Texts = new[] { "dont", "we dont talk about it" } },
        new Rule { Priority = 85, When = c => c.InGame && !c.GameOver && c.LastMinute && Math.Abs(c.MyScore - c.TheirScore) <= 1, Texts = new[] { "CANT TALK", "call u in 30 sec" } },
        new Rule { Priority = 80, When = c => c.IsGoalie && c.InGame && !c.GameOver, Texts = new[] { "im literally in net rn", "why would u text the goalie" } },
        new Rule { Priority = 70, When = c => c.InGame && !c.GameOver && c.MyScore - c.TheirScore >= 3, Texts = new[] { "cant talk, busy winning", "{my}-{their} btw" } },
        new Rule { Priority = 70, When = c => c.InGame && !c.GameOver && c.TheirScore - c.MyScore >= 3, Texts = new[] { "dont ask", "my team is selling", "were down {diff} but its fine" } },
        new Rule { Priority = 65, When = c => c.SenderOnSameServer, Texts = new[] { "ur literally right there", "look behind u" } },
        new Rule { Priority = 60, When = c => c.UnansweredCount >= 3, Texts = new[] { "sorry was in a game", "stop" } },
        new Rule { Priority = 55, When = c => c.IsSpectator, Texts = new[] { "im bored call me", "finally free" } },
        new Rule { Priority = 50, When = c => !c.InGame, Texts = new[] { "where r u playing", "in menus, whats up" } },
        new Rule { Priority = 45, When = c => c.SenderInDifferentArea && !string.IsNullOrEmpty(c.SenderAreaTag), Texts = new[] { "never heard of {area}", "whats {area} even" } },
        new Rule { Priority = 40, When = c => LooksLike(c.LastIncoming, "score"), Texts = new[] { "{my}-{their}", "dont worry about it" } },
        new Rule { Priority = 40, When = c => LooksLike(c.LastIncoming, "server") || LooksLike(c.LastIncoming, "where"), Texts = new[] { "omw", "no" } },
        new Rule { Priority = 35, When = c => LooksLike(c.LastIncoming, "gg ez"), Texts = new[] { "who asked" } },
        new Rule { Priority = 30, When = c => c.InGame && !c.GameOver, Texts = new[] { "in a game", "call u after" } },
    };

    // Contextual replies first (best match on top, one text per rule), then the always-available ones.
    public static List<string> Build(ReplyContext context, Random random)
    {
        List<Rule> matching = new List<Rule>();
        foreach (Rule rule in Rules)
        {
            if (rule.When(context))
            {
                matching.Add(rule);
            }
        }
        // Stable sort so equal priorities keep their declared order.
        List<Rule> ordered = new List<Rule>(matching);
        ordered.Sort((a, b) =>
        {
            int byPriority = b.Priority.CompareTo(a.Priority);
            return byPriority != 0 ? byPriority : matching.IndexOf(a).CompareTo(matching.IndexOf(b));
        });

        List<string> replies = new List<string>();
        foreach (Rule rule in ordered)
        {
            if (replies.Count >= MAX_CONTEXTUAL)
            {
                break;
            }
            string text = Fill(rule.Texts[random.Next(rule.Texts.Length)], context);
            if (!replies.Contains(text))
            {
                replies.Add(text);
            }
        }
        foreach (string text in Always)
        {
            if (!replies.Contains(text))
            {
                replies.Add(text);
            }
        }
        return replies;
    }

    static string Fill(string template, ReplyContext context)
    {
        return template
            .Replace("{my}", context.MyScore.ToString())
            .Replace("{their}", context.TheirScore.ToString())
            .Replace("{diff}", Math.Abs(context.MyScore - context.TheirScore).ToString())
            .Replace("{area}", context.SenderAreaTag ?? "");
    }

    static bool LooksLike(string text, string word)
    {
        return !string.IsNullOrEmpty(text) && text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
