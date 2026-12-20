using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace PuckPhone;

// One correspondence game as the relay last described it.
public class ChessGameInfo
{
    public string Id;
    public string White;
    public string Black;
    public List<string> Moves = new List<string>();
    public List<string> Sans = new List<string>();
    // "active" or "over".
    public string Status = "active";
    // "white", "black", "draw" or "" while playing.
    public string Result = "";
    public string Reason = "";
    public long UpdatedAt;
    public Contact Opponent;

    public bool Active => Status == "active";

    public bool IAmWhite(string me) => White == me;

    public bool MyTurn(string me)
    {
        return Active && (Moves.Count % 2 == 0) == (White == me);
    }

    // "You won by checkmate", "Draw by repetition", "They resigned"...
    public string Outcome(string me)
    {
        if (Active)
        {
            return MyTurn(me) ? "Your move" : "Their move";
        }
        if (Result == "draw")
        {
            return "Draw" + ReasonText();
        }
        bool won = (Result == "white") == (White == me);
        if (Reason == "resign")
        {
            return won ? "They resigned" : "You resigned";
        }
        return (won ? "You won" : "You lost") + ReasonText();
    }

    string ReasonText()
    {
        switch (Reason)
        {
            case "checkmate":
                return " by checkmate";
            case "stalemate":
                return " by stalemate";
            case "repetition":
                return " by repetition";
            case "fifty_moves":
                return " by the 50-move rule";
            case "material":
                return ", not enough material";
            case "length":
                return ", game too long";
            default:
                return "";
        }
    }
}

// Correspondence chess over the relay: parsing pushes, sending moves, and telling the player
// when it is their turn.
public static class ChessNet
{
    // The board screen for this game id was on screen at this time (for banner suppression).
    public static string VisibleGameId = "";
    public static float VisibleAt = -10;
    // After challenging someone, open the new game's board when it comes back.
    public static string OpenWhenCreatedWith = "";

    // The relay's games, keyed by id. Kept here rather than in PhoneData to stay self-contained.
    public static readonly Dictionary<string, ChessGameInfo> Games = new Dictionary<string, ChessGameInfo>();

    public static void Reset()
    {
        Games.Clear();
        PendingMoves.Clear();
        VisibleGameId = "";
        VisibleAt = -10;
        OpenWhenCreatedWith = "";
    }

    public static ChessGameInfo Parse(JToken token)
    {
        ChessGameInfo game = new ChessGameInfo
        {
            Id = Json.Str(token, "id"),
            White = Json.Str(token, "white"),
            Black = Json.Str(token, "black"),
            Status = Json.Str(token, "status") == "over" ? "over" : "active",
            Result = Json.Str(token, "result"),
            Reason = Json.Str(token, "reason"),
            UpdatedAt = token?["updatedAt"]?.Type == JTokenType.Integer ? (long)token["updatedAt"] : 0,
            Opponent = Json.ParseContact(token?["opponent"]),
        };
        if (token?["moves"] is JArray moves)
        {
            game.Moves = moves.Select(m => m.ToString()).ToList();
        }
        if (token?["sans"] is JArray sans)
        {
            game.Sans = sans.Select(m => m.ToString()).ToList();
        }
        while (game.Sans.Count < game.Moves.Count)
        {
            game.Sans.Add(game.Moves[game.Sans.Count]);
        }
        return game;
    }

    public static void OnWelcome(PhoneRuntime phone, JToken list)
    {
        Games.Clear();
        // The relay handles one socket's messages in order, so this list already includes any
        // move sent before it was asked for. Anything still pending was lost with a connection.
        PendingMoves.Clear();
        if (list is JArray items)
        {
            foreach (JToken token in items)
            {
                ChessGameInfo game = Parse(token);
                if (game.Id != "")
                {
                    Games[game.Id] = game;
                }
            }
        }
        phone.Data.Touch();
    }

