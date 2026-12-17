using System.Collections.Generic;
using System.Linq;

namespace PuckPhone;

public class ScoreEntry
{
    public string SteamId;
    public string Name;
    public int Score;
}

public class Leaderboard
{
    public List<ScoreEntry> Friends = new List<ScoreEntry>();
    public List<ScoreEntry> Global = new List<ScoreEntry>();
}

public class BankTransaction
{
    public double Amount;
    public string Type;
    public string Description;
    public long At;
}

public class BankInfo
{
    public bool Loaded;
    // Null when the player has no balance record yet.
    public double? Balance;
    public List<BankTransaction> Transactions = new List<BankTransaction>();
}

public class Meme
{
    public int Id;
    public string Url;
    public long ShownAt;
    public int Likes;
    public int Dislikes;
    public string Mine = "";
}

public class ChatLine
{
    public string Id;
    public string From;
    public string Name;
    public string Number;
    public string Body;
    public long At;
}

public class RecentCall
{
    public string PeerSteamId;
    public bool Outgoing;
    public bool Missed;
    public float Seconds;
    // Unix ms when the call started.
    public long At;
}

// Everything the relay has told us. Screens read from here and rebuild when Revision changes.
public class PhoneData
{
    public int Revision { get; private set; }
    public bool Connected;
    public string MySteamId = "";
    public string MyName = "";
    public string MyNumber = "";
    public List<AreaCode> AreaCodes = new List<AreaCode>();
    public readonly Dictionary<string, Contact> Contacts = new Dictionary<string, Contact>();
    // People we have threads or calls with who are not contacts. Shown by number only.
    public readonly Dictionary<string, Contact> People = new Dictionary<string, Contact>();
    // Contact requests: people asking to add me, and people I asked.
    public readonly Dictionary<string, Contact> IncomingRequests = new Dictionary<string, Contact>();
    public readonly Dictionary<string, Contact> OutgoingRequests = new Dictionary<string, Contact>();
    public readonly Dictionary<string, Contact> Blocked = new Dictionary<string, Contact>();
    public readonly Dictionary<string, List<TextMessage>> Threads = new Dictionary<string, List<TextMessage>>();
    public readonly Dictionary<string, int> Unread = new Dictionary<string, int>();
    // Peer -> Time.unscaledTime when their "typing" indicator expires.
    public readonly Dictionary<string, float> TypingUntil = new Dictionary<string, float>();
    // Players on my server who have PuckPhone, by steamId, from the last lookup.
    public readonly Dictionary<string, Contact> ServerPeople = new Dictionary<string, Contact>();
    public bool ServerPeopleLoaded;
    public BankInfo Bank = new BankInfo();
    // Global chat, oldest first, capped at 100. ChatUnread counts lines since the app was last open.
    public readonly List<ChatLine> Chat = new List<ChatLine>();
    public int ChatUnread;
    public List<Meme> Memes;
    // More older memes exist on the relay beyond what is loaded.
    public bool MemesMore;
    public bool MemesLoading;
    public readonly Dictionary<string, Leaderboard> Leaderboards = new Dictionary<string, Leaderboard>();
    public readonly List<RecentCall> Recents = new List<RecentCall>();
    public CallState Call = new CallState { Phase = CallPhase.None };
    // Last error from the relay, shown on the screen that caused it.
    public string LastError = "";

    public bool HasNumber => MyNumber != "";

    public bool IsTyping(string peer)
    {
        return TypingUntil.TryGetValue(peer, out float until) && until > UnityEngine.Time.unscaledTime;
    }
    public int TotalUnread => Unread.Values.Sum();

    public void Touch()
    {
        Revision++;
    }

    public void Clear()
    {
        MyNumber = "";
        AreaCodes.Clear();
        Contacts.Clear();
        People.Clear();
        IncomingRequests.Clear();
        OutgoingRequests.Clear();
        Blocked.Clear();
        Threads.Clear();
        Unread.Clear();
        Touch();
    }

    public Contact ContactOrStranger(string steamId)
    {
        if (Contacts.TryGetValue(steamId, out Contact contact))
        {
            return contact;
        }
        if (People.TryGetValue(steamId, out Contact person))
        {
            return person;
        }
        return new Contact { SteamId = steamId, Name = "Unknown", Number = "" };
    }

    public void RememberStranger(Contact person)
    {
        if (person == null || person.SteamId == "" || Contacts.ContainsKey(person.SteamId))
        {
            return;
        }
        person.Name = person.Number != "" ? person.Number : "Unknown";
        People[person.SteamId] = person;
    }

    public void AddMessage(string peer, TextMessage message)
    {
        if (!Threads.TryGetValue(peer, out List<TextMessage> thread))
        {
            thread = new List<TextMessage>();
            Threads[peer] = thread;
        }
        if (message.Id != "" && thread.Any(m => m.Id == message.Id))
        {
            return;
        }
        thread.Add(message);
        Touch();
    }

    // Thread peers, most recent conversation first.
    public List<string> ThreadOrder()
    {
        return Threads
            .Where(pair => pair.Value.Count > 0 && !Blocked.ContainsKey(pair.Key))
            .OrderByDescending(pair => pair.Value[pair.Value.Count - 1].At)
            .Select(pair => pair.Key)
            .ToList();
    }

    // How many messages they sent in a row at the end of the thread.
    public int UnansweredFrom(string peer)
    {
        if (!Threads.TryGetValue(peer, out List<TextMessage> thread))
        {
            return 0;
        }
        int count = 0;
        for (int i = thread.Count - 1; i >= 0 && thread[i].From == peer; i--)
        {
            count++;
        }
        return count;
    }

    public string LastIncomingFrom(string peer)
    {
        if (!Threads.TryGetValue(peer, out List<TextMessage> thread))
        {
            return "";
        }
        for (int i = thread.Count - 1; i >= 0; i--)
        {
            if (thread[i].From == peer)
            {
                return thread[i].Body;
            }
        }
        return "";
    }
}
