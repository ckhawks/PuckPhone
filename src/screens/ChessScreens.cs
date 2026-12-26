using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// The game against the computer, kept on disk so it survives closing the app or the game.
public class ChessAiSave
{
    public ChessLevel Level = ChessLevel.Medium;
    public int MyColor = Pc.White;
    public List<string> Moves = new List<string>();

    static ChessAiSave current;
    static bool loaded;

    public static void Reset()
    {
        current = null;
        loaded = false;
    }

    static string FilePath => Path.Combine(PhoneConfig.Directory, "chess-ai.txt");

    // The saved game, or null when there is none.
    public static ChessAiSave Current
    {
        get
        {
            if (!loaded)
            {
                loaded = true;
                current = Load();
            }
            return current;
        }
    }

    public static ChessAiSave Start(ChessLevel level, int myColor)
    {
        loaded = true;
        current = new ChessAiSave { Level = level, MyColor = myColor };
        current.Save();
        return current;
    }

    // One line: "Medium w e2e4 e7e5 ...".
    static ChessAiSave Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }
            string[] parts = File.ReadAllText(FilePath).Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !Enum.TryParse(parts[0], out ChessLevel level))
            {
                return null;
            }
            return new ChessAiSave
            {
                Level = level,
                MyColor = parts[1] == "b" ? Pc.Black : Pc.White,
                Moves = parts.Skip(2).ToList(),
            };
        }
        catch
        {
            return null;
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(PhoneConfig.Directory);
            File.WriteAllText(FilePath, $"{Level} {(MyColor == Pc.Black ? "b" : "w")} {string.Join(" ", Moves)}".Trim());
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not save the chess game: {e.Message}");
        }
    }
}

public class ChessLobbyScreen : PhoneScreen
{
    // 0 white, 1 black, 2 random. Remembered while the game runs.
    static int playAs;

    public ChessLobbyScreen(PhoneRuntime phone) : base(phone)
    {
        // The welcome list may be stale after a long session; this one is cheap.
        Phone.Send(new Newtonsoft.Json.Linq.JObject { ["type"] = "chess_list" });
    }

    protected override void Build()
    {
        Header("Chess");
        List();

        ChessAiSave save = ChessAiSave.Current;
        if (save != null && save.Moves.Count > 0)
        {
            Board board = new Board();
            foreach (string uci in save.Moves)
            {
                if (!board.TryPlayUci(uci))
                {
                    break;
                }
            }
            if (board.Status() == GameStatus.Ongoing)
            {
                string turn = board.Side == save.MyColor ? "your move" : "its move";
                ListRow(ChessPieces.Icon(Pc.King | save.MyColor, 34), "Resume vs Computer", $"{ChessAi.LevelName(save.Level)}  ·  move {board.Fullmove}  ·  {turn}", "", () => View.Push(new ChessBoardScreen(Phone, save)), "resume");
            }
        }

        SectionLabel("Play the computer");
        Level(ChessLevel.Easy, "Easy", "Plays loose and loves a capture");
        Level(ChessLevel.Medium, "Medium", "Looks a couple of moves ahead");
        Level(ChessLevel.Hard, "Hard", "Searches deep and plays to win");
        string[] colors = { "White", "Black", "Random" };
        ChoiceRow(ChessPieces.Icon(playAs == 1 ? Pc.Pawn | Pc.Black : Pc.Pawn, 34), "Play as", null, colors[playAs], playAs, colors.Length, i =>
        {
            playAs = i;
            Rebuild();
        }, "color", wrap: true);

        SectionLabel("Friends");
        VisualElement plus = Ui.Box();
        Ui.Size(plus, 34, 34);
        Ui.Radius(plus, 17);
        plus.style.backgroundColor = Ui.SurfaceRaised;
        plus.style.alignItems = Align.Center;
        plus.style.justifyContent = Justify.Center;
        plus.Add(Icons.Make(Glyph.Plus, 18, Ui.Blue));
        ListRow(plus, "Challenge a contact", Data.Connected ? "Moves are saved, play whenever you both can" : "No service", "", () => View.Push(new ChessPickScreen(Phone)), "challenge");

        List<ChessGameInfo> games = ChessNet.Ordered(Data.MySteamId);
        if (games.Count > 0)
        {
            SectionLabel("Your games");
        }
        foreach (ChessGameInfo game in games)
        {
            Contact opponent = Data.Contacts.TryGetValue(game.Opponent.SteamId, out Contact known) ? known : game.Opponent;
            string moveText = game.Moves.Count == 0 ? "no moves yet" : $"move {game.Moves.Count / 2 + 1}";
            VisualElement row = ListRow(Ui.Avatar(opponent.SteamId, opponent.Name, 34), opponent.Name, $"{game.Outcome(Data.MySteamId)}  ·  {moveText}", game.UpdatedAt > 0 ? Contact.Ago(game.UpdatedAt) : "", () => View.Push(new ChessBoardScreen(Phone, game.Id)), "game:" + game.Id);
            if (game.MyTurn(Data.MySteamId) && LastSubtitle != null)
            {
                LastSubtitle.style.color = Ui.Green;
            }
        }
    }