    public static void Handle(PhoneRuntime phone, JObject message)
    {
        string type = Json.Str(message, "type");
        if (type == "chess_list")
        {
            OnWelcome(phone, message["games"]);
            return;
        }
        if (type != "chess_game" || !(message["game"] is JObject token))
        {
            return;
        }
        ChessGameInfo game = Parse(token);
        if (game.Id == "")
        {
            return;
        }
        Games.TryGetValue(game.Id, out ChessGameInfo before);
        // A late or repeated push must not roll a game back.
        if (before != null && before.Moves.Count > game.Moves.Count && before.Status == game.Status)
        {
            return;
        }
        Games[game.Id] = game;
        phone.Data.Touch();

        string me = phone.Data.MySteamId;
        string evt = Json.Str(message, "event");
        bool byMe = Json.Str(message, "by") == me;
        if (byMe)
        {
            if (evt == "new" && OpenWhenCreatedWith != "" && game.Opponent.SteamId == OpenWhenCreatedWith)
            {
                OpenWhenCreatedWith = "";
                if (PhoneView.IsOpenNow)
                {
                    phone.View.Push(new ChessBoardScreen(phone, game.Id));
                }
            }
            return;
        }
        bool watching = VisibleGameId == game.Id && Time.unscaledTime - VisibleAt < 0.5f;
        if (watching)
        {
            phone.Audio.Receive();
            return;
        }
        string name = game.Opponent.Name != "" ? game.Opponent.Name : "Someone";
        string last = game.Sans.Count > 0 ? game.Sans[game.Sans.Count - 1] : "";
        switch (evt)
        {
            case "new":
                phone.Audio.Receive();
                phone.View.Notify("Chess", game.IAmWhite(me) ? $"{name} challenged you. You are white, your move." : $"{name} challenged you. They play white.");
                break;
            case "move":
                if (game.MyTurn(me))
                {
                    phone.Audio.Receive();
                    phone.View.Notify("Chess", $"{name} played {last}. Your move.");
                }
                break;
            case "end":
                phone.Audio.Receive();
                phone.View.Notify("Chess vs " + name, game.Outcome(me) + ".");
                break;
        }
    }

    public static void OnError(PhoneRuntime phone, JObject message)
    {
        string gameId = Json.Str(message, "gameId");
        // A rejected move: forget the optimistic one and fetch the real state.
        if (gameId != "")
        {
            PendingMoves.Remove(gameId);
            phone.Send(new JObject { ["type"] = "chess_list" });
        }
        OpenWhenCreatedWith = "";
        phone.View.Notify("Chess", Json.Str(message, "message"));
    }

    // Moves sent but not yet confirmed, by game id: (ply, uci, san).
    public static readonly Dictionary<string, (int ply, string uci, string san)> PendingMoves = new Dictionary<string, (int, string, string)>();

    public static bool Challenge(PhoneRuntime phone, string steamId)
    {
        OpenWhenCreatedWith = steamId;
        return phone.Send(new JObject { ["type"] = "chess_new", ["to"] = steamId, ["color"] = "random" });
    }

    public static bool SendMove(PhoneRuntime phone, ChessGameInfo game, string uci, string san, string end)
    {
        JObject message = new JObject
        {
            ["type"] = "chess_move",
            ["gameId"] = game.Id,
            ["ply"] = game.Moves.Count,
            ["move"] = uci,
            ["san"] = san,
        };
        if (end != "")
        {
            message["end"] = end;
        }
        if (!phone.Send(message))
        {
            return false;
        }
        PendingMoves[game.Id] = (game.Moves.Count, uci, san);
        return true;
    }

    public static void Resign(PhoneRuntime phone, string gameId)
    {
        phone.Send(new JObject { ["type"] = "chess_resign", ["gameId"] = gameId });
    }

    // How a finished position is reported to the relay ("" while the game goes on).
    public static string EndClaim(GameStatus status)
    {
        switch (status)
        {
            case GameStatus.Checkmate:
                return "checkmate";
            case GameStatus.Stalemate:
                return "stalemate";
            case GameStatus.Repetition:
                return "repetition";
            case GameStatus.FiftyMoves:
                return "fifty_moves";
            case GameStatus.InsufficientMaterial:
                return "material";
            default:
                return "";
        }
    }

    public static int YourTurnCount(PhoneData data)
    {
        return Games.Values.Count(g => g.MyTurn(data.MySteamId));
    }

    // Active games first (your move before theirs), then finished, newest first.
    public static List<ChessGameInfo> Ordered(string me)
    {
        return Games.Values
            .OrderBy(g => g.Active ? (g.MyTurn(me) ? 0 : 1) : 2)
            .ThenByDescending(g => g.UpdatedAt)
            .ToList();
    }
}
