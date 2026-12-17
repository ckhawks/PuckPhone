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