    void Level(ChessLevel level, string name, string blurb)
    {
        ListRow(LevelBadge(level), name, blurb, "", () =>
        {
            int color = playAs == 0 ? Pc.White : playAs == 1 ? Pc.Black : (UnityEngine.Random.value < 0.5f ? Pc.White : Pc.Black);
            View.Push(new ChessBoardScreen(Phone, ChessAiSave.Start(level, color)));
        }, "level:" + name);
    }

    static VisualElement LevelBadge(ChessLevel level)
    {
        Color[] colors = { Ui.Green, Ui.Amber, Ui.Red };
        VisualElement badge = Ui.Box();
        Ui.Size(badge, 34, 34);
        Ui.Radius(badge, 10);
        badge.style.backgroundColor = new Color(colors[(int)level].r, colors[(int)level].g, colors[(int)level].b, 0.18f);
        badge.style.alignItems = Align.Center;
        badge.style.justifyContent = Justify.Center;
        badge.Add(ChessPieces.Icon(level == ChessLevel.Easy ? Pc.Pawn : level == ChessLevel.Medium ? Pc.Knight : Pc.Queen, 26));
        return badge;
    }
}

public class ChessPickScreen : PhoneScreen
{
    public ChessPickScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        Header("Challenge");
        ErrorLine();
        List();
        List<Contact> contacts = Data.Contacts.Values
            .Where(c => !c.SteamId.StartsWith("bot-"))
            .OrderByDescending(c => c.Online)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (contacts.Count == 0)
        {
            Empty("Add someone in Contacts first. Chess games are between contacts.");
            return;
        }
        foreach (Contact contact in contacts)
        {
            VisualElement avatar = Ui.Avatar(contact.SteamId, contact.Name, 36);
            Ui.AddStatusDot(avatar, contact, 11);
            int playing = ChessNet.Games.Values.Count(g => g.Active && g.Opponent.SteamId == contact.SteamId);
            string sub = playing > 0 ? $"{playing} game{(playing == 1 ? "" : "s")} going  ·  {contact.Presence()}" : contact.Presence();
            ListRow(avatar, contact.Name, sub, "", () =>
            {
                if (ChessNet.Challenge(Phone, contact.SteamId))
                {
                    Phone.Audio.Send();
                    View.Pop();
                }
            }, "pick:" + contact.SteamId);
        }
    }
}

// One game on the board, against the computer or a contact. Arrows move a cursor over the
// board, Enter picks a piece and then its square, Backspace drops the pick. Down from the
// bottom row reaches the buttons under the board.
public class ChessBoardScreen : PhoneScreen
{
    static readonly Color Light = new Color(0.93f, 0.87f, 0.77f, 1f);
    static readonly Color Dark = new Color(0.69f, 0.52f, 0.38f, 1f);
    static readonly Color LastMoveTint = new Color(1f, 0.86f, 0.2f, 0.42f);
    static readonly Color SelectedTint = new Color(0.33f, 0.75f, 0.42f, 0.55f);
    static readonly Color DotColor = new Color(0.1f, 0.1f, 0.12f, 0.26f);
    static readonly int[] material = { 0, 1, 3, 3, 5, 9, 0 };

    readonly string gameId;
    readonly ChessAiSave save;
    bool VsAi => save != null;

    Board board = new Board();
    readonly List<string> applied = new List<string>();
    List<string> sans = new List<string>();
    List<Move> legal = new List<Move>();
    GameStatus status = GameStatus.Ongoing;
    int myColor = Pc.White;
    bool desync;

    int cursor;
    int selected = -1;
    // Open while choosing what to promote to.
    List<Move> promoChoices;
    int promoIndex;
    bool onButtons;
    int buttonIndex;
    string confirming = "";
    float confirmUntil;

    Task<Move> thinking;
    volatile bool cancelThinking;
    float thinkStarted;
    int thinkPly;
    readonly System.Random random = new System.Random();

