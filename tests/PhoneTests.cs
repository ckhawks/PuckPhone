using System;
using System.Collections.Generic;
using PuckPhone;
using Xunit;

public class PhoneNumberTests
{
    [Theory]
    [InlineData("TRL-48217", "TRL-48217")]
    [InlineData("trl 48217", "TRL-48217")]
    [InlineData("trl48217", "TRL-48217")]
    [InlineData("na-00001", "NA-00001")]
    [InlineData("PUCK-12345", "PUCK-12345")]
    public void Normalizes(string input, string expected)
    {
        Assert.Equal(expected, PhoneNumber.Normalize(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("T-48217")]
    [InlineData("TOAST-48217")]
    [InlineData("TRL-4821")]
    [InlineData("TRL-482170")]
    [InlineData("48217-TRL")]
    [InlineData("TR1-48217")]
    [InlineData("(312) 555-0192")]
    public void Rejects(string input)
    {
        Assert.Null(PhoneNumber.Normalize(input));
    }

    [Fact]
    public void TagIsLettersBeforeDash()
    {
        Assert.Equal("TRL", PhoneNumber.Tag("TRL-48217"));
        Assert.Equal("", PhoneNumber.Tag(""));
    }
}

public class QuickReplyTests
{
    static ReplyContext Base()
    {
        return new ReplyContext
        {
            InGame = true,
            SinceIScored = -1,
            SinceMyTeamScored = -1,
            SinceTheyScored = -1,
        };
    }

    [Fact]
    public void JustScoredComesFirst()
    {
        ReplyContext c = Base();
        c.SinceIScored = 5;
        c.MyScore = 5;
        c.TheirScore = 0;
        List<string> replies = QuickReplies.Build(c, new Random(1));
        Assert.Contains(replies[0], new[] { "i just scored", "did u see that (u didnt)", "im him" });
    }

    [Fact]
    public void LosingBigFillsTheScore()
    {
        ReplyContext c = Base();
        c.MyScore = 1;
        c.TheirScore = 5;
        bool sawDiff = false;
        for (int seed = 0; seed < 50; seed++)
        {
            List<string> replies = QuickReplies.Build(c, new Random(seed));
            if (replies.Contains("were down 4 but its fine"))
            {
                sawDiff = true;
            }
            Assert.DoesNotContain(replies, r => r.Contains("{"));
        }
        Assert.True(sawDiff);
    }

    [Fact]
    public void CapsContextualAndAlwaysEndsWithDefaults()
    {
        ReplyContext c = Base();
        c.SinceIScored = 1;
        c.IsGoalie = true;
        c.SenderOnSameServer = true;
        c.UnansweredCount = 5;
        c.MyScore = 9;
        List<string> replies = QuickReplies.Build(c, new Random(3));
        Assert.Equal("who is this", replies[replies.Count - 1]);
        Assert.True(replies.Count <= QuickReplies.MAX_CONTEXTUAL + 5);
    }

    [Fact]
    public void MenusSuggestWhereAreYouPlaying()
    {
        ReplyContext c = Base();
        c.InGame = false;
        List<string> replies = QuickReplies.Build(c, new Random(0));
        Assert.True(replies.Contains("where r u playing") || replies.Contains("in menus, whats up"));
    }

    [Fact]
    public void NoDuplicates()
    {
        ReplyContext c = Base();
        c.LastIncoming = "what server";
        List<string> replies = QuickReplies.Build(c, new Random(0));
        Assert.Equal(replies.Count, new HashSet<string>(replies).Count);
    }
}

public class SocialTextTests
{
    [Theory]
    [InlineData("  Celly\nloading   ", "Celly loading")]
    [InlineData("\t\t", "")]
    [InlineData(null, "")]
    [InlineData("Top shelf only", "Top shelf only")]
    public void CleansStatus(string input, string expected)
    {
        Assert.Equal(expected, SocialText.Clean(input, SocialText.MAX_STATUS));
    }

    [Fact]
    public void CapsLength()
    {
        Assert.Equal(60, SocialText.Clean(new string('x', 200), SocialText.MAX_STATUS).Length);
        // A cut that lands on a space does not leave it dangling.
        Assert.Equal("abc", SocialText.Clean("abc def", 4));
    }

    [Fact]
    public void IdeasFitTheLimit()
    {
        foreach (string idea in SocialText.StatusIdeas)
        {
            Assert.True(idea.Length <= SocialText.MAX_STATUS, idea);
            Assert.Equal(idea, SocialText.Clean(idea, SocialText.MAX_STATUS));
        }
    }

    [Fact]
    public void Remaining()
    {
        Assert.Equal("21h left", SocialText.Remaining(22 * 3600_000L - 1, 0));
        Assert.Equal("40m left", SocialText.Remaining(40 * 60_000L, 0));
        Assert.Equal("1m left", SocialText.Remaining(5, 0));
    }
}

public class StoryOrderTests
{
    static Story S(string id, string owner, long at, bool seen = false, long expires = 1_000_000)
    {
        return new Story { Id = id, SteamId = owner, At = at, ExpiresAt = expires, Seen = seen };
    }

    [Fact]
    public void GroupsDropsExpiredAndHidden()
    {
        List<Story> stories = new List<Story>
        {
            S("a2", "ann", 20),
            S("a1", "ann", 10),
            S("b1", "ben", 15, expires: 50),
            S("c1", "cat", 30),
        };
        var groups = StoryOrder.ByOwner(stories, 100, id => id != "cat");
        Assert.Single(groups);
        Assert.Equal(new[] { "a1", "a2" }, groups["ann"].ConvertAll(s => s.Id));
    }

    [Fact]
    public void UnseenFirstThenNewest()
    {
        List<Story> stories = new List<Story>
        {
            S("a1", "ann", 10, seen: true),
            S("b1", "ben", 5),
            S("c1", "cat", 30, seen: true),
            S("d1", "dan", 8),
        };
        var owners = StoryOrder.Owners(StoryOrder.ByOwner(stories, 0));
        Assert.Equal(new[] { "dan", "ben", "cat", "ann" }, owners);
    }

    [Fact]
    public void StartsAtFirstUnseen()
    {
        Assert.Equal(1, StoryOrder.StartIndex(new List<Story> { S("1", "a", 1, true), S("2", "a", 2), S("3", "a", 3) }));
        Assert.Equal(0, StoryOrder.StartIndex(new List<Story> { S("1", "a", 1, true), S("2", "a", 2, true) }));
    }
}
