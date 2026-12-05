using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class ActivityCatalogTests
{
    [Fact]
    public void Count_MatchesTheGoldSrcActivityEnum()
    {
        // ACT_IDLE(1) 到 ACT_FLINCH_RIGHTLEG(76) 共 76 个内置活动，另有 0 号 None。
        Assert.Equal(76, ActivityCatalog.Count);
        Assert.Equal("ACT_IDLE", ActivityCatalog.TryGetName(1, out string first) ? first : string.Empty);
        Assert.True(ActivityCatalog.TryGetName(76, out string last));
        Assert.Equal("ACT_FLINCH_RIGHTLEG", last);
        Assert.False(ActivityCatalog.TryGetName(77, out _));
    }

    [Theory]
    [InlineData(0, "None (0)")]
    [InlineData(1, "ACT_IDLE (1)")]
    [InlineData(4, "ACT_RUN (4)")]
    [InlineData(76, "ACT_FLINCH_RIGHTLEG (76)")]
    [InlineData(300, "ACT_300")]
    [InlineData(-5, "ACT_-5")]
    public void Format_ShowsBuiltInNamesAndCustomValues(int activity, string expected)
        => Assert.Equal(expected, ActivityCatalog.Format(activity));

    [Theory]
    [InlineData("None (0)", 0)]
    [InlineData("ACT_IDLE (1)", 1)]
    [InlineData("ACT_RUN (4)", 4)]
    [InlineData("ACT_FLINCH_RIGHTLEG (76)", 76)]
    [InlineData("ACT_300", 300)]
    [InlineData(" ACT_-5 ", -5)]
    public void TryParse_ReadsListEntriesAndCustomSyntax(string text, int expected)
    {
        Assert.True(ActivityCatalog.TryParse(text, out int activity));
        Assert.Equal(expected, activity);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ACT_")]
    [InlineData("ACT_IDLE")]
    [InlineData("idle")]
    public void TryParse_RejectsUnsupportedText(string text)
        => Assert.False(ActivityCatalog.TryParse(text, out _));
}