    VisualElement boardElement;
    Label topInfo;
    Label bottomInfo;
    Label statusLabel;
    Label movesLabel;
    readonly List<(VisualElement pill, Label label, string id)> pills = new List<(VisualElement, Label, string)>();

    public ChessBoardScreen(PhoneRuntime phone, string gameId) : base(phone)
    {
        this.gameId = gameId;
        // Apply skips work when the move list is unchanged, which a fresh game always is.
        PositionChanged();
        SyncOnline();
        cursor = myColor == Pc.White ? 12 : 52;
    }

    public ChessBoardScreen(PhoneRuntime phone, ChessAiSave save) : base(phone)
    {
        this.save = save;
        myColor = save.MyColor;
        List<string> replay = new List<string>(save.Moves);
        PositionChanged();
        Apply(replay, null);
        cursor = myColor == Pc.White ? 12 : 52;
    }

    ChessGameInfo Game => gameId != null && ChessNet.Games.TryGetValue(gameId, out ChessGameInfo game) ? game : null;

    // ---- Position ----

    void SyncOnline()
    {
        ChessGameInfo game = Game;
        if (game == null)
        {
            return;
        }
        myColor = game.IAmWhite(Data.MySteamId) ? Pc.White : Pc.Black;
        List<string> moves = new List<string>(game.Moves);
        List<string> names = new List<string>(game.Sans);
        if (ChessNet.PendingMoves.TryGetValue(game.Id, out var pending))
        {
            if (pending.ply == moves.Count && game.Active)
            {
                moves.Add(pending.uci);
                names.Add(pending.san);
            }
            else
            {
                ChessNet.PendingMoves.Remove(game.Id);
            }
        }
        Apply(moves, names);
    }

    // Brings the board to this move list, replaying only what is new when possible.
    void Apply(List<string> moves, List<string> names)
    {
        bool extends = applied.Count <= moves.Count && !applied.Where((uci, i) => moves[i] != uci).Any();
        if (extends && applied.Count == moves.Count && !desync)
        {
            if (names != null)
            {
                sans = names;
            }
            return;
        }
        if (!extends || desync)
        {
            board = new Board();
            applied.Clear();
            sans = new List<string>();
            desync = false;
        }
        for (int i = applied.Count; i < moves.Count; i++)
        {
            Move? move = board.ParseUci(moves[i]);
            if (move == null)
            {
                desync = true;
                break;
            }
            sans.Add(board.San(move.Value));
            board.Make(move.Value);
            applied.Add(moves[i]);
        }
        if (names != null && names.Count == applied.Count)
        {
            sans = names;
        }
        PositionChanged();
    }

    void PositionChanged()
    {
        selected = -1;
        promoChoices = null;
        legal = board.LegalMoves();
        status = board.Status();
    }

    bool Over
    {
        get
        {
            if (status != GameStatus.Ongoing || desync)
            {
                return true;
            }
            ChessGameInfo game = Game;
            return !VsAi && (game == null || !game.Active);
        }
    }

    bool MyTurn
    {
        get
        {
            if (Over || board.Side != myColor)
            {
                return false;
            }
            return VsAi ? thinking == null : !ChessNet.PendingMoves.ContainsKey(gameId);
        }
    }

    void Play(Move move)
    {
        string san = board.San(move, legal);
        board.Make(move);
        applied.Add(move.Uci);
        sans.Add(san);
        PositionChanged();
        if (VsAi)
        {
            save.Moves = new List<string>(applied);
            save.Save();
            Phone.Audio.Tap();
        }
        else
        {
            ChessGameInfo game = Game;
            if (game == null || !ChessNet.SendMove(Phone, game, move.Uci, san, ChessNet.EndClaim(status)))
            {
                // Not sent: take it back so the board matches the relay.
                board.Unmake();
                applied.RemoveAt(applied.Count - 1);
                sans.RemoveAt(sans.Count - 1);
                PositionChanged();
            }
            else
            {
                Phone.Audio.Send();
            }
        }
        Refresh();
    }

    // ---- Computer ----

    void StartThinking()
    {
        cancelThinking = false;
        Board copy = board.Clone();
        int seed = random.Next();
        ChessLevel level = save.Level;
        thinkStarted = Time.unscaledTime;
        thinkPly = board.Plies;
        thinking = Task.Run(() => new ChessAi(seed, () => cancelThinking).Choose(copy, level));
        Refresh();
    }

