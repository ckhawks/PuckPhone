using System;
using System.Collections.Generic;
using System.Text;

namespace PuckPhone;

// Chess rules with no Unity dependencies (the tests build this file on its own).
// Squares are 0..63 with a1 = 0, h1 = 7, a8 = 56. A piece is its type ORed with its color.
public static class Pc
{
    public const int None = 0;
    public const int Pawn = 1;
    public const int Knight = 2;
    public const int Bishop = 3;
    public const int Rook = 4;
    public const int Queen = 5;
    public const int King = 6;
    public const int White = 0;
    public const int Black = 8;

    public static int Type(int piece) => piece & 7;
    public static int Color(int piece) => piece & 8;

    public static char Letter(int type)
    {
        return " PNBRQK"[type];
    }
}

public readonly struct Move : IEquatable<Move>
{
    public const int Capture = 1;
    public const int EnPassant = 2;
    public const int Castle = 4;
    public const int DoublePush = 8;

    public readonly int From;
    public readonly int To;
    // Piece type promoted to, 0 when not a promotion.
    public readonly int Promo;
    public readonly int Flags;

    public Move(int from, int to, int promo = 0, int flags = 0)
    {
        From = from;
        To = to;
        Promo = promo;
        Flags = flags;
    }

    public bool IsCapture => (Flags & (Capture | EnPassant)) != 0;
    public bool IsNull => From == To;

    public static string SquareName(int sq)
    {
        return ((char)('a' + (sq & 7))).ToString() + (char)('1' + (sq >> 3));
    }

    public static int ParseSquare(string text, int at)
    {
        if (text == null || text.Length < at + 2)
        {
            return -1;
        }
        int file = text[at] - 'a';
        int rank = text[at + 1] - '1';
        return file < 0 || file > 7 || rank < 0 || rank > 7 ? -1 : rank * 8 + file;
    }

    public string Uci
    {
        get
        {
            string text = SquareName(From) + SquareName(To);
            return Promo != 0 ? text + char.ToLowerInvariant(Pc.Letter(Promo)) : text;
        }
    }

    public bool Equals(Move other) => From == other.From && To == other.To && Promo == other.Promo;
    public override bool Equals(object obj) => obj is Move other && Equals(other);
    public override int GetHashCode() => From | (To << 6) | (Promo << 12);
    public override string ToString() => Uci;
}

public enum GameStatus
{
    Ongoing,
    Checkmate,
    Stalemate,
    FiftyMoves,
    Repetition,
    InsufficientMaterial,
}

