using System;
using PuckPhone;
using Xunit;

public class IdleEconomyTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(999.9, "999")]
    [InlineData(1000, "1.00K")]
    [InlineData(12345, "12.3K")]
    [InlineData(123456, "123K")]
    [InlineData(999999, "999K")]
    [InlineData(1000000, "1.00M")]
    [InlineData(1500000000, "1.50B")]
    [InlineData(2.5e12, "2.50T")]
    [InlineData(-4200, "-4.20K")]
    public void FormatsBigNumbers(double value, string expected)
    {
        Assert.Equal(expected, IdleEconomy.Format(value));
    }

    [Fact]
    public void FormatsSmallRatesWithADecimal()
    {
        Assert.Equal("0.3", IdleEconomy.Format(0.3, true));
        Assert.Equal("12", IdleEconomy.Format(12, true));
        Assert.Equal("0", IdleEconomy.Format(0.3));
    }

    [Fact]
    public void FormatsPowersOfAThousandWithoutOverflowingTheTier()
    {
        for (int tier = 1; tier < 11; tier++)
        {
            string text = IdleEconomy.Format(Math.Pow(1000, tier));
            Assert.StartsWith("1.00", text);
        }
    }

    [Fact]
    public void CostGrowsFifteenPercentEach()
    {
        Assert.Equal(15, IdleEconomy.Cost(0, 0), 6);
        Assert.Equal(15 * 1.15, IdleEconomy.Cost(0, 1), 6);
        double ten = 0;
        for (int i = 0; i < 10; i++)
        {
            ten += IdleEconomy.Cost(0, 5 + i);
        }
        Assert.Equal(ten, IdleEconomy.CostOf(0, 5, 10), 6);
    }

    [Theory]
    [InlineData(0, 0, 14.99, 0)]
    [InlineData(0, 0, 15, 1)]
    [InlineData(1, 3, 1e6, -1)]
    [InlineData(2, 40, 1e12, -1)]
    public void MaxAffordableIsExact(int generator, int owned, double cash, int expected)
    {
        int count = IdleEconomy.MaxAffordable(generator, owned, cash);
        if (expected >= 0)
        {
            Assert.Equal(expected, count);
        }
        Assert.True(IdleEconomy.CostOf(generator, owned, count) <= cash);
        Assert.True(IdleEconomy.CostOf(generator, owned, count + 1) > cash);
    }

    [Fact]
    public void MilestonesDoubleOutput()
    {
        Assert.Equal(1, IdleEconomy.MilestoneMultiplier(24));
        Assert.Equal(2, IdleEconomy.MilestoneMultiplier(25));
        Assert.Equal(4, IdleEconomy.MilestoneMultiplier(50));
        Assert.Equal(25, IdleEconomy.NextMilestone(0));
        Assert.Equal(100, IdleEconomy.NextMilestone(50));
        Assert.Equal(0, IdleEconomy.NextMilestone(1000));
    }

    [Fact]
    public void OfflineEarningsAreCappedAtADay()
    {
        Assert.Equal(0, IdleEconomy.OfflineEarnings(10, -5));
        Assert.Equal(600, IdleEconomy.OfflineEarnings(10, 60));
        Assert.Equal(10 * 86400, IdleEconomy.OfflineEarnings(10, 7 * 86400));
    }

    [Fact]
    public void RateCountsOwnedMilestonesAndBanners()
    {
        IdleState state = new IdleState();
        state.Owned[1] = 25;
        Assert.Equal(50, IdleEconomy.TotalRate(state), 6);
        state.Banners = 5;
        Assert.Equal(75, IdleEconomy.TotalRate(state), 6);
    }

    [Fact]
    public void PrestigeKeepsLifetimeAndAddsBanners()
    {
        IdleState state = new IdleState();
        state.Earn(9_000_000);
        state.Owned[0] = 40;
        state.ShovelLevel = 3;
        Assert.Equal(3, IdleEconomy.BannersToClaim(state));
        IdleEconomy.Prestige(state);
        Assert.Equal(3, state.Banners);
        Assert.Equal(0, state.Cash);
        Assert.Equal(0, state.Owned[0]);
        Assert.Equal(0, state.ShovelLevel);
        Assert.Equal(9_000_000, state.Lifetime);
        Assert.Equal(0, IdleEconomy.BannersToClaim(state));
    }

    [Fact]
    public void NormalizeFixesOldSaves()
    {
        IdleState state = new IdleState { Owned = new[] { 3, 2 }, Cash = double.NaN };
        state.Normalize();
        Assert.Equal(IdleEconomy.Generators.Length, state.Owned.Length);
        Assert.Equal(3, state.Owned[0]);
        Assert.Equal(0, state.Cash);
    }

    [Fact]
    public void ResetClearsEverything()
    {
        IdleState state = new IdleState { Banners = 7, ShovelLevel = 4, Scrapes = 99 };
        state.Earn(5_000_000);
        state.Owned[2] = 12;
        state.Reset(1234);
        Assert.Equal(0, state.Cash);
        Assert.Equal(0, state.RunEarned);
        Assert.Equal(0, state.Lifetime);
        Assert.Equal(0, state.Banners);
        Assert.Equal(0, state.ShovelLevel);
        Assert.Equal(0, state.Scrapes);
        Assert.Equal(1234, state.SavedAtMs);
        Assert.All(state.Owned, owned => Assert.Equal(0, owned));
    }

    [Fact]
    public void ScrapeCountsBannerBonusOnce()
    {
        IdleState state = new IdleState { Banners = 10, ShovelLevel = 2 };
        state.Owned[1] = 10;
        // Shovel: 4 x2. Rate: 10/s x2, of which a lap pays 3%.
        Assert.Equal(8.6, IdleEconomy.ScrapeValue(state), 6);
    }

    // The original overflow only happens on the game's runtime; .NET 9 clamps the cast by itself.
    [Fact]
    public void HugeLifetimeCapsBannersAndIncomeStaysPositive()
    {
        IdleState state = new IdleState { Banners = 5 };
        state.Earn(5e24);
        IdleEconomy.Prestige(state);
        Assert.Equal(IdleEconomy.MAX_BANNERS, state.Banners);
        Assert.Equal(0, IdleEconomy.BannersToClaim(state));
        Assert.True(IdleEconomy.ScrapeValue(state) > 0);
    }

    [Fact]
    public void NormalizeRepairsOverflowedBanners()
    {
        IdleState state = new IdleState { Banners = int.MinValue, Lifetime = 9_000_000, Cash = -500, RunEarned = -500 };
        state.Normalize();
        Assert.Equal(3, state.Banners);
        Assert.Equal(0, state.Cash);
        Assert.Equal(0, state.RunEarned);
    }
}