    void StopThinking()
    {
        cancelThinking = true;
        thinking = null;
    }

    void FinishThinking()
    {
        Task<Move> task = thinking;
        thinking = null;
        Move move = default;
        if (task.Status == TaskStatus.RanToCompletion)
        {
            move = task.Result;
        }
        else
        {
            Plugin.LogError($"Chess AI failed: {task.Exception?.GetBaseException().Message}");
        }
        if (board.Plies != thinkPly || Over || legal.Count == 0)
        {
            return;
        }
        if (move.IsNull || !legal.Contains(move))
        {
            move = legal[random.Next(legal.Count)];
        }
        Play(move);
    }

    public override void Tick()
    {
        ChessNet.VisibleGameId = gameId ?? "";
        ChessNet.VisibleAt = Time.unscaledTime;
        if (VsAi)
        {
            if (thinking == null && !Over && board.Side != myColor)
            {
                StartThinking();
            }
            // A short minimum pause so instant replies (Easy) still read as a reply.
            if (thinking != null && thinking.IsCompleted && Time.unscaledTime - thinkStarted >= 0.45f)
            {
                FinishThinking();
            }
            if (thinking != null && topInfo != null)
            {
                int dots = (int)((Time.unscaledTime - thinkStarted) * 3f) % 4;
                topInfo.text = "Thinking" + new string('.', dots);
            }
        }
        if (confirming != "" && Time.unscaledTime > confirmUntil)
        {
            confirming = "";
            Refresh();
        }
    }

    // ---- Layout ----

    protected override void Build()
    {
        if (!VsAi)
        {
            int before = applied.Count;
            SyncOnline();
            if (applied.Count != before)
            {
                onButtons = false;
            }
        }
        pills.Clear();

        topInfo = PlayerBar(false);

        VisualElement frame = Ui.Box();
        frame.style.marginLeft = 10;
        frame.style.marginRight = 10;
        Ui.Radius(frame, 6);
        frame.style.overflow = Overflow.Hidden;
        frame.style.height = 280;
        frame.RegisterCallback<GeometryChangedEvent>(e =>
        {
            // Keep the board square at whatever width the phone gives it.
            if (Mathf.Abs(e.newRect.height - e.newRect.width) > 0.5f)
            {
                frame.style.height = e.newRect.width;
            }
        });
        boardElement = Ui.Box();
        boardElement.style.flexGrow = 1;
        boardElement.generateVisualContent += Draw;
        frame.Add(boardElement);
        AddCoordinates(frame);
        Root.Add(frame);

        bottomInfo = PlayerBar(true);

        statusLabel = Ui.Label("", 15, Ui.Text, FontStyle.Bold);
        statusLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
        statusLabel.style.marginTop = 4;
        Root.Add(statusLabel);

        movesLabel = Ui.Wrapped(Ui.Label("", 11, Ui.Muted));
        movesLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
        movesLabel.style.marginTop = 4;
        movesLabel.style.marginLeft = 16;
        movesLabel.style.marginRight = 16;
        movesLabel.style.height = 30;
        Root.Add(movesLabel);

        VisualElement buttons = Ui.Row(8);
        buttons.style.justifyContent = Justify.Center;
        buttons.style.marginTop = 4;
        if (VsAi)
        {
            Pill(buttons, "undo");
            Pill(buttons, "new");
        }
        else
        {
            Pill(buttons, "resign");
        }
        Root.Add(buttons);
        Refresh();
    }