public sealed class Board
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    // Castling rights bits.
    public const int WhiteShort = 1;
    public const int WhiteLong = 2;
    public const int BlackShort = 4;
    public const int BlackLong = 8;

    public int[] Squares { get; private set; } = new int[64];
    public int Side;
    public int Castling;
    // Set only when a pawn could actually capture en passant, so repetition compares fairly.
    public int EpSquare = -1;
    public int Halfmove;
    public int Fullmove = 1;
    public ulong Hash;
    int[] kings = new int[2];

    struct Undo
    {
        public Move Move;
        public int Captured;
        public int Castling;
        public int Ep;
        public int Halfmove;
        public ulong Hash;
    }

    List<Undo> history = new List<Undo>();

    public int Plies => history.Count;

    public Move LastMove => history.Count > 0 ? history[history.Count - 1].Move : default;

    // ---- Zobrist keys ----

    static readonly ulong[] pieceKeys = new ulong[12 * 64];
    static readonly ulong[] castleKeys = new ulong[16];
    static readonly ulong[] epKeys = new ulong[8];
    static readonly ulong sideKey;

    // Rights that survive a move touching each square (a rook or king moving or being taken).
    static readonly int[] castleMask = new int[64];

    static Board()
    {
        ulong seed = 0x9E3779B97F4A7C15UL;
        ulong Next()
        {
            seed ^= seed << 13;
            seed ^= seed >> 7;
            seed ^= seed << 17;
            return seed;
        }
        for (int i = 0; i < pieceKeys.Length; i++)
        {
            pieceKeys[i] = Next();
        }
        for (int i = 0; i < 16; i++)
        {
            castleKeys[i] = Next();
        }
        for (int i = 0; i < 8; i++)
        {
            epKeys[i] = Next();
        }
        sideKey = Next();
        for (int i = 0; i < 64; i++)
        {
            castleMask[i] = 15;
        }
        castleMask[0] = 15 & ~WhiteLong;
        castleMask[7] = 15 & ~WhiteShort;
        castleMask[4] = 15 & ~(WhiteShort | WhiteLong);
        castleMask[56] = 15 & ~BlackLong;
        castleMask[63] = 15 & ~BlackShort;
        castleMask[60] = 15 & ~(BlackShort | BlackLong);
    }

    static ulong Key(int piece, int sq)
    {
        int index = Pc.Type(piece) - 1 + (Pc.Color(piece) == Pc.Black ? 6 : 0);
        return pieceKeys[index * 64 + sq];
    }

    public Board()
    {
        LoadFen(StartFen);
    }

    public Board(string fen)
    {
        LoadFen(fen);
    }

    // An independent copy (history included), e.g. for the AI to search on another thread.
    public Board Clone()
    {
        Board copy = (Board)MemberwiseClone();
        copy.Squares = (int[])Squares.Clone();
        copy.kings = (int[])kings.Clone();
        copy.history = new List<Undo>(history);
        return copy;
    }

    public int KingSquare(int color) => kings[color >> 3];

    // ---- FEN ----

    public void LoadFen(string fen)
    {
        Array.Clear(Squares, 0, 64);
        history.Clear();
        string[] parts = fen.Trim().Split(' ');
        int rank = 7;
        int file = 0;
        foreach (char c in parts[0])
        {
            if (c == '/')
            {
                rank--;
                file = 0;
            }
            else if (c >= '1' && c <= '8')
            {
                file += c - '0';
            }
            else
            {
                int type = " pnbrqk".IndexOf(char.ToLowerInvariant(c));
                if (type <= 0 || rank < 0 || file > 7)
                {
                    throw new FormatException("Bad FEN: " + fen);
                }
                int piece = type | (char.IsUpper(c) ? Pc.White : Pc.Black);
                Squares[rank * 8 + file] = piece;
                if (type == Pc.King)
                {
                    kings[Pc.Color(piece) >> 3] = rank * 8 + file;
                }
                file++;
            }
        }
        Side = parts.Length > 1 && parts[1] == "b" ? Pc.Black : Pc.White;
        Castling = 0;
        if (parts.Length > 2)
        {
            foreach (char c in parts[2])
            {
                Castling |= c == 'K' ? WhiteShort : c == 'Q' ? WhiteLong : c == 'k' ? BlackShort : c == 'q' ? BlackLong : 0;
            }
        }
        EpSquare = parts.Length > 3 && parts[3] != "-" ? Move.ParseSquare(parts[3], 0) : -1;
        Halfmove = parts.Length > 4 && int.TryParse(parts[4], out int half) ? half : 0;
        Fullmove = parts.Length > 5 && int.TryParse(parts[5], out int full) ? full : 1;
        Hash = ComputeHash();
    }

    public string ToFen()
    {
        StringBuilder sb = new StringBuilder();
        for (int rank = 7; rank >= 0; rank--)
        {
            int empty = 0;
            for (int file = 0; file < 8; file++)
            {
                int piece = Squares[rank * 8 + file];
                if (piece == 0)
                {
                    empty++;
                    continue;
                }
                if (empty > 0)
                {
                    sb.Append(empty);
                    empty = 0;
                }
                char letter = Pc.Letter(Pc.Type(piece));
                sb.Append(Pc.Color(piece) == Pc.White ? letter : char.ToLowerInvariant(letter));
            }
            if (empty > 0)
            {
                sb.Append(empty);
            }
            if (rank > 0)
            {
                sb.Append('/');
            }
        }
        sb.Append(Side == Pc.White ? " w " : " b ");
        string castle = (Castling & WhiteShort) != 0 ? "K" : "";
        castle += (Castling & WhiteLong) != 0 ? "Q" : "";
        castle += (Castling & BlackShort) != 0 ? "k" : "";
        castle += (Castling & BlackLong) != 0 ? "q" : "";
        sb.Append(castle == "" ? "-" : castle);
        sb.Append(' ').Append(EpSquare >= 0 ? Move.SquareName(EpSquare) : "-");
        sb.Append(' ').Append(Halfmove).Append(' ').Append(Fullmove);
        return sb.ToString();
    }

    ulong ComputeHash()
    {
        ulong hash = 0;
        for (int sq = 0; sq < 64; sq++)
        {
            if (Squares[sq] != 0)
            {
                hash ^= Key(Squares[sq], sq);
            }
        }
        hash ^= castleKeys[Castling];
        if (EpSquare >= 0)
        {
            hash ^= epKeys[EpSquare & 7];
        }
        if (Side == Pc.Black)
        {
            hash ^= sideKey;
        }
        return hash;
    }

    // ---- Attacks ----

    static readonly int[] knightDf = { 1, 2, 2, 1, -1, -2, -2, -1 };
    static readonly int[] knightDr = { 2, 1, -1, -2, -2, -1, 1, 2 };
    static readonly int[] kingDf = { 1, 1, 0, -1, -1, -1, 0, 1 };
    static readonly int[] kingDr = { 0, 1, 1, 1, 0, -1, -1, -1 };
    static readonly int[] rookDf = { 1, -1, 0, 0 };
    static readonly int[] rookDr = { 0, 0, 1, -1 };
    static readonly int[] bishopDf = { 1, 1, -1, -1 };
    static readonly int[] bishopDr = { 1, -1, 1, -1 };

    int At(int file, int rank)
    {
        return file < 0 || file > 7 || rank < 0 || rank > 7 ? -1 : Squares[rank * 8 + file];
    }

    // True if any piece of color `by` attacks sq.
    public bool IsAttacked(int sq, int by)
    {
        int f = sq & 7;
        int r = sq >> 3;
        int pawnRank = by == Pc.White ? r - 1 : r + 1;
        int pawn = Pc.Pawn | by;
        if (At(f - 1, pawnRank) == pawn || At(f + 1, pawnRank) == pawn)
        {
            return true;
        }
        int knight = Pc.Knight | by;
        int king = Pc.King | by;
        for (int i = 0; i < 8; i++)
        {
            if (At(f + knightDf[i], r + knightDr[i]) == knight || At(f + kingDf[i], r + kingDr[i]) == king)
            {
                return true;
            }
        }
        return Ray(f, r, rookDf, rookDr, Pc.Rook | by, Pc.Queen | by) || Ray(f, r, bishopDf, bishopDr, Pc.Bishop | by, Pc.Queen | by);
    }

    bool Ray(int f, int r, int[] df, int[] dr, int slider, int queen)
    {
        for (int d = 0; d < 4; d++)
        {
            int x = f + df[d];
            int y = r + dr[d];
            while (x >= 0 && x < 8 && y >= 0 && y < 8)
            {
                int piece = Squares[y * 8 + x];
                if (piece != 0)
                {
                    if (piece == slider || piece == queen)
                    {
                        return true;
                    }
                    break;
                }
                x += df[d];
                y += dr[d];
            }
        }
        return false;
    }

    public bool InCheck() => IsAttacked(kings[Side >> 3], Side ^ 8);

    // ---- Move generation ----

    // Pseudo-legal moves (may leave the king in check). capturesOnly also keeps promotions.
    public void Generate(List<Move> moves, bool capturesOnly = false)
    {
        int us = Side;
        int them = Side ^ 8;
        for (int sq = 0; sq < 64; sq++)
        {
            int piece = Squares[sq];
            if (piece == 0 || Pc.Color(piece) != us)
            {
                continue;
            }
            int f = sq & 7;
            int r = sq >> 3;
            switch (Pc.Type(piece))
            {
                case Pc.Pawn:
                    GeneratePawn(moves, sq, f, r, us, them, capturesOnly);
                    break;
                case Pc.Knight:
                    Steps(moves, sq, f, r, knightDf, knightDr, them, capturesOnly);
                    break;
                case Pc.King:
                    Steps(moves, sq, f, r, kingDf, kingDr, them, capturesOnly);
                    if (!capturesOnly)
                    {
                        GenerateCastles(moves, us, them);
                    }
                    break;
                case Pc.Bishop:
                    Slides(moves, sq, f, r, bishopDf, bishopDr, them, capturesOnly);
                    break;
                case Pc.Rook:
                    Slides(moves, sq, f, r, rookDf, rookDr, them, capturesOnly);
                    break;
                case Pc.Queen:
                    Slides(moves, sq, f, r, bishopDf, bishopDr, them, capturesOnly);
                    Slides(moves, sq, f, r, rookDf, rookDr, them, capturesOnly);
                    break;
            }
        }
    }

    void GeneratePawn(List<Move> moves, int sq, int f, int r, int us, int them, bool capturesOnly)
    {
        int dir = us == Pc.White ? 1 : -1;
        int startRank = us == Pc.White ? 1 : 6;
        int lastRank = us == Pc.White ? 7 : 0;
        int ahead = (r + dir) * 8 + f;
        if (Squares[ahead] == 0)
        {
            if (r + dir == lastRank)
            {
                AddPromotions(moves, sq, ahead, 0);
            }
            else if (!capturesOnly)
            {
                moves.Add(new Move(sq, ahead));
                int two = (r + 2 * dir) * 8 + f;
                if (r == startRank && Squares[two] == 0)
                {
                    moves.Add(new Move(sq, two, 0, Move.DoublePush));
                }
            }
        }
        for (int side = -1; side <= 1; side += 2)
        {
            int x = f + side;
            if (x < 0 || x > 7)
            {
                continue;
            }
            int target = (r + dir) * 8 + x;
            int victim = Squares[target];
            if (victim != 0 && Pc.Color(victim) == them)
            {
                if (r + dir == lastRank)
                {
                    AddPromotions(moves, sq, target, Move.Capture);
                }
                else
                {
                    moves.Add(new Move(sq, target, 0, Move.Capture));
                }
            }
            else if (target == EpSquare)
            {
                moves.Add(new Move(sq, target, 0, Move.EnPassant));
            }
        }
    }

    static void AddPromotions(List<Move> moves, int from, int to, int flags)
    {
        moves.Add(new Move(from, to, Pc.Queen, flags));
        moves.Add(new Move(from, to, Pc.Knight, flags));
        moves.Add(new Move(from, to, Pc.Rook, flags));
        moves.Add(new Move(from, to, Pc.Bishop, flags));
    }

    void Steps(List<Move> moves, int sq, int f, int r, int[] df, int[] dr, int them, bool capturesOnly)
    {
        for (int i = 0; i < df.Length; i++)
        {
            int x = f + df[i];
            int y = r + dr[i];
            if (x < 0 || x > 7 || y < 0 || y > 7)
            {
                continue;
            }
            int target = y * 8 + x;
            int victim = Squares[target];
            if (victim == 0)
            {
                if (!capturesOnly)
                {
                    moves.Add(new Move(sq, target));
                }
            }
            else if (Pc.Color(victim) == them)
            {
                moves.Add(new Move(sq, target, 0, Move.Capture));
            }
        }
    }

    void Slides(List<Move> moves, int sq, int f, int r, int[] df, int[] dr, int them, bool capturesOnly)
    {
        for (int d = 0; d < 4; d++)
        {
            int x = f + df[d];
            int y = r + dr[d];
            while (x >= 0 && x < 8 && y >= 0 && y < 8)
            {
                int target = y * 8 + x;
                int victim = Squares[target];
                if (victim == 0)
                {
                    if (!capturesOnly)
                    {
                        moves.Add(new Move(sq, target));
                    }
                }
                else
                {
                    if (Pc.Color(victim) == them)
                    {
                        moves.Add(new Move(sq, target, 0, Move.Capture));
                    }
                    break;
                }
                x += df[d];
                y += dr[d];
            }
        }
    }

    void GenerateCastles(List<Move> moves, int us, int them)
    {
        int home = us == Pc.White ? 0 : 56;
        int shortRight = us == Pc.White ? WhiteShort : BlackShort;
        int longRight = us == Pc.White ? WhiteLong : BlackLong;
        if (kings[us >> 3] != home + 4 || (Castling & (shortRight | longRight)) == 0 || IsAttacked(home + 4, them))
        {
            return;
        }
        if ((Castling & shortRight) != 0 && Squares[home + 7] == (Pc.Rook | us)
            && Squares[home + 5] == 0 && Squares[home + 6] == 0
            && !IsAttacked(home + 5, them) && !IsAttacked(home + 6, them))
        {
            moves.Add(new Move(home + 4, home + 6, 0, Move.Castle));
        }
        if ((Castling & longRight) != 0 && Squares[home] == (Pc.Rook | us)
            && Squares[home + 1] == 0 && Squares[home + 2] == 0 && Squares[home + 3] == 0
            && !IsAttacked(home + 3, them) && !IsAttacked(home + 2, them))
        {
            moves.Add(new Move(home + 4, home + 2, 0, Move.Castle));
        }
    }

    public List<Move> LegalMoves()
    {
        List<Move> pseudo = new List<Move>(48);
        Generate(pseudo);
        List<Move> legal = new List<Move>(pseudo.Count);
        foreach (Move move in pseudo)
        {
            if (MakeIfLegal(move))
            {
                Unmake();
                legal.Add(move);
            }
        }
        return legal;
    }

    public bool HasLegalMove()
    {
        List<Move> pseudo = new List<Move>(48);
        Generate(pseudo);
        foreach (Move move in pseudo)
        {
            if (MakeIfLegal(move))
            {
                Unmake();
                return true;
            }
        }
        return false;
    }

    // ---- Make / unmake ----

    // Plays a pseudo-legal move; undoes it and returns false if it leaves the mover in check.
    public bool MakeIfLegal(Move move)
    {
        int us = Side;
        Make(move);
        if (IsAttacked(kings[us >> 3], Side))
        {
            Unmake();
            return false;
        }
        return true;
    }

    public void Make(Move move)
    {
        int us = Side;
        int them = us ^ 8;
        int piece = Squares[move.From];
        Undo undo = new Undo
        {
            Move = move,
            Captured = Squares[move.To],
            Castling = Castling,
            Ep = EpSquare,
            Halfmove = Halfmove,
            Hash = Hash,
        };

        Hash ^= Key(piece, move.From);
        Squares[move.From] = 0;
        if ((move.Flags & Move.EnPassant) != 0)
        {
            int capturedSq = move.To + (us == Pc.White ? -8 : 8);
            undo.Captured = Squares[capturedSq];
            Hash ^= Key(undo.Captured, capturedSq);
            Squares[capturedSq] = 0;
        }
        else if (undo.Captured != 0)
        {
            Hash ^= Key(undo.Captured, move.To);
        }
        int placed = move.Promo != 0 ? move.Promo | us : piece;
        Squares[move.To] = placed;
        Hash ^= Key(placed, move.To);

        if (Pc.Type(piece) == Pc.King)
        {
            kings[us >> 3] = move.To;
            if ((move.Flags & Move.Castle) != 0)
            {
                bool kingSide = move.To > move.From;
                int rookFrom = kingSide ? move.From + 3 : move.From - 4;
                int rookTo = kingSide ? move.From + 1 : move.From - 1;
                int rook = Squares[rookFrom];
                Squares[rookFrom] = 0;
                Squares[rookTo] = rook;
                Hash ^= Key(rook, rookFrom) ^ Key(rook, rookTo);
            }
        }

        Hash ^= castleKeys[Castling];
        Castling &= castleMask[move.From] & castleMask[move.To];
        Hash ^= castleKeys[Castling];

        if (EpSquare >= 0)
        {
            Hash ^= epKeys[EpSquare & 7];
        }
        EpSquare = -1;
        if ((move.Flags & Move.DoublePush) != 0)
        {
            int f = move.To & 7;
            int enemyPawn = Pc.Pawn | them;
            bool capturable = (f > 0 && Squares[move.To - 1] == enemyPawn) || (f < 7 && Squares[move.To + 1] == enemyPawn);
            if (capturable)
            {
                EpSquare = (move.From + move.To) / 2;
                Hash ^= epKeys[EpSquare & 7];
            }
        }

        Halfmove = Pc.Type(piece) == Pc.Pawn || undo.Captured != 0 ? 0 : Halfmove + 1;
        if (us == Pc.Black)
        {
            Fullmove++;
        }
        Side = them;
        Hash ^= sideKey;
        history.Add(undo);
    }

    public void Unmake()
    {
        Undo undo = history[history.Count - 1];
        history.RemoveAt(history.Count - 1);
        Move move = undo.Move;
        Side ^= 8;
        int us = Side;
        int placed = Squares[move.To];
        int piece = move.Promo != 0 ? Pc.Pawn | us : placed;
        Squares[move.From] = piece;
        if ((move.Flags & Move.EnPassant) != 0)
        {
            Squares[move.To] = 0;
            Squares[move.To + (us == Pc.White ? -8 : 8)] = undo.Captured;
        }
        else
        {
            Squares[move.To] = undo.Captured;
        }
        if (Pc.Type(piece) == Pc.King)
        {
            kings[us >> 3] = move.From;
            if ((move.Flags & Move.Castle) != 0)
            {
                bool kingSide = move.To > move.From;
                int rookFrom = kingSide ? move.From + 3 : move.From - 4;
                int rookTo = kingSide ? move.From + 1 : move.From - 1;
                Squares[rookFrom] = Squares[rookTo];
                Squares[rookTo] = 0;
            }
        }
        Castling = undo.Castling;
        EpSquare = undo.Ep;
        Halfmove = undo.Halfmove;
        Hash = undo.Hash;
        if (us == Pc.Black)
        {
            Fullmove--;
        }
    }

    // ---- Game state ----

    // How many times the current position has occurred (1 = first time).
    public int RepetitionCount()
    {
        int count = 1;
        int limit = Math.Min(Halfmove, history.Count);
        for (int i = 2; i <= limit; i += 2)
        {
            if (history[history.Count - i].Hash == Hash)
            {
                count++;
            }
        }
        return count;
    }

    public bool InsufficientMaterial()
    {
        int minors = 0;
        int bishopColors = 0;
        int bishops = 0;
        for (int sq = 0; sq < 64; sq++)
        {
            int type = Pc.Type(Squares[sq]);
            if (type == Pc.Pawn || type == Pc.Rook || type == Pc.Queen)
            {
                return false;
            }
            if (type == Pc.Knight || type == Pc.Bishop)
            {
                minors++;
            }
            if (type == Pc.Bishop)
            {
                bishops++;
                bishopColors |= 1 << (((sq >> 3) + (sq & 7)) & 1);
            }
        }
        // K v K, K+minor v K, or only bishops all on one square color.
        return minors <= 1 || (bishops == minors && bishopColors != 3);
    }

    public GameStatus Status()
    {
        if (!HasLegalMove())
        {
            return InCheck() ? GameStatus.Checkmate : GameStatus.Stalemate;
        }
        if (Halfmove >= 100)
        {
            return GameStatus.FiftyMoves;
        }
        if (RepetitionCount() >= 3)
        {
            return GameStatus.Repetition;
        }
        if (InsufficientMaterial())
        {
            return GameStatus.InsufficientMaterial;
        }
        return GameStatus.Ongoing;
    }

    // ---- Notation ----

    public Move? ParseUci(string uci)
    {
        if (uci == null || uci.Length < 4)
        {
            return null;
        }
        int from = Move.ParseSquare(uci, 0);
        int to = Move.ParseSquare(uci, 2);
        int promo = uci.Length > 4 ? " pnbrqk".IndexOf(char.ToLowerInvariant(uci[4])) : 0;
        foreach (Move move in LegalMoves())
        {
            if (move.From == from && move.To == to && move.Promo == Math.Max(0, promo))
            {
                return move;
            }
        }
        return null;
    }

    // Plays a UCI move if it is legal here.
    public bool TryPlayUci(string uci)
    {
        Move? move = ParseUci(uci);
        if (move == null)
        {
            return false;
        }
        Make(move.Value);
        return true;
    }

    public string San(Move move)
    {
        return San(move, LegalMoves());
    }

    public string San(Move move, List<Move> legal)
    {
        string text;
        int piece = Squares[move.From];
        int type = Pc.Type(piece);
        if ((move.Flags & Move.Castle) != 0)
        {
            text = move.To > move.From ? "O-O" : "O-O-O";
        }
        else if (type == Pc.Pawn)
        {
            text = move.IsCapture ? ((char)('a' + (move.From & 7))).ToString() + "x" : "";
            text += Move.SquareName(move.To);
            if (move.Promo != 0)
            {
                text += "=" + Pc.Letter(move.Promo);
            }
        }
        else
        {
            text = Pc.Letter(type).ToString();
            bool ambiguous = false;
            bool sameFile = false;
            bool sameRank = false;
            foreach (Move other in legal)
            {
                if (other.To == move.To && other.From != move.From && Squares[other.From] == piece)
                {
                    ambiguous = true;
                    sameFile |= (other.From & 7) == (move.From & 7);
                    sameRank |= (other.From >> 3) == (move.From >> 3);
                }
            }
            if (ambiguous)
            {
                if (!sameFile)
                {
                    text += (char)('a' + (move.From & 7));
                }
                else if (!sameRank)
                {
                    text += (char)('1' + (move.From >> 3));
                }
                else
                {
                    text += Move.SquareName(move.From);
                }
            }
            text += (move.IsCapture ? "x" : "") + Move.SquareName(move.To);
        }
        Make(move);
        if (InCheck())
        {
            text += HasLegalMove() ? "+" : "#";
        }
        Unmake();
        return text;
    }

    public long Perft(int depth)
    {
        if (depth == 0)
        {
            return 1;
        }
        List<Move> moves = new List<Move>(48);
        Generate(moves);
        long nodes = 0;
        foreach (Move move in moves)
        {
            if (MakeIfLegal(move))
            {
                nodes += depth == 1 ? 1 : Perft(depth - 1);
                Unmake();
            }
        }
        return nodes;
    }
}
