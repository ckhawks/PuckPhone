using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace PuckPhone;

public class DatingPrompt
{
    public string Id;
    public string Question;
    public string Answer;
}

public class DatingPromptChoice
{
    public string Id;
    public string Question;
    public List<string> Options = new List<string>();
}

// One Linemate profile: a deck card, your own profile, or a match (which also has a number).
public class DatingCard
{
    public string SteamId;
    public string Name;
    public string Bio;
    public string Position;
    public string LookingFor;
    public List<DatingPrompt> Prompts = new List<DatingPrompt>();
    public bool Online;
    public string Number = "";
    // Unix ms of the match.
    public long At;
}

// Linemate, the joke dating app: state and relay messages (dating_* on the relay). Kept out of
// PhoneData so the app stays in its own files.
public class PhoneDating
{
    public static readonly string[] Positions =
    {
        "F",
        "D",
        "G",
        "any",
    };

    readonly PhoneRuntime phone;
    readonly Func<JObject, bool> send;

    public bool ProfileLoaded;
    public DatingCard Profile;
    public List<DatingPromptChoice> Catalog = new List<DatingPromptChoice>();
    // Cards still to swipe, top first.
    public readonly List<DatingCard> Deck = new List<DatingCard>();
    public bool DeckLoaded;
    public string NextCursor;
    float deckRequestedAt = -100;
    bool deckLoading;
    public readonly List<DatingCard> Matches = new List<DatingCard>();
    public bool MatchesLoaded;
    // Matches that came in live and still need their "It's a match!" screen.
    public readonly Queue<DatingCard> NewMatches = new Queue<DatingCard>();
    // Swiped this session, so a page that crossed paths with a swipe does not show them again.
    readonly HashSet<string> swiped = new HashSet<string>();
    float profileRequestedAt = -100;
    // Frame the Linemate screen last ticked, to tell whether it is on screen.
    public int ScreenFrame = -100;

    public PhoneDating(PhoneRuntime phone, Func<JObject, bool> send)
    {
        this.phone = phone;
        this.send = send;
    }

    // The screen ticks while the phone is down too, so also check that the phone is up.
    public bool ScreenVisible => PhoneView.IsOpenNow && Time.frameCount - ScreenFrame <= 2;

    public static string PositionName(string position)
    {
        switch (position)
        {
            case "F":
                return "Forward";
            case "D":
                return "Defense";
            case "G":
                return "Goalie";
            default:
                return "Anywhere";
        }
    }

    // "Defense · wants a Forward", or shorter when either side is "any".
    public static string PositionLine(DatingCard card)
    {
        string plays = card.Position == "any" || string.IsNullOrEmpty(card.Position) ? "Plays anywhere" : PositionName(card.Position);
        string wants = card.LookingFor == "any" || string.IsNullOrEmpty(card.LookingFor) ? "open to anyone" : "wants a " + PositionName(card.LookingFor);
        return plays + " · " + wants;
    }

    // ---- Requests ----

    public void RequestProfile()
    {
        profileRequestedAt = Time.unscaledTime;
        send(new JObject { ["type"] = "dating_profile_get" });
    }

    // Asks again now and then while nothing has come back (a reconnect, a dropped reply).
    public void RetryProfile()
    {
        if (!ProfileLoaded && phone.Data.Connected && Time.unscaledTime - profileRequestedAt > 4f)
        {
            RequestProfile();
        }
    }

    public void SaveProfile(string bio, string position, string lookingFor, List<DatingPrompt> prompts)
    {
        JArray list = new JArray();
        foreach (DatingPrompt prompt in prompts)
        {
            list.Add(new JObject { ["id"] = prompt.Id, ["answer"] = prompt.Answer });
        }
        send(new JObject
        {
            ["type"] = "dating_profile_set",
            ["bio"] = bio,
            ["position"] = position,
            ["lookingFor"] = lookingFor,
            ["prompts"] = list,
        });
    }

    public void DeleteProfile()
    {
        if (send(new JObject { ["type"] = "dating_profile_delete" }))
        {
            Deck.Clear();
            Matches.Clear();
            NewMatches.Clear();
            // The relay forgets every swipe with the profile.
            swiped.Clear();
            DeckLoaded = false;
        }
    }

    // From the top, or the next page when the deck runs low.
    public void RequestDeck(bool restart)
    {
        if (Profile == null || (deckLoading && Time.unscaledTime - deckRequestedAt < 5f))
        {
            return;
        }
        if (!restart && (NextCursor == null || Deck.Count > 3))
        {
            return;
        }
        deckLoading = true;
        deckRequestedAt = Time.unscaledTime;
        JObject message = new JObject { ["type"] = "dating_deck" };
        message["cursor"] = restart ? null : NextCursor;
        send(message);
    }