    // The name bar above (opponent) or below (you) the board. Returns its info label.
    Label PlayerBar(bool mine)
    {
        VisualElement bar = Ui.Row(8);
        Ui.Padding(bar, 6, 14);
        string name;
        VisualElement avatar;
        if (mine)
        {
            name = Data.MyName != "" ? Data.MyName : "You";
            avatar = Ui.Avatar(Data.MySteamId, name, 26);
        }
        else if (VsAi)
        {
            name = "Computer  ·  " + ChessAi.LevelName(save.Level);
            avatar = Ui.Box();
            Ui.Size(avatar, 26, 26);
            Ui.Radius(avatar, 13);
            avatar.style.backgroundColor = Ui.SurfaceRaised;
            avatar.style.alignItems = Align.Center;
            avatar.style.justifyContent = Justify.Center;
            avatar.Add(ChessPieces.Icon(Pc.Knight | (myColor ^ 8), 22));
        }
        else
        {
            Contact opponent = Game?.Opponent ?? new Contact { SteamId = "", Name = "Opponent" };
            if (Data.Contacts.TryGetValue(opponent.SteamId, out Contact known))
            {
                opponent = known;
            }
            name = opponent.Name;
            avatar = Ui.Avatar(opponent.SteamId, opponent.Name, 26);
            Ui.AddStatusDot(avatar, opponent, 9);
        }
        bar.Add(avatar);
        VisualElement swatch = Ui.Box();
        Ui.Size(swatch, 10, 10);
        Ui.Radius(swatch, 5);
        int color = mine ? myColor : myColor ^ 8;
        swatch.style.backgroundColor = color == Pc.White ? Light : new Color(0.15f, 0.15f, 0.17f, 1f);
        Ui.Border(swatch, 1, new Color(1, 1, 1, 0.35f));
        bar.Add(swatch);
        Label nameLabel = Ui.Label(name, 13, Ui.Text, FontStyle.Bold);
        nameLabel.style.flexGrow = 1;
        nameLabel.style.flexShrink = 1;
        bar.Add(nameLabel);
        Label info = Ui.Label("", 11, Ui.Muted);
        info.style.flexShrink = 0;
        bar.Add(info);
        Root.Add(bar);
        return info;
    }

    void AddCoordinates(VisualElement frame)
    {
        for (int i = 0; i < 8; i++)
        {
            // Files along the bottom edge, ranks down the left edge, in each square's corner.
            int file = myColor == Pc.White ? i : 7 - i;
            int bottomRank = myColor == Pc.White ? 0 : 7;
            Label fileLabel = Ui.Label(((char)('a' + file)).ToString(), 8, (file + bottomRank) % 2 == 0 ? Light : Dark, FontStyle.Bold);
            Ui.Abs(fileLabel, bottom: 1);
            fileLabel.style.left = Length.Percent(i * 12.5f + 9.5f);
            frame.Add(fileLabel);

            int rank = myColor == Pc.White ? 7 - i : i;
            int leftFile = myColor == Pc.White ? 0 : 7;
            Label rankLabel = Ui.Label(((char)('1' + rank)).ToString(), 8, (leftFile + rank) % 2 == 0 ? Light : Dark, FontStyle.Bold);
            Ui.Abs(rankLabel, left: 2);
            rankLabel.style.top = Length.Percent(i * 12.5f + 0.5f);
            frame.Add(rankLabel);
        }
    }

    void Pill(VisualElement row, string id)
    {
        VisualElement pill = Ui.Box();
        Ui.Padding(pill, 7, 16);
        Ui.Radius(pill, 16);
        pill.style.backgroundColor = Ui.SurfaceRaised;
        Label label = Ui.Label("", 13, Ui.Text, FontStyle.Bold);
        pill.Add(label);
        row.Add(pill);
        pills.Add((pill, label, id));
    }

    string PillText(string id)
    {
        switch (id)
        {
            case "undo":
                return "Take back";
            case "new":
                return confirming == "new" ? "Sure? Enter" : "New game";
            case "resign":
                return confirming == "resign" ? "Sure? Enter" : "Resign";
            default:
                return id;
        }
    }

    // Updates every label and redraws the board from the current state.
    void Refresh()
    {
        if (statusLabel == null)
        {
            return;
        }
        statusLabel.text = StatusText(out Color color);
        statusLabel.style.color = color;
        movesLabel.text = MovesText();

        int diff = 0;
        foreach (int piece in board.Squares)
        {
            if (piece != 0)
            {
                diff += (Pc.Color(piece) == myColor ? 1 : -1) * material[Pc.Type(piece)];
            }
        }
        bottomInfo.text = diff > 0 ? "+" + diff : "";
        if (!(VsAi && thinking != null))
        {
            topInfo.text = diff < 0 ? "+" + -diff : "";
        }

        if (!pills.Any(p => Available(p.id)))
        {
            onButtons = false;
        }
        for (int i = 0; i < pills.Count; i++)
        {
            (VisualElement pill, Label label, string id) = pills[i];
            bool available = Available(id);
            pill.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
            label.text = PillText(id);
            bool on = onButtons && i == buttonIndex;
            pill.style.backgroundColor = on ? Ui.Blue : Ui.SurfaceRaised;
            label.style.color = id == "resign" && !on ? Ui.Red : Ui.Text;
        }
        boardElement?.MarkDirtyRepaint();
    }

    bool Available(string id)
    {
        switch (id)
        {
            case "undo":
                return applied.Count > 0 && (applied.Count > 1 || myColor == Pc.White);
            case "new":
                return true;
            case "resign":
                return Game != null && Game.Active;
            default:
                return false;
        }
    }

