using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PuckPhone;

public enum ChessLevel
{
    Easy,
    Medium,
    Hard,
}

// The computer opponent. Pure C# so it can run on a worker thread and in tests.
// Easy picks a random move, leaning towards captures and checks. Medium and Hard run an
// alpha-beta search (material + piece-square tables, quiescence, iterative deepening) that stops
// at a depth limit or when the time budget runs out, whichever comes first.
public sealed class ChessAi
{
    const int Infinity = 1_000_000;
    const int Mate = 100_000;

    static readonly int[] values = { 0, 100, 320, 330, 500, 900, 0 };

    // Piece-square tables from White's side, rank 8 first (the "simplified evaluation function").
    static readonly int[] pawnTable =
    {
        0, 0, 0, 0, 0, 0, 0, 0,
        50, 50, 50, 50, 50, 50, 50, 50,
        10, 10, 20, 30, 30, 20, 10, 10,
        5, 5, 10, 25, 25, 10, 5, 5,
        0, 0, 0, 20, 20, 0, 0, 0,
        5, -5, -10, 0, 0, -10, -5, 5,
        5, 10, 10, -20, -20, 10, 10, 5,
        0, 0, 0, 0, 0, 0, 0, 0,
    };

    static readonly int[] knightTable =
    {
        -50, -40, -30, -30, -30, -30, -40, -50,
        -40, -20, 0, 0, 0, 0, -20, -40,
        -30, 0, 10, 15, 15, 10, 0, -30,
        -30, 5, 15, 20, 20, 15, 5, -30,
        -30, 0, 15, 20, 20, 15, 0, -30,
        -30, 5, 10, 15, 15, 10, 5, -30,
        -40, -20, 0, 5, 5, 0, -20, -40,
        -50, -40, -30, -30, -30, -30, -40, -50,
    };

    static readonly int[] bishopTable =
    {
        -20, -10, -10, -10, -10, -10, -10, -20,
        -10, 0, 0, 0, 0, 0, 0, -10,
        -10, 0, 5, 10, 10, 5, 0, -10,
        -10, 5, 5, 10, 10, 5, 5, -10,
        -10, 0, 10, 10, 10, 10, 0, -10,
        -10, 10, 10, 10, 10, 10, 10, -10,
        -10, 5, 0, 0, 0, 0, 5, -10,
        -20, -10, -10, -10, -10, -10, -10, -20,
    };

    static readonly int[] rookTable =
    {
        0, 0, 0, 0, 0, 0, 0, 0,
        5, 10, 10, 10, 10, 10, 10, 5,
        -5, 0, 0, 0, 0, 0, 0, -5,
        -5, 0, 0, 0, 0, 0, 0, -5,
        -5, 0, 0, 0, 0, 0, 0, -5,
        -5, 0, 0, 0, 0, 0, 0, -5,
        -5, 0, 0, 0, 0, 0, 0, -5,
        0, 0, 0, 5, 5, 0, 0, 0,
    };

    static readonly int[] queenTable =
    {
        -20, -10, -10, -5, -5, -10, -10, -20,
        -10, 0, 0, 0, 0, 0, 0, -10,
        -10, 0, 5, 5, 5, 5, 0, -10,
        -5, 0, 5, 5, 5, 5, 0, -5,
        0, 0, 5, 5, 5, 5, 0, -5,
        -10, 5, 5, 5, 5, 5, 0, -10,
        -10, 0, 5, 0, 0, 0, 0, -10,
        -20, -10, -10, -5, -5, -10, -10, -20,
    };

    static readonly int[] kingMiddleTable =
    {
        -30, -40, -40, -50, -50, -40, -40, -30,
        -30, -40, -40, -50, -50, -40, -40, -30,
        -30, -40, -40, -50, -50, -40, -40, -30,
        -30, -40, -40, -50, -50, -40, -40, -30,
        -20, -30, -30, -40, -40, -30, -30, -20,
        -10, -20, -20, -20, -20, -20, -20, -10,
        20, 20, 0, 0, 0, 0, 20, 20,
        20, 30, 10, 0, 0, 10, 30, 20,
    };

    static readonly int[] kingEndTable =
    {
        -50, -40, -30, -20, -20, -30, -40, -50,
        -30, -20, -10, 0, 0, -10, -20, -30,
        -30, -10, 20, 30, 30, 20, -10, -30,
        -30, -10, 30, 40, 40, 30, -10, -30,
        -30, -10, 30, 40, 40, 30, -10, -30,
        -30, -10, 20, 30, 30, 20, -10, -30,
        -30, -30, 0, 0, 0, 0, -30, -30,
        -50, -30, -30, -30, -30, -30, -30, -50,
    };

