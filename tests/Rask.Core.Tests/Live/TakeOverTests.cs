namespace Rask.Core.Tests.Live;

/// <summary>
///     A reader ticks and types on a published page before its app is there. What the app never listens to stays as he left it when the first frame comes; what it does
///     listen to shows what the app holds, for it heard nothing and the two would disagree. In a browser: <c>FrontCardsTests</c>.
/// </summary>
public sealed class TakeOverTests
{
    [Theory]
    [InlineData("tickedStays")]
    [InlineData("untickedStays")]
    [InlineData("laterFrameRules")]
    [InlineData("heardBoxIsTheApps")]
    [InlineData("heardAroundIsTheApps")]
    [InlineData("newsWins")]
    [InlineData("textStays")]
    [InlineData("heardTextIsTheApps")]
    [InlineData("newTextWins")]
    public void The_first_frame_leaves_the_reader_his_own_fields(string what) =>
        Assert.True(ScriptFixture.Run("TakeOverFixture").GetProperty(what).GetBoolean(), what);
}