    string StatusText(out Color color)
    {
        color = Ui.Text;
        ChessGameInfo game = Game;
        if (desync)
        {
            color = Ui.Red;
            return "These moves do not add up";
        }
        if (!VsAi && game != null && !game.Active)
        {
            bool won = game.Result != "draw" && (game.Result == "white") == (myColor == Pc.White);
            color = game.Result == "draw" ? Ui.Text : won ? Ui.Green : Ui.Red;
            return game.Outcome(Data.MySteamId);
        }
        switch (status)
        {
            case GameStatus.Checkmate:
                bool iWon = board.Side != myColor;
                color = iWon ? Ui.Green : Ui.Red;
                return iWon ? "Checkmate. You win!" : VsAi ? "Checkmate. The computer wins." : "Checkmate. You lost.";
            case GameStatus.Stalemate:
                return "Stalemate. It's a draw.";
            case GameStatus.Repetition:
                return "Draw by repetition";
            case GameStatus.FiftyMoves:
                return "Draw by the 50-move rule";
            case GameStatus.InsufficientMaterial:
                return "Draw. Not enough pieces to mate.";
        }
        bool check = board.InCheck();
        if (board.Side == myColor)
        {
            if (!VsAi && ChessNet.PendingMoves.ContainsKey(gameId))
            {
                color = Ui.Muted;
                return "Sending...";
            }
            color = check ? Ui.Red : Ui.Green;
            return check ? "Check! Your move" : "Your move";
        }
        color = check ? Ui.Amber : Ui.Muted;
        string waiting = VsAi ? "Computer's move" : $"Waiting for {game?.Opponent.Name ?? "them"}";
        return check ? "Check!  " + waiting : waiting;
    }

    // The last few moves in numbered pairs: "21. Qxe5 Nf6  22. Rd1".
    string MovesText()
    {
        if (sans.Count == 0)
        {
            return myColor == Pc.White && board.Side == myColor ? "Arrows to move, Enter to pick a piece" : "";
        }
        int start = Math.Max(0, sans.Count - 8);
        start -= start % 2;
        List<string> parts = new List<string>();
        for (int i = start; i < sans.Count; i++)
        {
            parts.Add(i % 2 == 0 ? $"{i / 2 + 1}. {sans[i]}" : sans[i]);
        }
        return string.Join("  ", parts);
    }

    // ---- Input ----

    int Col(int sq) => myColor == Pc.White ? sq & 7 : 7 - (sq & 7);
    int Row(int sq) => myColor == Pc.White ? 7 - (sq >> 3) : sq >> 3;
    int SquareAt(int col, int row) => myColor == Pc.White ? (7 - row) * 8 + col : row * 8 + (7 - col);

    public override void Navigate(Nav direction)
    {
        if (promoChoices != null)
        {
            int step = direction == Nav.Left ? -1 : direction == Nav.Right ? 1 : 0;
            if (step != 0)
            {
                promoIndex = (promoIndex + step + promoChoices.Count) % promoChoices.Count;
                Phone.Audio.Tap();
                Refresh();
            }
            return;
        }
        if (onButtons)
        {
            List<int> visible = Enumerable.Range(0, pills.Count).Where(i => Available(pills[i].id)).ToList();
            int at = visible.IndexOf(buttonIndex);
            if (direction == Nav.Up)
            {
                onButtons = false;
            }
            else if (direction == Nav.Left && at > 0)
            {
                buttonIndex = visible[at - 1];
            }
            else if (direction == Nav.Right && at >= 0 && at < visible.Count - 1)
            {
                buttonIndex = visible[at + 1];
            }
            else
            {
                return;
            }
            confirming = "";
            Phone.Audio.Tap();
            Refresh();
            return;
        }
        int col = Col(cursor);
        int row = Row(cursor);
        switch (direction)
        {
            case Nav.Left:
                col--;
                break;
            case Nav.Right:
                col++;
                break;
            case Nav.Up:
                row--;
                break;
            case Nav.Down:
                row++;
                break;
        }
        if (row > 7)
        {
            List<int> visible = Enumerable.Range(0, pills.Count).Where(i => Available(pills[i].id)).ToList();
            if (visible.Count == 0)
            {
                return;
            }
            onButtons = true;
            buttonIndex = visible[0];
            Phone.Audio.Tap();
            Refresh();
            return;
        }
        if (col < 0 || col > 7 || row < 0)
        {
            return;
        }
        cursor = SquareAt(col, row);
        Phone.Audio.Tap();
        Refresh();
    }

