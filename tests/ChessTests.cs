using System.Diagnostics;
using PuckPhone;
using Xunit;

public class ChessRulesTests
{
    [Theory]
    [InlineData(1, 20)]
    [InlineData(2, 400)]
    [InlineData(3, 8902)]
    [InlineData(4, 197281)]
    public void PerftFromStart(int depth, long expected)
    {
        Assert.Equal(expected, new Board().Perft(depth));
    }

    // "Kiwipete": castling both ways, en passant, pins, promotions nearby.
    [Theory]
    [InlineData(1, 48)]
    [InlineData(2, 2039)]
    [InlineData(3, 97862)]
    public void PerftKiwipete(int depth, long expected)
    {
        Board board = new Board("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1");
        Assert.Equal(expected, board.Perft(depth));
    }

    // En passant along a rank that would expose the king.
    [Theory]
    [InlineData(1, 14)]
    [InlineData(2, 191)]
    [InlineData(3, 2812)]
    [InlineData(4, 43238)]
    public void PerftEndgame(int depth, long expected)
    {
        Assert.Equal(expected, new Board("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1").Perft(depth));
    }

    // Promotions with capture, castling rights lost to captures.
    [Theory]
    [InlineData(1, 6)]
    [InlineData(2, 264)]
    [InlineData(3, 9467)]
    public void PerftPromotions(int depth, long expected)
    {
        Assert.Equal(expected, new Board("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1").Perft(depth));
    }

    [Theory]
    [InlineData(1, 44)]
    [InlineData(2, 1486)]
    [InlineData(3, 62379)]
    public void PerftPosition5(int depth, long expected)
    {
        Assert.Equal(expected, new Board("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8").Perft(depth));
    }

    [Fact]
    public void MakeUnmakeRestoresEverything()
    {
        Board board = new Board("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1");
        string fen = board.ToFen();
        ulong hash = board.Hash;
        foreach (Move move in board.LegalMoves())
        {
            board.Make(move);
            board.Unmake();
            Assert.Equal(fen, board.ToFen());
            Assert.Equal(hash, board.Hash);
        }
    }

    [Fact]
    public void FenRoundTrips()
    {
        string fen = "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1";
        Assert.Equal(fen, new Board(fen).ToFen());
        Assert.Equal(Board.StartFen, new Board().ToFen());
    }

    [Fact]
    public void Castling()
    {
        Board board = new Board("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1");
        Assert.True(board.TryPlayUci("e1g1"));
        Assert.Equal(Pc.Rook | Pc.White, board.Squares[5]);
        Assert.Equal(Pc.King | Pc.White, board.Squares[6]);
        Assert.Equal(0, board.Squares[7]);
        Assert.True(board.TryPlayUci("e8c8"));
        Assert.Equal(Pc.Rook | Pc.Black, board.Squares[59]);
        Assert.Equal(Pc.King | Pc.Black, board.Squares[58]);
        Assert.Equal("2kr3r/8/8/8/8/8/8/R4RK1 w - - 2 2", board.ToFen());
    }

    [Fact]
    public void NoCastlingThroughCheck()
    {
        // The black rook on f8 covers f1.
        Board board = new Board("4kr2/8/8/8/8/8/8/R3K2R w KQ - 0 1");
        Assert.Null(board.ParseUci("e1g1"));
        Assert.NotNull(board.ParseUci("e1c1"));
    }

    [Fact]
    public void EnPassant()
    {
        Board board = new Board();
        foreach (string uci in new[] { "e2e4", "a7a6", "e4e5", "d7d5" })
        {
            Assert.True(board.TryPlayUci(uci));
        }
        Move ep = board.ParseUci("e5d6").Value;
        Assert.Equal("exd6", board.San(ep));
        board.Make(ep);
        Assert.Equal(0, board.Squares[Move.ParseSquare("d5", 0)]);
        Assert.Equal(Pc.Pawn | Pc.White, board.Squares[Move.ParseSquare("d6", 0)]);
        // Only right away.
        Board late = new Board("rnbqkbnr/1pp1pppp/p7/3pP3/8/8/PPPP1PPP/RNBQKBNR w KQkq d6 0 3");
        late.TryPlayUci("g1f3");
        late.TryPlayUci("h7h6");
        Assert.Null(late.ParseUci("e5d6"));
    }

    [Fact]
    public void PromotionChoosesPiece()
    {
        Board board = new Board("8/P6k/8/8/8/8/8/K7 w - - 0 1");
        Move knight = board.ParseUci("a7a8n").Value;
        Assert.Equal(Pc.Knight, knight.Promo);
        Assert.Equal("a8=N", board.San(knight));
        Assert.Equal("a8=Q", board.San(board.ParseUci("a7a8q").Value));
        Assert.Null(board.ParseUci("a7a8"));
        board.Make(knight);
        Assert.Equal(Pc.Knight | Pc.White, board.Squares[56]);
    }

