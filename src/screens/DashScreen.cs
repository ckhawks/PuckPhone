using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// "Lane Dash": a three-lane runner for the phone. Left/Right switch lanes, Up jumps over low
// barriers, Enter starts. Tall walls must be dodged. Speed climbs over time; coins add score.
// It only advances while the phone is up, so putting the phone down pauses it.
public class DashScreen : PhoneScreen
{
    enum State
    {
        Ready,
        Playing,
        Over,
    }

    enum Kind
    {
        Low,
        Wall,
        Coin,
    }

    class Thing
    {
        public Kind Kind;
        public int Lane;
        public float Y;
        public bool Taken;
    }

    const float JUMP_SECONDS = 0.6f;
    const float START_SPEED = 240f;
    const float MAX_SPEED = 620f;
    const float PLAYER_RADIUS = 13f;

    static readonly Color Ice = new Color(0.07f, 0.1f, 0.18f, 1f);
    static readonly Color LaneLine = new Color(1f, 1f, 1f, 0.08f);
    static readonly Color Glow = new Color(0.35f, 0.75f, 1f, 1f);
    static readonly Color LowColor = new Color(1f, 0.62f, 0.2f, 1f);
    static readonly Color WallColor = new Color(1f, 0.27f, 0.37f, 1f);
    static readonly Color CoinColor = new Color(1f, 0.85f, 0.25f, 1f);

    readonly List<Thing> things = new List<Thing>();
    readonly System.Random random = new System.Random();
    VisualElement field;
    Label scoreLabel;
    Label bestLabel;
    VisualElement overlay;
    Label overlayTitle;
    Label overlayBody;

    State state = State.Ready;
    int lane = 1;
    float playerX = -1;
    float jumpLeft;
    float speed = START_SPEED;
    float distance;
    int coins;
    float spawnIn;
    float scroll;
    float lastTime = -1;
    float flash;
    int best;
    int shownScore = -1;
    bool drawnOnce;

    public const string GAME_ID = "lane_dash";

    VisualElement board;

    public DashScreen(PhoneRuntime phone) : base(phone)
    {
        best = LoadBest();
        Phone.RequestLeaderboard(GAME_ID);
    }

    protected override void Build()
    {
        VisualElement top = Ui.Row();
        top.style.justifyContent = Justify.SpaceBetween;
        top.style.paddingLeft = 16;
        top.style.paddingRight = 16;
        top.style.paddingBottom = 6;
        scoreLabel = Ui.Label("0", 22, Ui.Text, FontStyle.Bold);
        bestLabel = Ui.Label("Best " + best, 12, Ui.Muted);
        top.Add(scoreLabel);
        top.Add(bestLabel);
        Root.Add(top);

        field = Ui.Box();
        field.style.flexGrow = 1;
        field.style.marginLeft = 8;
        field.style.marginRight = 8;
        field.style.marginBottom = 26;
        Ui.Radius(field, 18);
        field.style.overflow = Overflow.Hidden;
        field.style.backgroundColor = Ice;
        field.generateVisualContent += Draw;
        Root.Add(field);

        overlay = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        overlay.style.alignItems = Align.Center;
        overlay.style.justifyContent = Justify.Center;
        overlayTitle = Ui.Label("", 26, Color.white, FontStyle.Bold);
        overlayBody = Ui.Wrapped(Ui.Label("", 12, new Color(1, 1, 1, 0.8f)));
        overlayBody.style.unityTextAlign = TextAnchor.MiddleCenter;
        overlayBody.style.marginTop = 8;
        overlayBody.style.marginLeft = 24;
        overlayBody.style.marginRight = 24;
        overlay.Add(overlayTitle);
        overlay.Add(overlayBody);
        board = Ui.Box();
        board.style.marginTop = 16;
        board.style.width = Length.Percent(80);
        overlay.Add(board);
        field.Add(overlay);
        ShowOverlay();
    }