    public override void Activate()
    {
        if (promoChoices != null)
        {
            Move choice = promoChoices[promoIndex];
            promoChoices = null;
            Play(choice);
            return;
        }
        if (onButtons)
        {
            Press(pills[buttonIndex].id);
            return;
        }
        if (!MyTurn)
        {
            return;
        }
        if (selected >= 0)
        {
            List<Move> moves = legal.Where(m => m.From == selected && m.To == cursor).ToList();
            if (moves.Count == 1)
            {
                Play(moves[0]);
                return;
            }
            if (moves.Count > 1)
            {
                // Promotion: queen first, then knight, rook, bishop.
                promoChoices = moves;
                promoIndex = 0;
                Phone.Audio.Tap();
                Refresh();
                return;
            }
        }
        int piece = board.Squares[cursor];
        if (cursor != selected && piece != 0 && Pc.Color(piece) == myColor && legal.Any(m => m.From == cursor))
        {
            selected = cursor;
        }
        else
        {
            selected = -1;
        }
        Phone.Audio.Tap();
        Refresh();
    }

    void Press(string id)
    {
        switch (id)
        {
            case "undo":
                StopThinking();
                if (applied.Count == 0)
                {
                    return;
                }
                // Back to your last move, taking the computer's reply with it.
                do
                {
                    board.Unmake();
                    applied.RemoveAt(applied.Count - 1);
                    sans.RemoveAt(sans.Count - 1);
                }
                while (applied.Count > 0 && board.Side != myColor);
                save.Moves = new List<string>(applied);
                save.Save();
                PositionChanged();
                Phone.Audio.Back();
                break;
            case "new":
                if (confirming != "new" && !Over && applied.Count > 1)
                {
                    Confirm("new");
                    return;
                }
                StopThinking();
                confirming = "";
                // Rematch with colors swapped.
                ChessAiSave fresh = ChessAiSave.Start(save.Level, myColor ^ 8);
                View.ReplaceTop(new ChessBoardScreen(Phone, fresh));
                return;
            case "resign":
                if (confirming != "resign")
                {
                    Confirm("resign");
                    return;
                }
                confirming = "";
                ChessNet.Resign(Phone, gameId);
                break;
        }
        Refresh();
    }

    void Confirm(string id)
    {
        confirming = id;
        confirmUntil = Time.unscaledTime + 3f;
        Phone.Audio.Tap();
        Refresh();
    }

    public override bool OnBack()
    {
        if (promoChoices != null)
        {
            promoChoices = null;
        }
        else if (selected >= 0)
        {
            selected = -1;
        }
        else if (onButtons)
        {
            onButtons = false;
            confirming = "";
        }
        else
        {
            StopThinking();
            return false;
        }
        Refresh();
        return true;
    }

    // ---- Drawing ----

