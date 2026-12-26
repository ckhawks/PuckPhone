using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace PuckPhone;

public class AreaCode
{
    public string Tag;
    public string Name;
    // "region", "default" or "community".
    public string Kind;
}

public class Contact
{
    public string SteamId;
    public string Name;
    public string Number;
    // Name of the server they are on right now, empty when offline or in menus.
    public string ServerName;
    // "ip:port" of the server they are on, for joining them. Empty in menus or offline.
    public string ServerKey = "";
    public bool Online;
    // "available", "away" or "offline".
    public string Status = "offline";
    // Unix ms of their last disconnect, 0 when unknown.
    public long LastSeen;
    // Their short profile status line, empty when unset.
    public string StatusText = "";

    public bool Away => Online && Status == "away";
    public bool DoNotDisturb => Online && Status == "dnd";

    // One line for lists: where they are, or when they were last around.
    public string Presence()
    {
        if (Online)
        {
            string where = ServerName != "" ? "On " + Ui.PlainText(ServerName) : "In menus";
            if (DoNotDisturb)
            {
                return "Do Not Disturb · " + where;
            }
            return Away ? "Away · " + where : where;
        }
        if (LastSeen > 0)
        {
            return "Last seen " + Ago(LastSeen) + " ago";
        }
        return "Offline";
    }

    public static string Ago(long unixMs)
    {
        System.TimeSpan age = System.DateTimeOffset.UtcNow - System.DateTimeOffset.FromUnixTimeMilliseconds(unixMs);
        if (age.TotalMinutes < 1)
        {
            return "a moment";
        }
        if (age.TotalHours < 1)
        {
            return (int)age.TotalMinutes + "m";
        }
        if (age.TotalDays < 1)
        {
            return (int)age.TotalHours + "h";
        }
        return (int)age.TotalDays + "d";
    }
}

public class TextMessage
{
    public string Id;
    public string From;
    public string To;
    public string Body;
    public long At;
    // Id of an attached picture (PhonePhotos), empty for plain texts. Body is then "[Photo]".
    public string Photo = "";

    // One line for lists and notifications.
    public string Preview => Photo != "" ? "Sent a photo" : Body;
}

public enum CallPhase
{
    None,
    Outgoing,
    Incoming,
    Active,
    Ended,
}

public class CallState
{
    public string Id;
    public string PeerSteamId;
    public CallPhase Phase;
    public bool WasIncoming;
    // Time.realtimeSinceStartup when the call connected. Each side times it locally.
    public float StartedAt;
    public float EndedAt;
    public string EndReason;
    // Everyone else on a group call (empty for a plain two-person call), with who is still ringing.
    public List<CallMember> Members = new List<CallMember>();
    // For an incoming group call: who else is already on it.
    public List<string> GroupNames = new List<string>();
}

public class CallMember
{
    public Contact Contact;
    public bool Ringing;
}

public static class Json
{
    public static string Str(JToken token, string key)
    {
        JToken value = token?[key];
        return value == null || value.Type == JTokenType.Null ? "" : value.ToString();
    }

    public static Contact ParseContact(JToken token)
    {
        return new Contact
        {
            SteamId = Str(token, "steamId"),
            Name = Str(token, "name"),
            Number = Str(token, "number"),
            ServerName = Str(token, "server"),
            ServerKey = Str(token, "serverKey"),
            Online = token?["online"]?.Type == JTokenType.Boolean && (bool)token["online"],
            Status = Str(token, "status") == "" ? "offline" : Str(token, "status"),
            LastSeen = token?["lastSeen"]?.Type == JTokenType.Integer ? (long)token["lastSeen"] : 0,
            StatusText = Str(token, "statusText"),
        };
    }

    public static TextMessage ParseMessage(JToken token)
    {
        return new TextMessage
        {
            Id = Str(token, "id"),
            From = Str(token, "from"),
            To = Str(token, "to"),
            Body = Str(token, "body"),
            At = token?["at"]?.Type == JTokenType.Integer ? (long)token["at"] : 0,
            Photo = Str(token, "photo"),
        };
    }

    public static List<AreaCode> ParseAreaCodes(JToken array)
    {
        List<AreaCode> list = new List<AreaCode>();
        if (array is JArray items)
        {
            foreach (JToken item in items)
            {
                list.Add(new AreaCode
                {
                    Tag = Str(item, "tag"),
                    Name = Str(item, "name"),
                    Kind = Str(item, "kind"),
                });
            }
        }
        return list;
    }
}