    public void Swipe(DatingCard card, bool like)
    {
        swiped.Add(card.SteamId);
        send(new JObject { ["type"] = "dating_swipe", ["steamId"] = card.SteamId, ["like"] = like });
    }

    // The swipe animation finished: the card leaves the deck.
    public void Commit(DatingCard card)
    {
        Deck.Remove(card);
        RequestDeck(false);
    }

    public void RequestMatches()
    {
        send(new JObject { ["type"] = "dating_matches" });
    }

    public void Report(string steamId)
    {
        swiped.Add(steamId);
        Deck.RemoveAll(c => c.SteamId == steamId);
        Matches.RemoveAll(c => c.SteamId == steamId);
        send(new JObject { ["type"] = "dating_report", ["steamId"] = steamId });
        phone.Data.Touch();
    }

    // ---- Relay messages ----

    // True when it was a Linemate message.
    public bool Handle(JObject message)
    {
        switch (Json.Str(message, "type"))
        {
            case "dating_profile":
                ProfileLoaded = true;
                bool had = Profile != null;
                Profile = message["profile"] is JObject profile ? ParseCard(profile) : null;
                Catalog = ParseCatalog(message["catalog"]);
                if (Profile != null && !had)
                {
                    RequestDeck(true);
                    RequestMatches();
                }
                phone.Data.Touch();
                return true;
            case "dating_deck":
                OnDeck(message);
                return true;
            case "dating_swiped":
                return true;
            case "dating_match":
                if (message["match"] is JObject match)
                {
                    OnMatch(ParseCard(match));
                }
                return true;
            case "dating_matches":
                Matches.Clear();
                if (message["matches"] is JArray matches)
                {
                    foreach (JToken token in matches)
                    {
                        Matches.Add(ParseCard(token));
                    }
                }
                MatchesLoaded = true;
                phone.Data.Touch();
                return true;
        }
        return false;
    }

    void OnDeck(JObject message)
    {
        deckLoading = false;
        bool restart = message["cursor"] == null || message["cursor"].Type == JTokenType.Null;
        if (restart)
        {
            Deck.Clear();
        }
        if (message["cards"] is JArray cards)
        {
            foreach (JToken token in cards)
            {
                DatingCard card = ParseCard(token);
                if (card.SteamId == "" || swiped.Contains(card.SteamId) || Deck.Any(c => c.SteamId == card.SteamId))
                {
                    continue;
                }
                Deck.Add(card);
            }
        }
        NextCursor = Json.Str(message, "next");
        if (NextCursor == "")
        {
            NextCursor = null;
        }
        DeckLoaded = true;
        // A page of only already-swiped people: keep going.
        RequestDeck(false);
        phone.Data.Touch();
    }

    void OnMatch(DatingCard match)
    {
        Matches.RemoveAll(c => c.SteamId == match.SteamId);
        Matches.Insert(0, match);
        NewMatches.Enqueue(match);
        phone.Audio.Receive();
        if (!ScreenVisible)
        {
            phone.View.Notify("It's a match!", match.Name + " wants to be your linemate");
        }
        phone.Data.Touch();
    }

    static DatingCard ParseCard(JToken token)
    {
        DatingCard card = new DatingCard
        {
            SteamId = Json.Str(token, "steamId"),
            Name = Json.Str(token, "name"),
            Bio = Json.Str(token, "bio"),
            Position = Json.Str(token, "position"),
            LookingFor = Json.Str(token, "lookingFor"),
            Online = token?["online"]?.Type == JTokenType.Boolean && (bool)token["online"],
            Number = Json.Str(token, "number"),
            At = token?["at"]?.Type == JTokenType.Integer ? (long)token["at"] : 0,
        };
        if (token?["prompts"] is JArray prompts)
        {
            foreach (JToken p in prompts)
            {
                card.Prompts.Add(new DatingPrompt { Id = Json.Str(p, "id"), Question = Json.Str(p, "q"), Answer = Json.Str(p, "answer") });
            }
        }
        return card;
    }

    static List<DatingPromptChoice> ParseCatalog(JToken catalog)
    {
        List<DatingPromptChoice> list = new List<DatingPromptChoice>();
        if (catalog?["prompts"] is JArray prompts)
        {
            foreach (JToken p in prompts)
            {
                DatingPromptChoice choice = new DatingPromptChoice { Id = Json.Str(p, "id"), Question = Json.Str(p, "q") };
                if (p["options"] is JArray options)
                {
                    choice.Options.AddRange(options.Select(o => o.ToString()));
                }
                list.Add(choice);
            }
        }
        return list;
    }
}
