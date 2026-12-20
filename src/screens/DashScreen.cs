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
//
// The simulation is the same flat top-down one as before (scores stay comparable); only the
// drawing projects it onto a rink corridor seen from behind the puck.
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

    struct Spark
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Life;
        public Color Color;
    }

    const float JUMP_SECONDS = 0.6f;
    const float START_SPEED = 240f;
    const float MAX_SPEED = 620f;

    // Camera: horizon and the puck's row as fractions of the field height, and the focal length.
    const float HORIZON = 0.3f;
    const float PLAYER_ROW = 0.86f;
    const float FOCAL = 0.3f;
    // Ground stripes and board panels repeat every this many simulation pixels.
    const float SEGMENT = 60f;
    // Hockey zone lines (red center, two blue) pass every this many pixels.
    const float ZONE = 900f;

    static readonly Color IceNear = new Color(0.83f, 0.9f, 0.97f, 1f);
    static readonly Color IceAlt = new Color(0.78f, 0.86f, 0.95f, 1f);
    static readonly Color Fog = new Color(0.25f, 0.29f, 0.47f, 1f);
    static readonly Color LaneDash = new Color(0.36f, 0.56f, 0.95f, 1f);
    static readonly Color RedLine = new Color(0.9f, 0.18f, 0.25f, 1f);
    static readonly Color BlueLine = new Color(0.18f, 0.38f, 0.95f, 1f);
    static readonly Color Board = new Color(0.95f, 0.96f, 0.98f, 1f);
    static readonly Color BoardShade = new Color(0.86f, 0.88f, 0.92f, 1f);
    static readonly Color KickPlate = new Color(1f, 0.8f, 0.2f, 1f);
    static readonly Color Rail = new Color(0.12f, 0.2f, 0.45f, 1f);
    static readonly Color Glow = new Color(0.35f, 0.75f, 1f, 1f);
    static readonly Color LowColor = new Color(1f, 0.55f, 0.15f, 1f);
    static readonly Color WallColor = new Color(1f, 0.27f, 0.37f, 1f);
    static readonly Color CoinColor = new Color(1f, 0.85f, 0.25f, 1f);
    static readonly Color CoinEdge = new Color(0.8f, 0.55f, 0.08f, 1f);
    static readonly Color[] Ads =
    {
        new Color(1f, 0.45f, 0.2f, 1f),
        new Color(0.2f, 0.55f, 1f, 1f),
        new Color(0.15f, 0.75f, 0.45f, 1f),
        new Color(0.75f, 0.3f, 0.95f, 1f),
    };

    static Texture2D backdrop;

    public static void Reset()
    {
        if (backdrop != null)
        {
            UnityEngine.Object.Destroy(backdrop);
        }
        backdrop = null;
    }

    readonly List<Thing> things = new List<Thing>();
    readonly List<Thing> drawOrder = new List<Thing>();
    readonly List<Spark> sparks = new List<Spark>();
    readonly System.Random random = new System.Random();
    VisualElement field;
    VisualElement canvas;
    Label scoreLabel;
    Label bestLabel;
    VisualElement overlay;
    Label overlayTitle;
    Label overlayBody;

    State state = State.Ready;
    int lane = 1;
    // Lane position the puck is drawn at, easing toward `lane`.
    float playerLane = 1;
    float lean;
    float jumpLeft;
    float speed = START_SPEED;
    float distance;
    int coins;
    float spawnIn;
    float lastTime = -1;
    float flash;
    float shake;
    float clock;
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
        scoreLabel = Ui.Label(Math.Max(0, shownScore).ToString(), 22, Ui.Text, FontStyle.Bold);
        scoreLabel.style.overflow = Overflow.Visible;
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
        field.style.backgroundColor = Fog;
        field.style.backgroundImage = new StyleBackground(Backdrop());
        field.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
        Root.Add(field);
        // Drawn in a child so the field's rounded clip applies to the projected shapes.
        canvas = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        canvas.generateVisualContent += Draw;
        field.Add(canvas);

        overlay = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        overlay.style.alignItems = Align.Center;
        overlay.style.justifyContent = Justify.Center;
        overlay.style.backgroundColor = new Color(0.03f, 0.04f, 0.1f, 0.6f);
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
        drawnOnce = false;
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
        sparks.Clear();
        lane = 1;
        playerLane = 1;
        lean = 0;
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
        clock += dt;
        if (state == State.Playing)
        {
            Step(dt);
        }
        flash = Mathf.Max(0, flash - dt * 2.5f);
        shake = Mathf.Max(0, shake - dt * 2.2f);
        StepSparks(dt);
        if (shake > 0)
        {
            float amount = 9f * shake * shake;
            field.style.translate = new Translate((float)(random.NextDouble() * 2 - 1) * amount, (float)(random.NextDouble() * 2 - 1) * amount);
        }
        else if (field.style.translate.value.x.value != 0 || field.style.translate.value.y.value != 0)
        {
            field.style.translate = new Translate(0, 0);
        }
        // Only redraw while something moves.
        if (state == State.Playing || flash > 0 || shake > 0 || sparks.Count > 0 || !drawnOnce)
        {
            drawnOnce = true;
            canvas.MarkDirtyRepaint();
        }
    }

    void Step(float dt)
    {
        float height = field.resolvedStyle.height;
        if (float.IsNaN(height) || height <= 0)
        {
            return;
        }
        speed = Mathf.Min(MAX_SPEED, speed + 9f * dt);
        float move = speed * dt;
        distance += move;
        jumpLeft = Mathf.Max(0, jumpLeft - dt);

        float before = playerLane;
        playerLane = Mathf.Lerp(playerLane, lane, 1f - Mathf.Exp(-18f * dt));
        // Lean into the turn, settling back when the puck arrives.
        float velocity = dt > 0 ? (playerLane - before) / dt : 0;
        lean = Mathf.Lerp(lean, Mathf.Clamp(velocity / 8f, -1f, 1f), 1f - Mathf.Exp(-20f * dt));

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
                    CoinBurst();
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
        shake = 1f;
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

    // Gold sparks and a "+10" where the puck picked the coin up.
    void CoinBurst()
    {
        Rect r = field.contentRect;
        Vector2 at = new Vector2(PlayerScreenX(r.width), r.height * PLAYER_ROW - 22);
        for (int i = 0; i < 7; i++)
        {
            float angle = (float)(random.NextDouble() * Math.PI * 2);
            float power = 50f + (float)random.NextDouble() * 70f;
            sparks.Add(new Spark
            {
                Position = at,
                Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) - 0.8f) * power,
                Life = 0.5f,
                Color = i % 2 == 0 ? CoinColor : Color.white,
            });
        }
        Paint.Popup(field, "+10", at, CoinColor, 15);
        Paint.Bump(scoreLabel);
    }

    void StepSparks(float dt)
    {
        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            Spark s = sparks[i];
            s.Life -= dt;
            if (s.Life <= 0)
            {
                sparks.RemoveAt(i);
                continue;
            }
            s.Velocity.y += 260f * dt;
            s.Position += s.Velocity * dt;
            sparks[i] = s;
        }
    }

    // ---- Projection ----
    // World x is in pixels at the puck's depth (lane centers at -1, 0, +1 lane widths); depth z is
    // simulation pixels ahead of the puck. Scale falls off as focal / (focal + z).

    float w;
    float h;
    float cx;
    float horizonY;
    float playerRowY;
    float focal;
    float laneWidth;
    float roadHalf;

    void SetupCamera(Rect r)
    {
        w = r.width;
        h = r.height;
        cx = w / 2f;
        horizonY = h * HORIZON;
        playerRowY = h * PLAYER_ROW;
        focal = h * FOCAL;
        laneWidth = w * 0.3f;
        roadHalf = w * 0.47f;
    }

    float ScaleAt(float z) => focal / (focal + z);

    float DepthAt(float scale) => focal / scale - focal;

    float GroundY(float scale) => horizonY + (playerRowY - horizonY) * scale;

    Vector2 At(float worldX, float scale, float lift = 0) => new Vector2(cx + worldX * scale, GroundY(scale) - lift * scale);

    float PlayerScreenX(float width) => width / 2f + (playerLane - 1) * width * 0.3f;

    // Far things fade into the arena haze.
    static Color Fogged(Color c, float scale)
    {
        float f = Mathf.Clamp01(1f - scale);
        return Color.Lerp(c, Fog, f * f * 0.95f);
    }

    // ---- Drawing ----

    void Draw(MeshGenerationContext context)
    {
        Painter2D p = context.painter2D;
        Rect r = canvas.contentRect;
        if (r.width <= 0 || r.height <= 0)
        {
            return;
        }
        SetupCamera(r);
        float simPlayerY = h * 0.82f;

        DrawGround(p);
        DrawBoards(p);

        // Far to near, so closer things cover farther ones; the puck goes in at depth 0.
        drawOrder.Clear();
        foreach (Thing t in things)
        {
            if (!t.Taken)
            {
                drawOrder.Add(t);
            }
        }
        drawOrder.Sort((a, b) => a.Y.CompareTo(b.Y));
        bool playerDrawn = false;
        foreach (Thing t in drawOrder)
        {
            float z = simPlayerY - t.Y;
            if (!playerDrawn && z < 0)
            {
                DrawPlayer(p);
                playerDrawn = true;
            }
            DrawThing(p, t, z);
        }
        if (!playerDrawn)
        {
            DrawPlayer(p);
        }

        foreach (Spark s in sparks)
        {
            p.fillColor = Paint.Alpha(s.Color, Mathf.Clamp01(s.Life * 2.5f));
            Paint.Circle(p, s.Position, 1.5f + s.Life * 3f);
            p.Fill();
        }

        if (flash > 0)
        {
            // White on impact, fading through red.
            Color tint = Color.Lerp(new Color(1, 0.25f, 0.3f, 0), new Color(1, 0.9f, 0.9f, 0), Mathf.Clamp01((flash - 0.7f) / 0.3f));
            tint.a = 0.5f * flash;
            p.fillColor = tint;
            Paint.RoundRect(p, 0, 0, w, h, 0);
            p.Fill();
        }
    }

    void DrawGround(Painter2D p)
    {
        float bottomScale = (h - horizonY) / (playerRowY - horizonY);
        float nearZ = DepthAt(bottomScale);
        float farZ = DepthAt(0.07f);

        // The whole corridor in haze color first, so the far end meets the horizon cleanly.
        Paint.FillQuad(p, Fog, At(-roadHalf, bottomScale), At(roadHalf, bottomScale), new Vector2(cx + 0.5f, horizonY), new Vector2(cx - 0.5f, horizonY));

        // Ice bands, alternating shades, scrolling toward the camera.
        float offset = distance % SEGMENT;
        int index = Mathf.FloorToInt(distance / SEGMENT);
        for (int k = -1; ; k++)
        {
            float z0 = k * SEGMENT - offset;
            float z1 = z0 + SEGMENT;
            if (z0 > farZ)
            {
                break;
            }
            if (z1 < nearZ)
            {
                continue;
            }
            float s0 = ScaleAt(Mathf.Max(z0, nearZ));
            float s1 = ScaleAt(z1);
            Color c = (index + k) % 2 == 0 ? IceNear : IceAlt;
            Paint.FillQuad(p, Fogged(c, (s0 + s1) / 2), At(-roadHalf, s0), At(roadHalf, s0), At(roadHalf, s1), At(-roadHalf, s1));
        }

        // Dashed lane dividers.
        float dashZ = DepthAt(0.18f);
        for (int k = -1; ; k++)
        {
            float z0 = k * SEGMENT - offset;
            if (z0 > dashZ)
            {
                break;
            }
            float z1 = z0 + SEGMENT * 0.5f;
            if (z1 < nearZ)
            {
                continue;
            }
            float s0 = ScaleAt(Mathf.Max(z0, nearZ));
            float s1 = ScaleAt(z1);
            Color c = Fogged(LaneDash, (s0 + s1) / 2);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * laneWidth / 2;
                Paint.FillQuad(p, c, At(x - 1.5f, s0), At(x + 1.5f, s0), At(x + 1.5f, s1), At(x - 1.5f, s1));
            }
        }

        // Zone lines sweep past now and then: blue, red center, blue.
        float zoneOffset = distance % ZONE;
        for (int k = 0; k < 3; k++)
        {
            float center = k * ZONE - zoneOffset + ZONE * 0.5f;
            DrawCrossLine(p, center - 140, 7, BlueLine, nearZ, farZ);
            DrawCrossLine(p, center, 9, RedLine, nearZ, farZ);
            DrawCrossLine(p, center + 140, 7, BlueLine, nearZ, farZ);
        }
    }

    void DrawCrossLine(Painter2D p, float z, float thickness, Color color, float nearZ, float farZ)
    {
        if (z + thickness < nearZ || z > farZ)
        {
            return;
        }
        float s0 = ScaleAt(Mathf.Max(z, nearZ));
        float s1 = ScaleAt(z + thickness);
        Paint.FillQuad(p, Fogged(color, s0), At(-roadHalf, s0), At(roadHalf, s0), At(roadHalf, s1), At(-roadHalf, s1));
    }

    // Rink boards on both sides: panels with a kick plate, a rail and glass above.
    void DrawBoards(Painter2D p)
    {
        float boardHeight = h * 0.075f;
        float glassHeight = h * 0.11f;
        float bottomScale = (h - horizonY) / (playerRowY - horizonY) * 1.15f;
        float nearZ = DepthAt(bottomScale);
        float farZ = DepthAt(0.07f);
        float offset = distance % SEGMENT;
        int index = Mathf.FloorToInt(distance / SEGMENT);

        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * roadHalf;
            // Glass: one translucent sheet, brightest near the camera.
            p.fillColor = new Color(0.75f, 0.85f, 1f, 0.16f);
            Paint.Quad(p, At(x, bottomScale, boardHeight), At(x, 0.07f, boardHeight), At(x, 0.07f, boardHeight + glassHeight), At(x, bottomScale, boardHeight + glassHeight));
            p.Fill();
        }

        for (int k = -1; ; k++)
        {
            float z0 = k * SEGMENT - offset;
            float z1 = z0 + SEGMENT;
            if (z0 > farZ)
            {
                break;
            }
            if (z1 < nearZ)
            {
                continue;
            }
            float s0 = ScaleAt(Mathf.Max(z0, nearZ));
            float s1 = ScaleAt(z1);
            float mid = (s0 + s1) / 2;
            int panel = index + k;
            // Every fourth panel is an ad in a team color.
            Color face = panel % 4 == 0 ? Ads[(panel / 4 % Ads.Length + Ads.Length) % Ads.Length] : panel % 2 == 0 ? Board : BoardShade;
            Color fogFace = Fogged(face, mid);
            Color fogKick = Fogged(KickPlate, mid);
            Color fogRail = Fogged(Rail, mid);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * roadHalf;
                Paint.FillQuad(p, fogFace, At(x, s0), At(x, s1), At(x, s1, boardHeight), At(x, s0, boardHeight));
                Paint.FillQuad(p, fogKick, At(x, s0), At(x, s1), At(x, s1, boardHeight * 0.18f), At(x, s0, boardHeight * 0.18f));
                Paint.FillQuad(p, fogRail, At(x, s0, boardHeight * 0.9f), At(x, s1, boardHeight * 0.9f), At(x, s1, boardHeight * 1.06f), At(x, s0, boardHeight * 1.06f));
            }
        }
    }

    void DrawThing(Painter2D p, Thing t, float z)
    {
        float scale = ScaleAt(z);
        // Behind the camera, or too close to be worth drawing.
        if (focal + z <= focal * 0.35f)
        {
            return;
        }
        float x = (t.Lane - 1) * laneWidth;
        // Pop in out of the haze rather than appearing at full strength.
        float fade = Mathf.Clamp01((scale - 0.2f) / 0.12f);
        if (fade <= 0)
        {
            return;
        }
        float half = laneWidth * 0.4f;
        switch (t.Kind)
        {
            case Kind.Coin:
                {
                    float r = 11f;
                    float lift = h * 0.045f + 3f * Mathf.Sin(clock * 5f + t.Y * 0.05f);
                    Shadow(p, x, scale, r * 0.9f, 0.22f * fade);
                    // Spinning: the face narrows to its edge and back.
                    float spin = Mathf.Abs(Mathf.Cos(clock * 4f + t.Y * 0.03f));
                    Vector2 c = At(x, scale, lift);
                    float rx = Mathf.Max(0.18f, spin) * r * scale;
                    float ry = r * scale;
                    p.fillColor = Paint.Alpha(Fogged(CoinEdge, scale), fade);
                    Paint.Ellipse(p, c + new Vector2(1.6f * scale, 0), rx + 0.8f * scale, ry);
                    p.Fill();
                    p.fillColor = Paint.Alpha(Fogged(CoinColor, scale), fade);
                    Paint.Ellipse(p, c, rx, ry);
                    p.Fill();
                    p.fillColor = new Color(1, 1, 1, 0.6f * fade * spin);
                    Paint.Ellipse(p, c + new Vector2(-rx * 0.35f, -ry * 0.35f), rx * 0.25f, ry * 0.25f);
                    p.Fill();
                    break;
                }
            case Kind.Low:
                {
                    Shadow(p, x, scale, half * 1.05f, 0.25f * fade);
                    Block(p, x - half, x + half, z, 10f, h * 0.035f, LowColor, scale, fade);
                    // Hazard stripes across the front face.
                    float height = h * 0.035f;
                    Color dark = Paint.Alpha(Fogged(new Color(0.18f, 0.1f, 0.06f, 1f), scale), fade);
                    for (int i = 0; i < 5; i++)
                    {
                        float a = x - half + (i * 2 + 0.5f) * half / 5f;
                        float b = a + half / 5f;
                        Paint.FillQuad(p, dark, At(a, scale), At(b, scale), At(b + half / 10f, scale, height), At(a + half / 10f, scale, height));
                    }
                    break;
                }
            case Kind.Wall:
                {
                    float height = h * 0.11f;
                    Shadow(p, x, scale, half * 1.1f, 0.3f * fade);
                    Block(p, x - half, x + half, z, 16f, height, WallColor, scale, fade);
                    // A white band and a darker base give the face some detail.
                    Color band = Paint.Alpha(Fogged(new Color(1f, 0.92f, 0.94f, 1f), scale), fade);
                    Paint.FillQuad(p, band, At(x - half, scale, height * 0.55f), At(x + half, scale, height * 0.55f), At(x + half, scale, height * 0.7f), At(x - half, scale, height * 0.7f));
                    Color foot = Paint.Alpha(Fogged(new Color(0.55f, 0.08f, 0.16f, 1f), scale), fade);
                    Paint.FillQuad(p, foot, At(x - half, scale), At(x + half, scale), At(x + half, scale, height * 0.12f), At(x - half, scale, height * 0.12f));
                    break;
                }
        }
    }

    // A box from x0 to x1, its front face at depth z, with a lit top and a shaded side when visible.
    void Block(Painter2D p, float x0, float x1, float z, float depth, float height, Color color, float scale, float fade)
    {
        float back = ScaleAt(z + depth);
        Color top = Paint.Alpha(Fogged(Color.Lerp(color, Color.white, 0.35f), scale), fade);
        Color side = Paint.Alpha(Fogged(Color.Lerp(color, Color.black, 0.35f), scale), fade);
        Color front = Paint.Alpha(Fogged(color, scale), fade);
        // The inner side faces the camera when the box sits off to one side.
        if (x1 < 0)
        {
            Paint.FillQuad(p, side, At(x1, scale), At(x1, back), At(x1, back, height), At(x1, scale, height));
        }
        else if (x0 > 0)
        {
            Paint.FillQuad(p, side, At(x0, scale), At(x0, back), At(x0, back, height), At(x0, scale, height));
        }
        Paint.FillQuad(p, top, At(x0, scale, height), At(x1, scale, height), At(x1, back, height), At(x0, back, height));
        Paint.FillQuad(p, front, At(x0, scale), At(x1, scale), At(x1, scale, height), At(x0, scale, height));
    }

    void Shadow(Painter2D p, float x, float scale, float radius, float alpha)
    {
        p.fillColor = new Color(0.05f, 0.08f, 0.2f, alpha);
        Paint.Ellipse(p, At(x, scale) + new Vector2(2f * scale, 1f * scale), radius * scale, radius * 0.3f * scale);
        p.Fill();
    }

    // A puck: a short cylinder seen from behind and above, with a blue under-glow.
    void DrawPlayer(Painter2D p)
    {
        float jump = jumpLeft > 0 ? Mathf.Sin(Mathf.PI * (1f - jumpLeft / JUMP_SECONDS)) : 0f;
        float x = PlayerScreenX(w);
        float ground = playerRowY;
        float rx = 20f;
        float ry = 8.5f;
        float thickness = 10f;
        float lift = jump * h * 0.13f;

        // Glow on the ice and a shadow that shrinks and fades as the puck rises.
        p.fillColor = new Color(Glow.r, Glow.g, Glow.b, 0.28f * (1f - 0.5f * jump));
        Paint.Ellipse(p, new Vector2(x, ground + 1), rx + 10, ry + 5);
        p.Fill();
        p.fillColor = new Color(0.03f, 0.05f, 0.15f, 0.45f * (1f - 0.6f * jump));
        Paint.Ellipse(p, new Vector2(x + 2 + 6 * jump, ground + 2), rx * (1f - 0.3f * jump), ry * (1f - 0.3f * jump));
        p.Fill();

        // Speed streaks trailing toward the camera.
        if (state == State.Playing)
        {
            float streak = Mathf.InverseLerp(START_SPEED, MAX_SPEED, speed);
            for (int i = 1; i <= 2; i++)
            {
                p.fillColor = new Color(0.08f, 0.1f, 0.14f, (0.16f + 0.1f * streak) / i);
                Paint.Ellipse(p, new Vector2(x - lean * 6 * i, ground - lift - thickness / 2 + i * (5f + 4f * streak)), rx * (1f + 0.06f * i), ry);
                p.Fill();
            }
        }

        float bottom = ground - lift;
        float topY = bottom - thickness;
        // Leaning tips the top face sideways a little.
        float topX = x + lean * 4f;
        Color side = new Color(0.07f, 0.075f, 0.09f, 1f);
        p.fillColor = side;
        Paint.Ellipse(p, new Vector2(x, bottom), rx, ry);
        p.Fill();
        Paint.FillQuad(p, side, new Vector2(x - rx, bottom), new Vector2(x + rx, bottom), new Vector2(topX + rx, topY), new Vector2(topX - rx, topY));
        // Grip ridges on the side band.
        p.strokeColor = new Color(1, 1, 1, 0.08f);
        p.lineWidth = 1f;
        for (int i = -3; i <= 3; i++)
        {
            float gx = x + i * rx * 0.28f;
            p.BeginPath();
            p.MoveTo(new Vector2(gx, bottom + ry * 0.7f * Mathf.Sqrt(1f - Mathf.Pow(i * 0.28f, 2)) - 1));
            p.LineTo(new Vector2(gx + lean * 4f, topY + 2));
            p.Stroke();
        }
        p.fillColor = new Color(0.17f, 0.18f, 0.21f, 1f);
        Paint.Ellipse(p, new Vector2(topX, topY), rx, ry);
        p.Fill();
        // Rim light and a small logo ring.
        p.strokeColor = Glow;
        p.lineWidth = 1.6f;
        Paint.Ellipse(p, new Vector2(topX, topY), rx, ry);
        p.Stroke();
        p.strokeColor = new Color(Glow.r, Glow.g, Glow.b, 0.5f);
        p.lineWidth = 1.2f;
        Paint.Ellipse(p, new Vector2(topX, topY), rx * 0.45f, ry * 0.45f);
        p.Stroke();
        p.fillColor = new Color(1, 1, 1, 0.18f);
        Paint.Ellipse(p, new Vector2(topX - rx * 0.35f, topY - ry * 0.3f), rx * 0.3f, ry * 0.25f);
        p.Fill();
    }

    // Arena backdrop: dark rafters with lights and a jumbotron, then tiers of crowd.
    static Texture2D Backdrop()
    {
        if (backdrop != null)
        {
            return backdrop;
        }
        const int width = 96;
        const int height = 192;
        backdrop = new Texture2D(width, height, TextureFormat.RGBA32, false);
        backdrop.wrapMode = TextureWrapMode.Clamp;
        backdrop.filterMode = FilterMode.Bilinear;
        backdrop.hideFlags = HideFlags.HideAndDontSave;
        System.Random seeded = new System.Random(7);
        Color[] jerseys =
        {
            new Color(0.85f, 0.2f, 0.25f, 1f),
            new Color(0.2f, 0.4f, 0.9f, 1f),
            new Color(0.92f, 0.92f, 0.95f, 1f),
            new Color(1f, 0.78f, 0.2f, 1f),
            new Color(0.15f, 0.15f, 0.2f, 1f),
        };
        Color top = new Color(0.03f, 0.04f, 0.1f, 1f);
        Color rafters = new Color(0.09f, 0.1f, 0.22f, 1f);
        Color stands = new Color(0.1f, 0.11f, 0.22f, 1f);
        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            // v runs 0 at the top to 1 at the bottom.
            float v = 1f - (y + 0.5f) / height;
            for (int x = 0; x < width; x++)
            {
                float u = (x + 0.5f) / width;
                Color c;
                if (v < 0.17f)
                {
                    c = Color.Lerp(top, rafters, v / 0.17f);
                    // Hanging lights.
                    for (int i = 0; i < 3; i++)
                    {
                        float lx = 0.17f + i * 0.33f;
                        float d = new Vector2((u - lx) * 1f, (v - 0.035f) * 2f).magnitude;
                        c = Color.Lerp(c, new Color(1f, 0.95f, 0.82f, 1f), Mathf.Clamp01(1f - d / 0.11f) * 0.55f);
                    }
                    // Jumbotron in the middle.
                    if (u > 0.4f && u < 0.6f && v > 0.05f && v < 0.13f)
                    {
                        bool edge = u < 0.41f || u > 0.59f || v < 0.058f || v > 0.122f;
                        c = edge ? new Color(0.35f, 0.75f, 1f, 1f) : new Color(0.05f, 0.08f, 0.16f, 1f);
                        // Two lines of "text" on the screen.
                        bool line = (v > 0.07f && v < 0.08f && u > 0.44f && u < 0.56f) || (v > 0.095f && v < 0.105f && u > 0.46f && u < 0.54f);
                        if (!edge && line)
                        {
                            c = new Color(1f, 0.6f, 0.2f, 1f);
                        }
                    }
                }
                else
                {
                    float depth = (v - 0.17f) / 0.83f;
                    c = Color.Lerp(stands, top, depth * 0.6f);
                    // Rows of fans with aisles between tiers.
                    bool aisle = (int)((v - 0.17f) * 70f) % 5 == 4;
                    if (aisle)
                    {
                        c *= 0.7f;
                    }
                    else if (seeded.NextDouble() < 0.45)
                    {
                        Color fan = jerseys[seeded.Next(jerseys.Length)];
                        c = Color.Lerp(c, fan, 0.3f * (1f - depth * 0.6f));
                    }
                }
                // Haze along the horizon so the far end of the ice blends in.
                float haze = Mathf.Exp(-Mathf.Abs(v - HORIZON) * 22f);
                c = Color.Lerp(c, Fog, haze * 0.85f);
                c.a = 1f;
                pixels[y * width + x] = c;
            }
        }
        backdrop.SetPixels(pixels);
        backdrop.Apply();
        return backdrop;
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
