using System;
using System.Collections.Generic;

namespace PuckPhone;

// Rules for Zam Snake: a Zamboni on a grid collects pucks, each one adds a trailer behind it.
// Hitting the boards or your own trailers ends the run. No Unity here so the tests can run it.
public sealed class ZamSnake
{
    public enum Dir
    {
        Up,
        Down,
        Left,
        Right,
    }

    public enum Result
    {
        None,
        Ate,
        AteGolden,
        Died,
    }

    public struct Cell : IEquatable<Cell>
    {
        public int X;
        public int Y;

        public Cell(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(Cell other) => X == other.X && Y == other.Y;

        public override bool Equals(object obj) => obj is Cell other && Equals(other);

        public override int GetHashCode() => X * 397 ^ Y;
    }

    public const int GOLDEN_STEPS = 35;

    public readonly int Width;
    public readonly int Height;
    // Head first.
    public readonly List<Cell> Body = new List<Cell>();
    public Cell Puck;
    public Cell? Golden;
    public int GoldenLeft;
    public int Score;
    public bool Dead;
    public Dir Heading = Dir.Up;

    readonly Queue<Dir> turns = new Queue<Dir>();
    readonly Random random;
    int grow;

    public ZamSnake(int width, int height, int seed)
    {
        Width = width;
        Height = height;
        random = new Random(seed);
        int x = width / 2;
        int y = height - 4;
        Body.Add(new Cell(x, y));
        Body.Add(new Cell(x, y + 1));
        Body.Add(new Cell(x, y + 2));
        Puck = FreeCell();
    }

    // Faster as the score climbs, with a floor so it stays playable.
    public float Interval => Math.Max(0.065f, 0.16f - Score * 0.0035f);

    // Up to two turns are queued so quick double taps (a U-turn) both land. A turn straight back
    // into yourself, or the way you already go, is ignored.
    public void Turn(Dir direction)
    {
        Dir last = turns.Count > 0 ? LastQueued() : Heading;
        if (direction == last || Opposite(direction) == last || turns.Count >= 2)
        {
            return;
        }
        turns.Enqueue(direction);
    }

    Dir LastQueued()
    {
        Dir last = Heading;
        foreach (Dir d in turns)
        {
            last = d;
        }
        return last;
    }

    static Dir Opposite(Dir d)
    {
        switch (d)
        {
            case Dir.Up:
                return Dir.Down;
            case Dir.Down:
                return Dir.Up;
            case Dir.Left:
                return Dir.Right;
            default:
                return Dir.Left;
        }
    }

    public static Cell Offset(Dir d)
    {
        switch (d)
        {
            case Dir.Up:
                return new Cell(0, -1);
            case Dir.Down:
                return new Cell(0, 1);
            case Dir.Left:
                return new Cell(-1, 0);
            default:
                return new Cell(1, 0);
        }
    }

    public Result Step()
    {
        if (Dead)
        {
            return Result.Died;
        }
        if (turns.Count > 0)
        {
            Heading = turns.Dequeue();
        }
        Cell offset = Offset(Heading);
        Cell head = new Cell(Body[0].X + offset.X, Body[0].Y + offset.Y);
        if (head.X < 0 || head.Y < 0 || head.X >= Width || head.Y >= Height)
        {
            Dead = true;
            return Result.Died;
        }
        // The last trailer moves out of the way this step unless the train is growing.
        int checkUpTo = grow > 0 ? Body.Count : Body.Count - 1;
        for (int i = 0; i < checkUpTo; i++)
        {
            if (Body[i].Equals(head))
            {
                Dead = true;
                return Result.Died;
            }
        }
        Body.Insert(0, head);
        if (grow > 0)
        {
            grow--;
        }
        else
        {
            Body.RemoveAt(Body.Count - 1);
        }

        Result result = Result.None;
        if (head.Equals(Puck))
        {
            Score++;
            grow++;
            result = Result.Ate;
            Puck = FreeCell();
            // Now and then a golden puck appears for a short while.
            if (Golden == null && random.NextDouble() < 0.18)
            {
                Golden = FreeCell();
                GoldenLeft = GOLDEN_STEPS;
            }
        }
        else if (Golden.HasValue && head.Equals(Golden.Value))
        {
            Score += 3;
            grow += 2;
            result = Result.AteGolden;
            Golden = null;
        }
        if (Golden.HasValue && --GoldenLeft <= 0)
        {
            Golden = null;
        }
        return result;
    }

    Cell FreeCell()
    {
        for (int attempt = 0; attempt < 500; attempt++)
        {
            Cell c = new Cell(random.Next(Width), random.Next(Height));
            if (!Body.Contains(c) && !c.Equals(Puck) && !(Golden.HasValue && Golden.Value.Equals(c)))
            {
                return c;
            }
        }
        // A nearly full rink: scan for any free cell.
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                Cell c = new Cell(x, y);
                if (!Body.Contains(c))
                {
                    return c;
                }
            }
        }
        return Body[Body.Count - 1];
    }
}