public class ZamSnakeTests
{
    [Fact]
    public void MovesUpAndKeepsLength()
    {
        ZamSnake game = new ZamSnake(10, 12, 1);
        game.Puck = new ZamSnake.Cell(0, 0);
        ZamSnake.Cell head = game.Body[0];
        Assert.Equal(ZamSnake.Result.None, game.Step());
        Assert.Equal(new ZamSnake.Cell(head.X, head.Y - 1), game.Body[0]);
        Assert.Equal(3, game.Body.Count);
    }

    [Fact]
    public void IgnoresTurningStraightBack()
    {
        ZamSnake game = new ZamSnake(10, 12, 1);
        game.Puck = new ZamSnake.Cell(0, 0);
        game.Turn(ZamSnake.Dir.Down);
        game.Step();
        Assert.Equal(ZamSnake.Dir.Up, game.Heading);
        Assert.False(game.Dead);
    }

    [Fact]
    public void QueuesAQuickUTurn()
    {
        ZamSnake game = new ZamSnake(10, 12, 1);
        game.Puck = new ZamSnake.Cell(0, 0);
        game.Turn(ZamSnake.Dir.Left);
        game.Turn(ZamSnake.Dir.Down);
        game.Step();
        Assert.Equal(ZamSnake.Dir.Left, game.Heading);
        game.Step();
        Assert.Equal(ZamSnake.Dir.Down, game.Heading);
        Assert.False(game.Dead);
    }

    [Fact]
    public void EatingScoresAndGrows()
    {
        ZamSnake game = new ZamSnake(10, 12, 1);
        ZamSnake.Cell head = game.Body[0];
        game.Puck = new ZamSnake.Cell(head.X, head.Y - 1);
        Assert.Equal(ZamSnake.Result.Ate, game.Step());
        Assert.Equal(1, game.Score);
        game.Step();
        Assert.Equal(4, game.Body.Count);
        Assert.DoesNotContain(game.Puck, game.Body);
    }

    [Fact]
    public void BoardsEndTheRun()
    {
        ZamSnake game = new ZamSnake(10, 12, 1);
        game.Puck = new ZamSnake.Cell(0, 11);
        ZamSnake.Result result = ZamSnake.Result.None;
        for (int i = 0; i < 20 && result != ZamSnake.Result.Died; i++)
        {
            result = game.Step();
        }
        Assert.Equal(ZamSnake.Result.Died, result);
        Assert.True(game.Dead);
    }

    [Fact]
    public void RunningIntoATrailerEndsTheRun()
    {
        ZamSnake game = new ZamSnake(10, 12, 1);
        game.Body.Clear();
        // A long train heading up; turning round in a tight square hits it.
        for (int i = 0; i < 6; i++)
        {
            game.Body.Add(new ZamSnake.Cell(5, 5 + i));
        }
        game.Puck = new ZamSnake.Cell(0, 0);
        game.Turn(ZamSnake.Dir.Left);
        game.Step();
        game.Turn(ZamSnake.Dir.Down);
        game.Step();
        game.Turn(ZamSnake.Dir.Right);
        Assert.Equal(ZamSnake.Result.Died, game.Step());
    }

    [Fact]
    public void FollowingYourTailIsAllowed()
    {
        ZamSnake game = new ZamSnake(10, 12, 1);
        game.Body.Clear();
        // A 2x2 loop: the head moves into the cell the tail is leaving.
        game.Body.Add(new ZamSnake.Cell(5, 5));
        game.Body.Add(new ZamSnake.Cell(5, 6));
        game.Body.Add(new ZamSnake.Cell(4, 6));
        game.Body.Add(new ZamSnake.Cell(4, 5));
        game.Puck = new ZamSnake.Cell(0, 0);
        game.Turn(ZamSnake.Dir.Left);
        Assert.Equal(ZamSnake.Result.None, game.Step());
        Assert.False(game.Dead);
    }
}
