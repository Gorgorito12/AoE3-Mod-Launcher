using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The countdown as it is told: one number for whoever plays, two for whoever only watches.</summary>
public class ObserverCountdownTests
{
    private const int Waits = ObserverCountdown.OpensLaterMs;

    [Theory]
    [InlineData(17_000, CountdownStep.Match, 5)]
    [InlineData(16_001, CountdownStep.Match, 5)]
    [InlineData(16_000, CountdownStep.Match, 4)]
    [InlineData(12_001, CountdownStep.Match, 1)]
    [InlineData(12_000, CountdownStep.MyGame, 12)]
    [InlineData(1_000, CountdownStep.MyGame, 1)]
    [InlineData(1, CountdownStep.MyGame, 1)]
    public void AnObserver_CountsTheMatchAndThenHisOwnGame(int remaining, CountdownStep step, int seconds)
        => Assert.Equal(new CountdownNow(step, seconds), ObserverCountdown.At(remaining, Waits));

    /// <summary>The number a player reads is the one it always was: what is left, rounded up, never 0.</summary>
    [Theory]
    [InlineData(5_000, 5)]
    [InlineData(4_999, 5)]
    [InlineData(4_000, 4)]
    [InlineData(1, 1)]
    public void APlayer_ReadsOneCount(int remaining, int seconds)
        => Assert.Equal(new CountdownNow(CountdownStep.Match, seconds), ObserverCountdown.At(remaining, 0));

    [Fact]
    public void TheGameStillOpensTwelveSecondsLater() => Assert.Equal(12_000, ObserverCountdown.OpensLaterMs);
}