    static readonly int[][] tables = { null, pawnTable, knightTable, bishopTable, rookTable, queenTable, kingMiddleTable };

    readonly Random random;
    Board board;
    Stopwatch clock;
    long deadlineMs;
    long nodes;
    bool stopped;
    // Medium plays a little loose: a fixed random nudge per position for the whole search.
    int noise;
    ulong noiseSalt;
    readonly Func<bool> cancelled;

    public long Nodes => nodes;
    public int DepthReached { get; private set; }

    public ChessAi(int seed, Func<bool> cancelled = null)
    {
        random = new Random(seed);
        this.cancelled = cancelled;
    }

    public static int TimeBudgetMs(ChessLevel level)
    {
        return level == ChessLevel.Hard ? 700 : level == ChessLevel.Medium ? 350 : 0;
    }

    // Picks a move for the side to move on a copy of `position`. Returns a null move when there
    // is none (the game is over).
    public Move Choose(Board position, ChessLevel level, int timeMs = -1)
    {
        board = position.Clone();
        List<Move> legal = board.LegalMoves();
        if (legal.Count == 0)
        {
            return default;
        }
        if (level == ChessLevel.Easy)
        {
            return Casual(legal);
        }
        if (timeMs < 0)
        {
            timeMs = TimeBudgetMs(level);
        }
        noise = level == ChessLevel.Medium ? 30 : 0;
        noiseSalt = ((ulong)(uint)random.Next() << 20) ^ (uint)random.Next();
        return Search(legal, level == ChessLevel.Hard ? 64 : 2, timeMs);
    }

    // Random, but captures (bigger ones more) and checks are likelier. Mate in one is not looked for.
    Move Casual(List<Move> legal)
    {
        int[] weights = new int[legal.Count];
        int total = 0;
        for (int i = 0; i < legal.Count; i++)
        {
            Move move = legal[i];
            int weight = 2;
            if (move.IsCapture)
            {
                int victim = (move.Flags & Move.EnPassant) != 0 ? Pc.Pawn : Pc.Type(board.Squares[move.To]);
                weight += values[victim] / 20;
            }
            if (move.Promo == Pc.Queen)
            {
                weight += 30;
            }
            board.Make(move);
            if (board.InCheck())
            {
                weight += 4;
            }
            board.Unmake();
            weights[i] = weight;
            total += weight;
        }
        int pick = random.Next(total);
        for (int i = 0; i < legal.Count; i++)
        {
            pick -= weights[i];
            if (pick < 0)
            {
                return legal[i];
            }
        }
        return legal[legal.Count - 1];
    }

    Move Search(List<Move> rootMoves, int maxDepth, int timeMs)
    {
        clock = Stopwatch.StartNew();
        deadlineMs = timeMs;
        nodes = 0;
        stopped = false;
        // Shuffle first so equal moves vary from game to game.
        for (int i = rootMoves.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            Move swap = rootMoves[i];
            rootMoves[i] = rootMoves[j];
            rootMoves[j] = swap;
        }
        OrderMoves(rootMoves, default);
        Move best = rootMoves[0];
        for (int depth = 1; depth <= maxDepth; depth++)
        {
            Move iterationBest = default;
            int alpha = -Infinity;
            foreach (Move move in rootMoves)
            {
                board.Make(move);
                int score = -Negamax(depth - 1, -Infinity, -alpha, 1);
                board.Unmake();
                if (stopped)
                {
                    break;
                }
                if (score > alpha || iterationBest.IsNull)
                {
                    alpha = score;
                    iterationBest = move;
                }
            }
            if (stopped)
            {
                break;
            }
            best = iterationBest;
            DepthReached = depth;
            // Searched first next time, which makes the deeper pass much cheaper.
            rootMoves.Remove(best);
            rootMoves.Insert(0, best);
            if (alpha >= Mate - 100 || clock.ElapsedMilliseconds * 3 > deadlineMs)
            {
                // A forced mate is found, or the next depth would not finish in time.
                break;
            }
        }
        return best;
    }

    bool OutOfTime()
    {
        if ((++nodes & 1023) == 0 && (clock.ElapsedMilliseconds >= deadlineMs || (cancelled != null && cancelled())))
        {
            stopped = true;
        }
        return stopped;
    }

