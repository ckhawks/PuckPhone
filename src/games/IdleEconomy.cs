using System;

namespace PuckPhone;

// Saved progress for Zam Tycoon. Plain fields so Newtonsoft can round-trip it.
public sealed class IdleState
{
    public double Cash;
    // Earned this run (reset by selling the rink) and over all time (never reset).
    public double RunEarned;
    public double Lifetime;
    public int[] Owned = new int[IdleEconomy.Generators.Length];
    public int ShovelLevel;
    public int Banners;
    public long Scrapes;
    public long SavedAtMs;

    // Older saves may have fewer generators; never index past the array.
    public void Normalize()
    {
        if (Owned == null)
        {
            Owned = new int[IdleEconomy.Generators.Length];
        }
        if (Owned.Length != IdleEconomy.Generators.Length)
        {
            int[] fixedOwned = new int[IdleEconomy.Generators.Length];
            Array.Copy(Owned, fixedOwned, Math.Min(Owned.Length, fixedOwned.Length));
            Owned = fixedOwned;
        }
        if (double.IsNaN(Cash) || double.IsInfinity(Cash) || Cash < 0)
        {
            Cash = 0;
        }
        // Saves from before the MAX_BANNERS cap could overflow to negative banners, which made all
        // income negative. Lifetime survived that, so the real count can be worked out again.
        if (Banners < 0)
        {
            Banners = IdleEconomy.BannersEarned(Lifetime);
            RunEarned = Math.Max(0, RunEarned);
        }
    }

    // Back to a brand new game, banners and all.
    public void Reset(long nowMs)
    {
        Cash = 0;
        RunEarned = 0;
        Lifetime = 0;
        Owned = new int[IdleEconomy.Generators.Length];
        ShovelLevel = 0;
        Banners = 0;
        Scrapes = 0;
        SavedAtMs = nowMs;
    }

    public void Earn(double amount)
    {
        Cash += amount;
        RunEarned += amount;
        Lifetime += amount;
    }
}

// The numbers behind Zam Tycoon. No Unity here so the tests can run it.
public static class IdleEconomy
{
    public sealed class Generator
    {
        public readonly string Name;
        public readonly string Flavor;
        public readonly double BaseCost;
        public readonly double BaseRate;

        public Generator(string name, string flavor, double baseCost, double baseRate)
        {
            Name = name;
            Flavor = flavor;
            BaseCost = baseCost;
            BaseRate = baseRate;
        }
    }

    public static readonly Generator[] Generators =
    {
        new Generator("Rink Rat", "A kid with a shovel. Paid in hot chocolate.", 15, 0.1),
        new Generator("Used Zamboni", "Smells like diesel and broken dreams.", 100, 1),
        new Generator("Skate Sharpener", "Charges $12 a pair. Ruins about half.", 1_100, 8),
        new Generator("Beer League", "Rents the ice at 11:45 PM. Never leaves.", 12_000, 47),
        new Generator("Gary the Walrus", "Mascot. The kids fear him. Sales are up.", 130_000, 260),
        new Generator("Puck Mine", "Pucks don't grow on trees. They are mined.", 1_400_000, 1_400),
        new Generator("Pond Franchise", "Exclusive rights to frozen water.", 20_000_000, 7_800),
        new Generator("Naming Rights", "Welcome to the Big Puck Energy Center.", 330_000_000, 44_000),
        new Generator("Zamboni Fleet", "They drive in formation. Nobody asked them to.", 5_100_000_000, 260_000),
        new Generator("A Glacier", "It was on sale.", 75_000_000_000, 1_600_000),
    };

    public const double GROWTH = 1.15;
    // Each generator doubles its output at these counts.
    public static readonly int[] Milestones = { 25, 50, 100, 200, 300, 400 };
    public const double OFFLINE_CAP_SECONDS = 24 * 3600;
    public const double BANNER_BONUS = 0.1;
    public const double BANNER_UNIT = 1_000_000;
    public const int MAX_BANNERS = int.MaxValue;

    public static double Cost(int generator, int owned)
    {
        return Generators[generator].BaseCost * Math.Pow(GROWTH, owned);
    }

    // Price of buying `count` more at once (a geometric series).
    public static double CostOf(int generator, int owned, int count)
    {
        if (count <= 0)
        {
            return 0;
        }
        return Cost(generator, owned) * (Math.Pow(GROWTH, count) - 1) / (GROWTH - 1);
    }