    [Fact]
    public void FoolsMate()
    {
        Board board = new Board();
        foreach (string uci in new[] { "f2f3", "e7e5", "g2g4" })
        {
            board.TryPlayUci(uci);
        }
        Move mate = board.ParseUci("d8h4").Value;
        Assert.Equal("Qh4#", board.San(mate));
        board.Make(mate);
        Assert.Equal(GameStatus.Checkmate, board.Status());
    }

    [Fact]
    public void Stalemate()
    {
        Assert.Equal(GameStatus.Stalemate, new Board("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1").Status());
    }

    [Fact]
    public void ThreefoldRepetition()
    {
        Board board = new Board();
        string[] shuffle = { "g1f3", "g8f6", "f3g1", "f6g8" };
        foreach (string uci in shuffle)
        {
            board.TryPlayUci(uci);
        }
        Assert.Equal(GameStatus.Ongoing, board.Status());
        foreach (string uci in shuffle)
        {
            board.TryPlayUci(uci);
        }
        Assert.Equal(GameStatus.Repetition, board.Status());
    }

    [Fact]
    public void FiftyMoves()
    {
        Assert.Equal(GameStatus.FiftyMoves, new Board("8/8/8/4k3/8/8/4K3/4R3 w - - 100 80").Status());
    }

    [Fact]
    public void InsufficientMaterial()
    {
        Assert.Equal(GameStatus.InsufficientMaterial, new Board("8/8/8/4k3/8/8/4K3/4B3 w - - 0 1").Status());
        Assert.Equal(GameStatus.Ongoing, new Board("8/8/8/4k3/8/8/4K3/4R3 w - - 0 1").Status());
    }

    [Fact]
    public void SanDisambiguates()
    {
        Board board = new Board("4k3/8/8/8/8/8/4K3/R6R w - - 0 1");
        Assert.Equal("Rad1", board.San(board.ParseUci("a1d1").Value));
        Board files = new Board("4k3/8/8/R7/8/8/8/R3K3 w - - 0 1");
        Assert.Equal("R1a3", files.San(files.ParseUci("a1a3").Value));
    }

    [Fact]
    public void CloneIsIndependent()
    {
        Board board = new Board();
        Board copy = board.Clone();
        copy.TryPlayUci("e2e4");
        Assert.Equal(Board.StartFen, board.ToFen());
        Assert.Equal(1, copy.Plies);
        Assert.Equal(0, board.Plies);
    }
}

public class ChessAiTests
{
    [Fact]
    public void FindsMateInOne()
    {
        // Back-rank mate: Ra8#.
        Board board = new Board("6k1/5ppp/8/8/8/8/8/R5K1 w - - 0 1");
        Move move = new ChessAi(1).Choose(board, ChessLevel.Hard);
        Assert.Equal("a1a8", move.Uci);
    }

    [Fact]
    public void TakesAHangingQueen()
    {
        Board board = new Board("4k3/8/8/3q4/8/8/3R4/4K3 w - - 0 1");
        Assert.Equal("d2d5", new ChessAi(2).Choose(board, ChessLevel.Medium).Uci);
    }

    [Theory]
    [InlineData(ChessLevel.Easy)]
    [InlineData(ChessLevel.Medium)]
    [InlineData(ChessLevel.Hard)]
    public void StaysInsideTheTimeBudget(ChessLevel level)
    {
        Board board = new Board("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1");
        Stopwatch watch = Stopwatch.StartNew();
        Move move = new ChessAi(3).Choose(board, level);
        Assert.True(watch.ElapsedMilliseconds < 1000, $"took {watch.ElapsedMilliseconds} ms");
        Assert.NotNull(board.ParseUci(move.Uci));
    }

    [Fact]
    public void PlaysAWholeGameLegally()
    {
        Board board = new Board();
        ChessAi white = new ChessAi(4);
        ChessAi black = new ChessAi(5);
        for (int i = 0; i < 200 && board.Status() == GameStatus.Ongoing; i++)
        {
            Move move = (board.Side == Pc.White ? white : black).Choose(board, board.Side == Pc.White ? ChessLevel.Easy : ChessLevel.Medium, 40);
            Assert.NotNull(board.ParseUci(move.Uci));
            board.Make(move);
        }
    }

    [Fact]
    public void NoMoveWhenGameIsOver()
    {
        Assert.True(new ChessAi(6).Choose(new Board("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1"), ChessLevel.Hard).IsNull);
    }
}