    void ShowOverlay()
    {
        if (overlay == null)
        {
            return;
        }
        overlay.style.display = state == State.Playing ? DisplayStyle.None : DisplayStyle.Flex;
        if (state == State.Ready)
        {
            overlayTitle.text = "Lane Dash";
            overlayBody.text = "Left / Right to switch lanes\nUp to jump the orange bars\nDodge the red walls\n\nEnter to start";
        }
        else if (state == State.Over)
        {
            int score = Score;
            overlayTitle.text = score >= best && score > 0 ? "New best!" : "Wiped out";
            overlayBody.text = $"Score {score}  ·  {coins} coins\n\nEnter to go again";
        }
        FillBoard();
    }

    // Friends' best scores (you included), and the overall leader if they are not a friend.
    void FillBoard()
    {
        board.Clear();
        if (!Data.Leaderboards.TryGetValue(GAME_ID, out Leaderboard leaderboard))
        {
            return;
        }
        if (leaderboard.Friends.Count > 0)
        {
            Label title = Ui.Label("FRIENDS", 9, new Color(1, 1, 1, 0.55f), FontStyle.Bold);
            title.style.letterSpacing = 1;
            title.style.marginBottom = 3;
            board.Add(title);
            int rank = 1;
            foreach (ScoreEntry entry in leaderboard.Friends.Take(5))
            {
                board.Add(BoardRow(rank++ + ".", entry, entry.SteamId == Data.MySteamId));
            }
        }
        ScoreEntry leader = leaderboard.Global.FirstOrDefault();
        if (leader != null && !leaderboard.Friends.Take(5).Any(f => f.SteamId == leader.SteamId))
        {
            Label title = Ui.Label("EVERYONE", 9, new Color(1, 1, 1, 0.55f), FontStyle.Bold);
            title.style.letterSpacing = 1;
            title.style.marginTop = 8;
            title.style.marginBottom = 3;
            board.Add(title);
            board.Add(BoardRow("#1", leader, leader.SteamId == Data.MySteamId));
        }
    }

    static VisualElement BoardRow(string rank, ScoreEntry entry, bool me)
    {
        VisualElement row = Ui.Row(6);
        Ui.Padding(row, 3, 8);
        Ui.Radius(row, 8);
        if (me)
        {
            row.style.backgroundColor = new Color(1, 1, 1, 0.12f);
        }
        Label rankLabel = Ui.Label(rank, 11, new Color(1, 1, 1, 0.6f));
        rankLabel.style.width = 20;
        row.Add(rankLabel);
        Label name = Ui.Label(entry.Name, 11, Color.white, me ? FontStyle.Bold : FontStyle.Normal);
        name.style.flexGrow = 1;
        name.style.flexShrink = 1;
        row.Add(name);
        row.Add(Ui.Label(entry.Score.ToString(), 11, CoinColor, FontStyle.Bold));
        Ui.ApplyGaps(row);
        return row;
    }

    int Score => (int)(distance / 20f) + coins * 10;

    // ---- Input ----

    public override void Navigate(Nav direction)
    {
        if (state != State.Playing)
        {
            return;
        }
        switch (direction)
        {
            case Nav.Left:
                lane = Mathf.Max(0, lane - 1);
                break;
            case Nav.Right:
                lane = Mathf.Min(2, lane + 1);
                break;
            case Nav.Up:
                if (jumpLeft <= 0)
                {
                    jumpLeft = JUMP_SECONDS;
                    Phone.Audio.Tap();
                }
                break;
        }
    }

    public override void Activate()
    {
        if (state == State.Playing)
        {
            return;
        }
        things.Clear();
        lane = 1;
        playerX = -1;
        jumpLeft = 0;
        speed = START_SPEED;
        distance = 0;
        coins = 0;
        spawnIn = 0.6f;
        state = State.Playing;
        Phone.Audio.Tap();
        ShowOverlay();
    }

    // ---- Simulation ----

    public override void Tick()
    {
        float now = Time.unscaledTime;
        // A long gap (phone was down) must not jump the game forward.
        float dt = lastTime < 0 ? 0 : Mathf.Min(now - lastTime, 0.05f);
        lastTime = now;
        if (field == null || field.panel == null)
        {
            return;
        }
        if (state == State.Playing)
        {
            Step(dt);
        }
        flash = Mathf.Max(0, flash - dt * 3f);
        // Only redraw while something moves.
        if (state == State.Playing || flash > 0 || !drawnOnce)
        {
            drawnOnce = true;
            field.MarkDirtyRepaint();
        }
    }