    void Draw(MeshGenerationContext context)
    {
        Painter2D p = context.painter2D;
        Rect r = boardElement.contentRect;
        float size = Mathf.Min(r.width, r.height);
        if (size <= 0)
        {
            return;
        }
        float sq = size / 8f;
        Rect Cell(int square) => new Rect(Col(square) * sq, Row(square) * sq, sq, sq);

        for (int square = 0; square < 64; square++)
        {
            bool light = ((square >> 3) + (square & 7)) % 2 == 1;
            Fill(p, Cell(square), light ? Light : Dark);
        }
        if (board.Plies > 0)
        {
            Move last = board.LastMove;
            Fill(p, Cell(last.From), LastMoveTint);
            Fill(p, Cell(last.To), LastMoveTint);
        }
        if (selected >= 0)
        {
            Fill(p, Cell(selected), SelectedTint);
        }
        if (board.InCheck())
        {
            // A red glow under the king in check.
            Rect king = Cell(board.KingSquare(board.Side));
            for (int i = 4; i >= 1; i--)
            {
                p.fillColor = new Color(1f, 0.15f, 0.1f, 0.2f);
                p.BeginPath();
                p.Arc(king.center, sq * 0.14f * i, Angle.Degrees(0), Angle.Degrees(360));
                p.ClosePath();
                p.Fill();
            }
        }

        for (int square = 0; square < 64; square++)
        {
            int piece = board.Squares[square];
            if (piece != 0)
            {
                Rect cell = Cell(square);
                float inset = sq * 0.07f;
                ChessPieces.Draw(p, piece, new Rect(cell.x + inset, cell.y + inset, cell.width - inset * 2, cell.height - inset * 2));
            }
        }

        if (selected >= 0)
        {
            foreach (Move move in legal)
            {
                if (move.From != selected || (move.Promo != 0 && move.Promo != Pc.Queen))
                {
                    continue;
                }
                Rect cell = Cell(move.To);
                p.BeginPath();
                if (move.IsCapture)
                {
                    p.strokeColor = DotColor;
                    p.lineWidth = sq * 0.09f;
                    p.Arc(cell.center, sq * 0.43f, Angle.Degrees(0), Angle.Degrees(360));
                    p.ClosePath();
                    p.Stroke();
                }
                else
                {
                    p.fillColor = DotColor;
                    p.Arc(cell.center, sq * 0.15f, Angle.Degrees(0), Angle.Degrees(360));
                    p.ClosePath();
                    p.Fill();
                }
            }
        }

        if (!onButtons && promoChoices == null && !Over)
        {
            Rect cell = Cell(cursor);
            bool target = selected >= 0 && legal.Any(m => m.From == selected && m.To == cursor);
            p.lineWidth = 3f;
            p.strokeColor = target ? new Color(0.2f, 0.85f, 0.4f, 1f) : Color.white;
            StrokeRect(p, new Rect(cell.x + 1.5f, cell.y + 1.5f, cell.width - 3f, cell.height - 3f));
            p.lineWidth = 1.5f;
            p.strokeColor = new Color(0, 0, 0, 0.45f);
            StrokeRect(p, new Rect(cell.x + 4f, cell.y + 4f, cell.width - 8f, cell.height - 8f));
        }

        if (promoChoices != null)
        {
            Fill(p, new Rect(0, 0, size, size), new Color(0, 0, 0, 0.55f));
            float cellSize = sq * 1.45f;
            float gap = sq * 0.2f;
            float total = cellSize * promoChoices.Count + gap * (promoChoices.Count - 1);
            float x = (size - total) / 2f;
            float y = (size - cellSize) / 2f;
            for (int i = 0; i < promoChoices.Count; i++)
            {
                Rect cell = new Rect(x + i * (cellSize + gap), y, cellSize, cellSize);
                p.fillColor = i == promoIndex ? Ui.Blue : new Color(0.93f, 0.9f, 0.85f, 1f);
                RoundRect(p, cell, sq * 0.25f);
                p.Fill();
                float inset = cellSize * 0.1f;
                ChessPieces.Draw(p, promoChoices[i].Promo | myColor, new Rect(cell.x + inset, cell.y + inset, cell.width - inset * 2, cell.height - inset * 2));
            }
        }
    }

    static void Fill(Painter2D p, Rect rect, Color color)
    {
        p.fillColor = color;
        p.BeginPath();
        p.MoveTo(new Vector2(rect.xMin, rect.yMin));
        p.LineTo(new Vector2(rect.xMax, rect.yMin));
        p.LineTo(new Vector2(rect.xMax, rect.yMax));
        p.LineTo(new Vector2(rect.xMin, rect.yMax));
        p.ClosePath();
        p.Fill();
    }

    static void StrokeRect(Painter2D p, Rect rect)
    {
        p.BeginPath();
        p.MoveTo(new Vector2(rect.xMin, rect.yMin));
        p.LineTo(new Vector2(rect.xMax, rect.yMin));
        p.LineTo(new Vector2(rect.xMax, rect.yMax));
        p.LineTo(new Vector2(rect.xMin, rect.yMax));
        p.ClosePath();
        p.Stroke();
    }

    static void RoundRect(Painter2D p, Rect rect, float radius)
    {
        p.BeginPath();
        p.MoveTo(new Vector2(rect.xMin + radius, rect.yMin));
        p.LineTo(new Vector2(rect.xMax - radius, rect.yMin));
        p.ArcTo(new Vector2(rect.xMax, rect.yMin), new Vector2(rect.xMax, rect.yMin + radius), radius);
        p.LineTo(new Vector2(rect.xMax, rect.yMax - radius));
        p.ArcTo(new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMax - radius, rect.yMax), radius);
        p.LineTo(new Vector2(rect.xMin + radius, rect.yMax));
        p.ArcTo(new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMin, rect.yMax - radius), radius);
        p.LineTo(new Vector2(rect.xMin, rect.yMin + radius));
        p.ArcTo(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMin + radius, rect.yMin), radius);
        p.ClosePath();
    }
}