    int Negamax(int depth, int alpha, int beta, int ply)
    {
        if (OutOfTime())
        {
            return 0;
        }
        if (board.Halfmove >= 100 || board.RepetitionCount() >= 2)
        {
            return 0;
        }
        bool inCheck = board.InCheck();
        if (inCheck && ply < 12)
        {
            depth++;
        }
        if (depth <= 0)
        {
            return Quiesce(alpha, beta, 0);
        }
        List<Move> moves = new List<Move>(48);
        board.Generate(moves);
        OrderMoves(moves, default);
        int legal = 0;
        int best = -Infinity;
        foreach (Move move in moves)
        {
            if (!board.MakeIfLegal(move))
            {
                continue;
            }
            legal++;
            int score = -Negamax(depth - 1, -beta, -alpha, ply + 1);
            board.Unmake();
            if (stopped)
            {
                return 0;
            }
            if (score > best)
            {
                best = score;
            }
            if (score > alpha)
            {
                alpha = score;
            }
            if (alpha >= beta)
            {
                break;
            }
        }
        if (legal == 0)
        {
            return inCheck ? -Mate + ply : 0;
        }
        return best;
    }

    int Quiesce(int alpha, int beta, int qply)
    {
        if (OutOfTime())
        {
            return 0;
        }
        int stand = Evaluate();
        if (stand >= beta || qply > 8)
        {
            return stand;
        }
        if (stand > alpha)
        {
            alpha = stand;
        }
        List<Move> moves = new List<Move>(16);
        board.Generate(moves, true);
        OrderMoves(moves, default);
        foreach (Move move in moves)
        {
            if (!board.MakeIfLegal(move))
            {
                continue;
            }
            int score = -Quiesce(-beta, -alpha, qply + 1);
            board.Unmake();
            if (stopped)
            {
                return 0;
            }
            if (score > alpha)
            {
                alpha = score;
                if (alpha >= beta)
                {
                    break;
                }
            }
        }
        return alpha;
    }

    // Best captures first (most valuable victim, least valuable attacker), then promotions.
    void OrderMoves(List<Move> moves, Move first)
    {
        int[] keys = new int[moves.Count];
        for (int i = 0; i < moves.Count; i++)
        {
            Move move = moves[i];
            int key = 0;
            if (move.IsCapture)
            {
                int victim = (move.Flags & Move.EnPassant) != 0 ? Pc.Pawn : Pc.Type(board.Squares[move.To]);
                key += 10_000 + values[victim] * 10 - values[Pc.Type(board.Squares[move.From])] / 10;
            }
            if (move.Promo != 0)
            {
                key += 9_000 + values[move.Promo];
            }
            if (!first.IsNull && move.Equals(first))
            {
                key += 1_000_000;
            }
            keys[i] = key;
        }
        // Insertion sort: lists are short and mostly already in order.
        for (int i = 1; i < moves.Count; i++)
        {
            Move move = moves[i];
            int key = keys[i];
            int j = i - 1;
            while (j >= 0 && keys[j] < key)
            {
                moves[j + 1] = moves[j];
                keys[j + 1] = keys[j];
                j--;
            }
            moves[j + 1] = move;
            keys[j + 1] = key;
        }
    }

    // Score from the side to move's point of view.
    public int Evaluate()
    {
        int score = 0;
        int nonPawn = 0;
        int[] squares = board.Squares;
        for (int sq = 0; sq < 64; sq++)
        {
            int type = Pc.Type(squares[sq]);
            if (type != Pc.Pawn && type != Pc.King && type != 0)
            {
                nonPawn += values[type];
            }
        }
        // Endgame once little but kings and pawns is left: the king should come out.
        bool endgame = nonPawn <= 1600;
        for (int sq = 0; sq < 64; sq++)
        {
            int piece = squares[sq];
            if (piece == 0)
            {
                continue;
            }
            int type = Pc.Type(piece);
            bool white = Pc.Color(piece) == Pc.White;
            int file = sq & 7;
            int rank = sq >> 3;
            int index = white ? (7 - rank) * 8 + file : rank * 8 + file;
            int[] table = type == Pc.King && endgame ? kingEndTable : tables[type];
            int value = values[type] + table[index];
            score += white ? value : -value;
        }
        if (noise > 0)
        {
            score += (int)((board.Hash ^ noiseSalt) % (ulong)(noise * 2 + 1)) - noise;
        }
        return board.Side == Pc.White ? score : -score;
    }

    public static string LevelName(ChessLevel level)
    {
        return level == ChessLevel.Easy ? "Easy" : level == ChessLevel.Medium ? "Medium" : "Hard";
    }
}