    void Step(float dt)
    {
        float height = field.resolvedStyle.height;
        float width = field.resolvedStyle.width;
        if (float.IsNaN(height) || height <= 0)
        {
            return;
        }
        speed = Mathf.Min(MAX_SPEED, speed + 9f * dt);
        float move = speed * dt;
        distance += move;
        scroll = (scroll + move) % 60f;
        jumpLeft = Mathf.Max(0, jumpLeft - dt);

        float target = LaneX(lane, width);
        playerX = playerX < 0 ? target : Mathf.Lerp(playerX, target, 1f - Mathf.Exp(-18f * dt));

        spawnIn -= dt;
        if (spawnIn <= 0)
        {
            SpawnRow();
            // Rows come closer together as it speeds up, but never unfairly so.
            spawnIn = Mathf.Lerp(1.1f, 0.55f, (speed - START_SPEED) / (MAX_SPEED - START_SPEED));
        }

        float playerY = height * 0.82f;
        bool airborne = jumpLeft > 0;
        for (int i = things.Count - 1; i >= 0; i--)
        {
            Thing t = things[i];
            t.Y += move;
            if (t.Y > height + 40)
            {
                things.RemoveAt(i);
                continue;
            }
            if (t.Taken || t.Lane != lane || Mathf.Abs(t.Y - playerY) > (t.Kind == Kind.Coin ? 16f : 14f))
            {
                continue;
            }
            switch (t.Kind)
            {
                case Kind.Coin:
                    t.Taken = true;
                    coins++;
                    Phone.Audio.Receive();
                    break;
                case Kind.Low when airborne:
                    break;
                default:
                    Crash();
                    return;
            }
        }
        int score = Score;
        if (score != shownScore)
        {
            shownScore = score;
            scoreLabel.text = score.ToString();
        }
    }

    // One row of trouble: at least one lane is always passable, and coins sit in a safe lane.
    void SpawnRow()
    {
        int open = random.Next(3);
        int hazards = random.NextDouble() < 0.35 ? 2 : 1;
        List<int> lanes = new List<int> { 0, 1, 2 };
        lanes.Remove(open);
        for (int i = 0; i < hazards && lanes.Count > 0; i++)
        {
            int pick = lanes[random.Next(lanes.Count)];
            lanes.Remove(pick);
            things.Add(new Thing { Kind = random.NextDouble() < 0.45 ? Kind.Low : Kind.Wall, Lane = pick, Y = -30 });
        }
        if (random.NextDouble() < 0.6)
        {
            int count = 3 + random.Next(3);
            for (int i = 0; i < count; i++)
            {
                things.Add(new Thing { Kind = Kind.Coin, Lane = open, Y = -30 - 60 - i * 34 });
            }
        }
    }

    void Crash()
    {
        state = State.Over;
        flash = 1f;
        Phone.Audio.Hangup();
        if (Score > best)
        {
            best = Score;
            SaveBest(best);
            bestLabel.text = "Best " + best;
        }
        Phone.SubmitScore(GAME_ID, Score);
        ShowOverlay();
    }

    static float LaneX(int lane, float width)
    {
        return width * (lane + 0.5f) / 3f;
    }

    // ---- Drawing ----

