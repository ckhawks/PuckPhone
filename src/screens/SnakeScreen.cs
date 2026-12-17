using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// "Zam Snake": drive a Zamboni round the rink with the arrow keys, collect pucks, and each one
// hitches another trailer on behind. Hit the boards or your own trailers and it's over.
// Best score is kept locally only.
public class SnakeScreen : PhoneScreen
{
    enum State
    {
        Ready,
        Playing,
        Over,
    }

    struct Spark
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Life;
        public Color Color;
    }

    const int COLUMNS = 13;
    const int ROWS = 21;

    static readonly Color Arena = new Color(0.05f, 0.07f, 0.13f, 1f);
    static readonly Color Boards = new Color(0.13f, 0.25f, 0.6f, 1f);
    static readonly Color Ice = new Color(0.9f, 0.94f, 0.98f, 1f);
    static readonly Color RedLine = new Color(0.9f, 0.2f, 0.27f, 0.55f);
    static readonly Color BlueLine = new Color(0.2f, 0.4f, 0.95f, 0.5f);
    static readonly Color Crease = new Color(0.45f, 0.7f, 1f, 0.35f);
    static readonly Color TrailerA = new Color(0.23f, 0.51f, 0.96f, 1f);
    static readonly Color TrailerB = new Color(0.55f, 0.76f, 1f, 1f);
    static readonly Color Gold = new Color(1f, 0.8f, 0.2f, 1f);

    static readonly string[] Wrecks =
    {
        "The Zamboni has been impounded.",
        "Insurance will not cover that.",
        "The boards win again.",
        "Somebody call the rink manager.",
        "That's coming out of your paycheck.",
    };

    readonly System.Random random = new System.Random();
    readonly List<ZamSnake.Cell> previous = new List<ZamSnake.Cell>();
    readonly List<Spark> sparks = new List<Spark>();
    ZamSnake game;
    State state = State.Ready;
    float carry;
    float lastTime = -1;
    float clock;
    float flash;
    float shake;
    int best;
    string wreck = "";
    bool drawnOnce;

    VisualElement field;
    VisualElement canvas;
    Label scoreLabel;
    Label bestLabel;
    VisualElement overlay;
    Label overlayTitle;
    Label overlayBody;

    // Grid placement inside the canvas, set each draw.
    float cell;
    float ox;
    float oy;

    public SnakeScreen(PhoneRuntime phone) : base(phone)
    {
        best = LoadBest();
        game = new ZamSnake(COLUMNS, ROWS, random.Next());
        previous.AddRange(game.Body);
    }

    protected override void Build()
    {
        VisualElement top = Ui.Row();
        top.style.justifyContent = Justify.SpaceBetween;
        top.style.paddingLeft = 16;
        top.style.paddingRight = 16;
        top.style.paddingBottom = 6;
        scoreLabel = Ui.Label(game.Score.ToString(), 22, Ui.Text, FontStyle.Bold);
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
        field.style.backgroundColor = Arena;
        Root.Add(field);
        canvas = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        canvas.generateVisualContent += Draw;
        field.Add(canvas);

        overlay = Ui.Abs(Ui.Box(), top: 0, right: 0, bottom: 0, left: 0);
        overlay.style.alignItems = Align.Center;
        overlay.style.justifyContent = Justify.Center;
        overlay.style.backgroundColor = new Color(0.03f, 0.04f, 0.1f, 0.62f);
        overlayTitle = Ui.Label("", 26, Color.white, FontStyle.Bold);
        overlayBody = Ui.Wrapped(Ui.Label("", 12, new Color(1, 1, 1, 0.85f)));
        overlayBody.style.unityTextAlign = TextAnchor.MiddleCenter;
        overlayBody.style.marginTop = 8;
        overlayBody.style.marginLeft = 24;
        overlayBody.style.marginRight = 24;
        overlay.Add(overlayTitle);
        overlay.Add(overlayBody);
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
            overlayTitle.text = "Zam Snake";
            overlayBody.text = "Arrow keys steer the Zamboni\nGrab pucks to hitch more trailers\nDon't hit the boards or yourself\nGold pucks are worth 3\n\nEnter to start";
        }
        else if (state == State.Over)
        {
            overlayTitle.text = game.Score >= best && game.Score > 0 ? "New best!" : "Pileup!";
            overlayBody.text = $"{wreck}\n\n{game.Score} pucks  ·  best {best}\n\nEnter to go again";
        }
    }

    // ---- Input ----

    public override void Navigate(Nav direction)
    {
        if (state != State.Playing)
        {
            return;
        }
        switch (direction)
        {
            case Nav.Up:
                game.Turn(ZamSnake.Dir.Up);
                break;
            case Nav.Down:
                game.Turn(ZamSnake.Dir.Down);
                break;
            case Nav.Left:
                game.Turn(ZamSnake.Dir.Left);
                break;
            case Nav.Right:
                game.Turn(ZamSnake.Dir.Right);
                break;
        }
    }

    public override void Activate()
    {
        if (state == State.Playing)
        {
            return;
        }
        game = new ZamSnake(COLUMNS, ROWS, random.Next());
        previous.Clear();
        previous.AddRange(game.Body);
        sparks.Clear();
        carry = 0;
        scoreLabel.text = "0";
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
        if (canvas == null || canvas.panel == null)
        {
            return;
        }
        clock += dt;
        if (state == State.Playing)
        {
            carry += dt;
            while (state == State.Playing && carry >= game.Interval)
            {
                carry -= game.Interval;
                StepOnce();
            }
        }
        flash = Mathf.Max(0, flash - dt * 2.5f);
        shake = Mathf.Max(0, shake - dt * 2.2f);
        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            Spark s = sparks[i];
            s.Life -= dt;
            if (s.Life <= 0)
            {
                sparks.RemoveAt(i);
                continue;
            }
            s.Velocity *= 1f - 3f * dt;
            s.Position += s.Velocity * dt;
            sparks[i] = s;
        }
        if (shake > 0)
        {
            float amount = 8f * shake * shake;
            field.style.translate = new Translate((float)(random.NextDouble() * 2 - 1) * amount, (float)(random.NextDouble() * 2 - 1) * amount);
        }
        else if (field.style.translate.value.x.value != 0 || field.style.translate.value.y.value != 0)
        {
            field.style.translate = new Translate(0, 0);
        }
        // The golden puck pulses, so it keeps drawing while one is out even between steps.
        if (state == State.Playing || flash > 0 || shake > 0 || sparks.Count > 0 || !drawnOnce)
        {
            drawnOnce = true;
            canvas.MarkDirtyRepaint();
        }
    }

    void StepOnce()
    {
        previous.Clear();
        previous.AddRange(game.Body);
        ZamSnake.Result result = game.Step();
        switch (result)
        {
            case ZamSnake.Result.Ate:
                Phone.Audio.Receive();
                Burst(game.Body[0], Color.black, 6);
                Paint.Popup(field, "+1", CellCenter(game.Body[0]), Ui.Blue, 14);
                Paint.Bump(scoreLabel);
                scoreLabel.text = game.Score.ToString();
                break;
            case ZamSnake.Result.AteGolden:
                Phone.Audio.Receive();
                Burst(game.Body[0], Gold, 12);
                Paint.Popup(field, "+3", CellCenter(game.Body[0]), Gold, 18);
                Paint.Bump(scoreLabel, 0.4f);
                scoreLabel.text = game.Score.ToString();
                break;
            case ZamSnake.Result.Died:
                Crash();
                break;
        }
    }

    void Crash()
    {
        state = State.Over;
        flash = 1f;
        shake = 1f;
        // Freeze the drawing on the final positions.
        previous.Clear();
        previous.AddRange(game.Body);
        carry = 0;
        Phone.Audio.Hangup();
        wreck = Wrecks[random.Next(Wrecks.Length)];
        if (game.Score > best)
        {
            best = game.Score;
            SaveBest(best);
            bestLabel.text = "Best " + best;
        }
        ShowOverlay();
    }

    void Burst(ZamSnake.Cell at, Color color, int count)
    {
        Vector2 center = CellCenter(at);
        for (int i = 0; i < count; i++)
        {
            float angle = (float)(random.NextDouble() * Math.PI * 2);
            float power = 40f + (float)random.NextDouble() * 60f;
            sparks.Add(new Spark
            {
                Position = center,
                Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * power,
                Life = 0.45f,
                Color = i % 2 == 0 ? color : Color.white,
            });
        }
    }

    Vector2 CellCenter(ZamSnake.Cell c) => new Vector2(ox + (c.X + 0.5f) * cell, oy + (c.Y + 0.5f) * cell);

    // ---- Drawing ----

    void Draw(MeshGenerationContext context)
    {
        Painter2D p = context.painter2D;
        Rect r = canvas.contentRect;
        if (r.width <= 0 || r.height <= 0)
        {
            return;
        }
        cell = Mathf.Floor(Mathf.Min((r.width - 20) / COLUMNS, (r.height - 20) / ROWS));
        ox = Mathf.Round((r.width - cell * COLUMNS) / 2);
        oy = Mathf.Round((r.height - cell * ROWS) / 2);
        float gw = cell * COLUMNS;
        float gh = cell * ROWS;

        DrawRink(p, gw, gh);

        // Pucks.
        DrawPuck(p, CellCenter(game.Puck), cell * 0.32f, Color.black, new Color(0.25f, 0.26f, 0.3f, 1f));
        if (game.Golden.HasValue)
        {
            Vector2 c = CellCenter(game.Golden.Value);
            // Blinks faster as it is about to vanish.
            float urgency = game.GoldenLeft < 10 ? 14f : 6f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(clock * urgency);
            p.fillColor = new Color(Gold.r, Gold.g, Gold.b, 0.25f + 0.25f * pulse);
            Paint.Circle(p, c, cell * (0.5f + 0.12f * pulse));
            p.Fill();
            DrawPuck(p, c, cell * 0.36f, new Color(0.85f, 0.6f, 0.1f, 1f), Gold);
        }

        float t = state == State.Playing ? Mathf.Clamp01(carry / game.Interval) : 1f;
        DrawTrain(p, t);

        foreach (Spark s in sparks)
        {
            p.fillColor = Paint.Alpha(s.Color, Mathf.Clamp01(s.Life * 2.5f));
            Paint.Circle(p, s.Position, 1.5f + s.Life * 3.5f);
            p.Fill();
        }

        if (flash > 0)
        {
            p.fillColor = new Color(1, 0.3f, 0.3f, 0.45f * flash);
            Paint.RoundRect(p, 0, 0, r.width, r.height, 0);
            p.Fill();
        }
    }

    void DrawRink(Painter2D p, float gw, float gh)
    {
        float pad = 5;
        float corner = cell * 2.2f;
        p.fillColor = Boards;
        Paint.RoundRect(p, ox - pad - 3, oy - pad - 3, gw + (pad + 3) * 2, gh + (pad + 3) * 2, corner + 3);
        p.Fill();
        p.fillColor = Ice;
        Paint.RoundRect(p, ox - pad, oy - pad, gw + pad * 2, gh + pad * 2, corner);
        p.Fill();

        float cx = ox + gw / 2;
        float cy = oy + gh / 2;
        // Center red line, two blue lines, a center circle and the goal ends.
        Line(p, cy, 3, RedLine, gw);
        Line(p, oy + gh / 3, 4, BlueLine, gw);
        Line(p, oy + gh * 2 / 3, 4, BlueLine, gw);
        p.strokeColor = BlueLine;
        p.lineWidth = 2;
        Paint.Circle(p, new Vector2(cx, cy), cell * 2.2f);
        p.Stroke();
        p.fillColor = BlueLine;
        Paint.Circle(p, new Vector2(cx, cy), 3);
        p.Fill();
        for (int end = 0; end < 2; end++)
        {
            float goalY = end == 0 ? oy + cell * 1.2f : oy + gh - cell * 1.2f;
            Line(p, goalY, 1.5f, RedLine, gw);
            float dir = end == 0 ? 1 : -1;
            p.fillColor = Crease;
            p.BeginPath();
            p.Arc(new Vector2(cx, goalY), cell * 1.1f, Angle.Degrees(end == 0 ? 0 : 180), Angle.Degrees(end == 0 ? 180 : 360));
            p.ClosePath();
            p.Fill();
            // The net sits behind the goal line.
            p.fillColor = new Color(0.85f, 0.2f, 0.25f, 0.7f);
            Paint.RoundRect(p, cx - cell * 0.6f, end == 0 ? goalY - cell * 0.5f : goalY, cell * 1.2f, cell * 0.5f, 2);
            p.Fill();
            // Faceoff dots in each end.
            p.fillColor = RedLine;
            Paint.Circle(p, new Vector2(ox + gw * 0.25f, goalY + dir * cell * 3), 2.5f);
            p.Fill();
            Paint.Circle(p, new Vector2(ox + gw * 0.75f, goalY + dir * cell * 3), 2.5f);
            p.Fill();
        }
    }

    void Line(Painter2D p, float y, float thickness, Color color, float gw)
    {
        p.fillColor = color;
        Paint.RoundRect(p, ox - 5, y - thickness / 2, gw + 10, thickness, 0);
        p.Fill();
    }

    static void DrawPuck(Painter2D p, Vector2 c, float r, Color side, Color top)
    {
        p.fillColor = new Color(0.1f, 0.15f, 0.3f, 0.2f);
        Paint.Ellipse(p, c + new Vector2(1.5f, r * 0.7f), r * 1.05f, r * 0.5f);
        p.Fill();
        p.fillColor = side;
        Paint.Ellipse(p, c + new Vector2(0, r * 0.3f), r, r * 0.6f);
        p.Fill();
        Paint.RoundRect(p, c.x - r, c.y - r * 0.15f, r * 2, r * 0.45f, 0);
        p.Fill();
        p.fillColor = top;
        Paint.Ellipse(p, c - new Vector2(0, r * 0.15f), r, r * 0.6f);
        p.Fill();
    }

    Vector2 Lerped(int index, float t)
    {
        ZamSnake.Cell now = game.Body[index];
        // A new trailer appears where the last one was.
        ZamSnake.Cell before = index < previous.Count ? previous[index] : previous[previous.Count - 1];
        return Vector2.Lerp(CellCenter(before), CellCenter(now), t);
    }

    void DrawTrain(Painter2D p, float t)
    {
        int count = game.Body.Count;
        // Hitches first, so the trailers sit on top of them.
        p.strokeColor = new Color(0.15f, 0.2f, 0.35f, 0.8f);
        p.lineWidth = 2.5f;
        p.BeginPath();
        p.MoveTo(Lerped(0, t));
        for (int i = 1; i < count; i++)
        {
            p.LineTo(Lerped(i, t));
        }
        p.Stroke();

        float size = cell * 0.78f;
        for (int i = count - 1; i >= 1; i--)
        {
            Vector2 c = Lerped(i, t);
            p.fillColor = new Color(0.1f, 0.15f, 0.3f, 0.2f);
            Paint.RoundRect(p, c.x - size / 2 + 1.5f, c.y - size / 2 + 2.5f, size, size, 4);
            p.Fill();
            p.fillColor = i % 2 == 0 ? TrailerA : TrailerB;
            Paint.RoundRect(p, c.x - size / 2, c.y - size / 2, size, size, 4);
            p.Fill();
            // Each trailer carries the puck that earned it.
            p.fillColor = new Color(0.08f, 0.08f, 0.1f, 1f);
            Paint.Ellipse(p, c, size * 0.22f, size * 0.15f);
            p.Fill();
        }
        DrawZamboni(p, Lerped(0, t));
    }

    // The head, drawn in its own frame: forward is the heading.
    void DrawZamboni(Painter2D p, Vector2 c)
    {
        ZamSnake.Cell o = ZamSnake.Offset(game.Heading);
        Vector2 f = new Vector2(o.X, o.Y);
        Vector2 side = new Vector2(-f.y, f.x);
        float s = cell;
        Vector2 P(float forward, float across) => c + f * forward * s + side * across * s;

        p.fillColor = new Color(0.1f, 0.15f, 0.3f, 0.25f);
        Paint.Quad(p, P(-0.5f, -0.45f) + new Vector2(2, 3), P(0.5f, -0.45f) + new Vector2(2, 3), P(0.5f, 0.45f) + new Vector2(2, 3), P(-0.5f, 0.45f) + new Vector2(2, 3));
        p.Fill();
        // Blade across the front.
        Paint.FillQuad(p, new Color(0.45f, 0.48f, 0.55f, 1f), P(0.42f, -0.52f), P(0.62f, -0.52f), P(0.62f, 0.52f), P(0.42f, 0.52f));
        // Body.
        Paint.FillQuad(p, new Color(0.12f, 0.6f, 0.75f, 1f), P(-0.5f, -0.45f), P(0.48f, -0.45f), P(0.48f, 0.45f), P(-0.5f, 0.45f));
        Paint.FillQuad(p, new Color(0.95f, 0.97f, 1f, 1f), P(0.05f, -0.38f), P(0.42f, -0.38f), P(0.42f, 0.38f), P(0.05f, 0.38f));
        // Cab at the back with a window facing forward.
        Paint.FillQuad(p, new Color(0.08f, 0.42f, 0.55f, 1f), P(-0.45f, -0.34f), P(0f, -0.34f), P(0f, 0.34f), P(-0.45f, 0.34f));
        Paint.FillQuad(p, new Color(0.6f, 0.85f, 1f, 1f), P(-0.12f, -0.28f), P(-0.02f, -0.28f), P(-0.02f, 0.28f), P(-0.12f, 0.28f));
        // Orange beacon on the roof, blinking.
        float blink = Mathf.Sin(clock * 10f) > 0 ? 1f : 0.35f;
        p.fillColor = new Color(1f, 0.55f, 0.1f, blink);
        Paint.Circle(p, P(-0.28f, 0f), s * 0.1f);
        p.Fill();
        if (blink > 0.5f)
        {
            p.fillColor = new Color(1f, 0.55f, 0.1f, 0.25f);
            Paint.Circle(p, P(-0.28f, 0f), s * 0.26f);
            p.Fill();
        }
    }

    // ---- Best score ----

    static string BestPath => Path.Combine(PhoneConfig.Directory, "zam-snake-best.txt");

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
            Plugin.LogError($"Could not save Zam Snake best: {e.Message}");
        }
    }
}