    public static int MaxAffordable(int generator, int owned, double cash)
    {
        double first = Cost(generator, owned);
        if (cash < first)
        {
            return 0;
        }
        int count = (int)Math.Floor(Math.Log(cash * (GROWTH - 1) / first + 1) / Math.Log(GROWTH));
        // Floating point can land one off either way at the boundary.
        while (count > 0 && CostOf(generator, owned, count) > cash)
        {
            count--;
        }
        while (CostOf(generator, owned, count + 1) <= cash)
        {
            count++;
        }
        return count;
    }

    public static double MilestoneMultiplier(int owned)
    {
        double multiplier = 1;
        foreach (int milestone in Milestones)
        {
            if (owned >= milestone)
            {
                multiplier *= 2;
            }
        }
        return multiplier;
    }

    // The next count that doubles output, or 0 past the last one.
    public static int NextMilestone(int owned)
    {
        foreach (int milestone in Milestones)
        {
            if (owned < milestone)
            {
                return milestone;
            }
        }
        return 0;
    }

    public static double BannerMultiplier(int banners)
    {
        return 1 + BANNER_BONUS * banners;
    }

    public static double RateOf(IdleState state, int generator)
    {
        int owned = state.Owned[generator];
        return Generators[generator].BaseRate * owned * MilestoneMultiplier(owned) * BannerMultiplier(state.Banners);
    }

    public static double TotalRate(IdleState state)
    {
        double total = 0;
        for (int i = 0; i < Generators.Length; i++)
        {
            total += RateOf(state, i);
        }
        return total;
    }

    // A scrape pays a doubling base per shovel level, plus a slice of the per-second rate so it
    // stays worth pressing late in the game. The rate already includes the banner bonus; applying it
    // twice makes laps pay with the square of banners, and earnings run away within an hour.
    public static double ScrapeValue(IdleState state)
    {
        return Math.Pow(2, state.ShovelLevel) * BannerMultiplier(state.Banners) + 0.03 * TotalRate(state);
    }

    public static double ShovelCost(int level)
    {
        return 50 * Math.Pow(9, level);
    }

    public static double OfflineEarnings(double rate, double secondsAway)
    {
        if (secondsAway <= 0 || double.IsNaN(secondsAway))
        {
            return 0;
        }
        return rate * Math.Min(secondsAway, OFFLINE_CAP_SECONDS);
    }

    // Banners are worth the square root of all-time earnings, in millions. Capped before the cast:
    // in the game's runtime a double too big for an int turns into int.MinValue.
    public static int BannersEarned(double lifetime)
    {
        return lifetime <= 0 ? 0 : (int)Math.Min(MAX_BANNERS, Math.Floor(Math.Sqrt(lifetime / BANNER_UNIT)));
    }

    public static int BannersToClaim(IdleState state)
    {
        return Math.Max(0, BannersEarned(state.Lifetime) - state.Banners);
    }

    // Sell the rink: keep all-time earnings and banners, start the run over.
    public static void Prestige(IdleState state)
    {
        state.Banners += BannersToClaim(state);
        state.Cash = 0;
        state.RunEarned = 0;
        state.ShovelLevel = 0;
        state.Owned = new int[Generators.Length];
    }

    static readonly string[] Suffixes = { "", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc" };

    // 999, 1.23K, 45.6M, 789B. Small values get one decimal when asked (rates like 0.3/s).
    public static string Format(double value, bool smallDecimals = false)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return "0";
        }
        string sign = value < 0 ? "-" : "";
        value = Math.Abs(value);
        if (value < 1000)
        {
            if (smallDecimals && value < 100 && value != Math.Floor(value))
            {
                return sign + (Math.Floor(value * 10) / 10).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            }
            return sign + Math.Floor(value).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        }
        int tier = (int)Math.Floor(Math.Log10(value) / 3);
        double scaled = value / Math.Pow(1000, tier);
        if (scaled >= 1000)
        {
            tier++;
            scaled /= 1000;
        }
        // Truncate rather than round, so 999.99K never shows as 1000K.
        string digits;
        if (scaled >= 100)
        {
            digits = (Math.Floor(scaled)).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        }
        else if (scaled >= 10)
        {
            digits = (Math.Floor(scaled * 10) / 10).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            digits = (Math.Floor(scaled * 100) / 100).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }
        if (tier >= Suffixes.Length)
        {
            return sign + value.ToString("0.00e0", System.Globalization.CultureInfo.InvariantCulture);
        }
        return sign + digits + Suffixes[tier];
    }

    // "2h 13m", "45m", "30s" for the welcome-back card.
    public static string FormatDuration(double seconds)
    {
        long total = (long)Math.Max(0, seconds);
        if (total >= 3600)
        {
            return $"{total / 3600}h {total / 60 % 60}m";
        }
        if (total >= 60)
        {
            return $"{total / 60}m";
        }
        return $"{total}s";
    }
}