    void Draw(MeshGenerationContext context)
    {
        Painter2D p = context.painter2D;
        Rect r = field.contentRect;
        float w = r.width;
        float h = r.height;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        // Lane dividers, dashed and scrolling.
        p.lineWidth = 2f;
        p.strokeColor = LaneLine;
        for (int i = 1; i < 3; i++)
        {
            float x = w * i / 3f;
            for (float y = -60 + scroll; y < h; y += 60)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(x, y));
                p.LineTo(new Vector2(x, y + 30));
                p.Stroke();
            }
        }

        foreach (Thing t in things)
        {
            if (t.Taken)
            {
                continue;
            }
            float x = LaneX(t.Lane, w);
            float laneWidth = w / 3f - 16;
            switch (t.Kind)
            {
                case Kind.Coin:
                    p.fillColor = CoinColor;
                    Circle(p, new Vector2(x, t.Y), 7f);
                    p.Fill();
                    p.fillColor = new Color(1, 1, 1, 0.6f);
                    Circle(p, new Vector2(x - 2, t.Y - 2), 2.2f);
                    p.Fill();
                    break;
                case Kind.Low:
                    p.fillColor = LowColor;
                    RoundRect(p, x - laneWidth / 2, t.Y - 6, laneWidth, 12, 5);
                    p.Fill();
                    break;
                case Kind.Wall:
                    p.fillColor = WallColor;
                    RoundRect(p, x - laneWidth / 2, t.Y - 16, laneWidth, 32, 6);
                    p.Fill();
                    p.fillColor = new Color(1, 1, 1, 0.18f);
                    RoundRect(p, x - laneWidth / 2 + 4, t.Y - 12, laneWidth - 8, 6, 3);
                    p.Fill();
                    break;
            }
        }

        if (state != State.Ready)
        {
            float px = playerX < 0 ? LaneX(lane, w) : playerX;
            float py = h * 0.82f;
            // Jump arc: the puck grows and its shadow drops away.
            float jump = jumpLeft > 0 ? Mathf.Sin(Mathf.PI * (1f - jumpLeft / JUMP_SECONDS)) : 0f;
            float radius = PLAYER_RADIUS * (1f + 0.35f * jump);
            p.fillColor = new Color(0, 0, 0, 0.35f * (1f - 0.6f * jump));
            Circle(p, new Vector2(px + 3 + 8 * jump, py + 4 + 10 * jump), PLAYER_RADIUS);
            p.Fill();
            p.fillColor = new Color(Glow.r, Glow.g, Glow.b, 0.22f);
            Circle(p, new Vector2(px, py), radius + 7);
            p.Fill();
            p.fillColor = new Color(0.08f, 0.09f, 0.11f, 1f);
            Circle(p, new Vector2(px, py), radius);
            p.Fill();
            p.strokeColor = Glow;
            p.lineWidth = 2.5f;
            Circle(p, new Vector2(px, py), radius);
            p.Stroke();
        }

        if (flash > 0)
        {
            p.fillColor = new Color(1, 0.3f, 0.3f, 0.35f * flash);
            RoundRect(p, 0, 0, w, h, 0);
            p.Fill();
        }
    }

    static void Circle(Painter2D p, Vector2 center, float radius)
    {
        p.BeginPath();
        p.Arc(center, radius, Angle.Degrees(0), Angle.Degrees(360));
        p.ClosePath();
    }

    static void RoundRect(Painter2D p, float x, float y, float w, float h, float r)
    {
        r = Mathf.Min(r, Mathf.Min(w, h) / 2);
        p.BeginPath();
        if (r <= 0)
        {
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + w, y));
            p.LineTo(new Vector2(x + w, y + h));
            p.LineTo(new Vector2(x, y + h));
            p.ClosePath();
            return;
        }
        p.MoveTo(new Vector2(x + r, y));
        p.LineTo(new Vector2(x + w - r, y));
        p.ArcTo(new Vector2(x + w, y), new Vector2(x + w, y + r), r);
        p.LineTo(new Vector2(x + w, y + h - r));
        p.ArcTo(new Vector2(x + w, y + h), new Vector2(x + w - r, y + h), r);
        p.LineTo(new Vector2(x + r, y + h));
        p.ArcTo(new Vector2(x, y + h), new Vector2(x, y + h - r), r);
        p.LineTo(new Vector2(x, y + r));
        p.ArcTo(new Vector2(x, y), new Vector2(x + r, y), r);
        p.ClosePath();
    }

    // ---- Best score ----

    static string BestPath => Path.Combine(PhoneConfig.Directory, "lane-dash-best.txt");

    static int LoadBest()
    {
        try
        {
            return File.Exists(BestPath) && int.TryParse(File.ReadAllText(BestPath).Trim(), out int value) ? value : 0;
        }
        catch
        {
            return 0;
        }
    }

    static void SaveBest(int value)
    {
        try
        {
            Directory.CreateDirectory(PhoneConfig.Directory);
            File.WriteAllText(BestPath, value.ToString());
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not save Lane Dash best: {e.Message}");
        }
    }
}
