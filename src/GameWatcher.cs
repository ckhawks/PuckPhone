using System;
using UnityEngine;

namespace PuckPhone;

// Reads the local game for the phone: which server we are on, the score, and recent goals.
public class GameWatcher : IDisposable
{
    float lastLocalGoalAt = -1;
    float lastBlueGoalAt = -1;
    float lastRedGoalAt = -1;

    public GameWatcher()
    {
        EventManager.Subscribe<GoalScored>(OnGoalScored);
        EventManager.Subscribe<GameStateChanged>(OnGameStateChanged);
    }

    public void Dispose()
    {
        EventManager.Unsubscribe<GoalScored>(OnGoalScored);
        EventManager.Unsubscribe<GameStateChanged>(OnGameStateChanged);
    }

    void OnGoalScored(GoalScored goal)
    {
        float now = Time.realtimeSinceStartup;
        if (goal.ByTeam == PlayerTeam.Blue)
        {
            lastBlueGoalAt = now;
        }
        else if (goal.ByTeam == PlayerTeam.Red)
        {
            lastRedGoalAt = now;
        }
        if (goal.GoalPlayer != null && goal.GoalPlayer.IsLocalPlayer)
        {
            lastLocalGoalAt = now;
        }
    }

    void OnGameStateChanged(GameStateChanged change)
    {
        GamePhase phase = change.NewGameState.Phase;
        if (phase == GamePhase.Warmup || phase == GamePhase.PreGame)
        {
            lastLocalGoalAt = -1;
            lastBlueGoalAt = -1;
            lastRedGoalAt = -1;
        }
    }

    public static bool InGame => GlobalStateManager.UIPhase == UIPhase.Playing;

    // "ip:port", or "" when not on a server.
    public static string ServerKey
    {
        get
        {
            if (!InGame)
            {
                return "";
            }
            EndPoint endPoint = GlobalStateManager.ConnectionState.Connection?.EndPoint;
            return endPoint == null ? "" : endPoint.ipAddress + ":" + endPoint.port;
        }
    }

    public static string ServerName => InGame ? GlobalStateManager.Server.Name.ToString() : "";

    // Short status line for the home screen, like "Period 2 · 1Toaster's Rink NA1".
    public static string StatusLine()
    {
        if (!InGame)
        {
            return "In the locker room";
        }
        GameState state = GlobalStateManager.GameState;
        string period = state.IsOvertime ? "Overtime" : state.Period > 0 ? "Period " + state.Period : "Warmup";
        string server = ServerName;
        return string.IsNullOrEmpty(server) ? period : period + " · " + server;
    }

    public ReplyContext BuildReplyContext(Contact sender, int unansweredCount, string lastIncoming, string myNumber)
    {
        ReplyContext context = new ReplyContext
        {
            InGame = InGame,
            SinceIScored = Since(lastLocalGoalAt),
            SinceMyTeamScored = -1,
            SinceTheyScored = -1,
            UnansweredCount = unansweredCount,
            LastIncoming = lastIncoming,
        };

        string senderTag = PhoneNumber.Tag(sender?.Number);
        context.SenderAreaTag = senderTag;
        context.SenderInDifferentArea = senderTag != "" && senderTag != PhoneNumber.Tag(myNumber);
        context.SenderOnSameServer = InGame && sender != null && sender.Online && sender.ServerName != "" && sender.ServerName == ServerName;

        if (!InGame)
        {
            return context;
        }

        Player local = PlayerRegistry.LocalPlayer;
        PlayerTeam team = local != null ? local.Team : PlayerTeam.None;
        context.IsSpectator = team == PlayerTeam.Spectator || team == PlayerTeam.None;
        context.IsGoalie = local != null && local.Role == PlayerRole.Goalie;

        GameState state = GlobalStateManager.GameState;
        context.GameOver = state.Phase == GamePhase.GameOver || state.Phase == GamePhase.PostGame;
        bool playing = state.Phase == GamePhase.Play || state.Phase == GamePhase.FaceOff;
        context.LastMinute = playing && (state.IsOvertime || state.Period >= 3) && state.Tick <= 60;

        if (team == PlayerTeam.Blue || team == PlayerTeam.Red)
        {
            bool blue = team == PlayerTeam.Blue;
            context.MyScore = blue ? state.BlueScore : state.RedScore;
            context.TheirScore = blue ? state.RedScore : state.BlueScore;
            context.SinceMyTeamScored = Since(blue ? lastBlueGoalAt : lastRedGoalAt);
            context.SinceTheyScored = Since(blue ? lastRedGoalAt : lastBlueGoalAt);
        }
        return context;
    }

    static float Since(float at)
    {
        return at < 0 ? -1 : Time.realtimeSinceStartup - at;
    }
}
