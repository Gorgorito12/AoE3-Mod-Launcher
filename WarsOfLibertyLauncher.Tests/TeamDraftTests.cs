using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The teams the host puts together before saving them (design 162, C).</summary>
public class TeamDraftTests
{
    private static KeyValuePair<string, int?>[] Room(params (string Id, int? Team)[] players)
        => players.Select(p => new KeyValuePair<string, int?>(p.Id, p.Team)).ToArray();

    private static readonly KeyValuePair<string, int?>[] Four = Room(("a", 1), ("b", 1), ("c", 2), ("d", 2));

    [Fact]
    public void TwoClicksCrossTwoPlayersAndTheFirstLeavesATeamTooFull()
    {
        var draft = new TeamDraft(Four, 2);
        Assert.Equal(TeamDraftNote.ClickAPlayer, draft.Note);
        Assert.False(draft.CanSave);

        draft.Cross("b");
        Assert.Equal((TeamDraftNote.TooMany, 2, 1), (draft.Note, draft.OverTeam, draft.OverBy));
        Assert.False(draft.CanSave);

        draft.Cross("c");
        Assert.Equal(TeamDraftNote.Complete, draft.Note);
        Assert.True(draft.CanSave);
        Assert.Equal((2, 1), (draft.TeamOf("b"), draft.TeamOf("c")));
        Assert.Equal(4, draft.Teams.Count);
    }

    [Fact]
    public void PuttingThemBackIsNoChange()
    {
        var draft = new TeamDraft(Four, 2);
        draft.Cross("b");
        draft.Cross("b");
        Assert.False(draft.Changed);
        Assert.False(draft.CanSave);
    }

    [Fact]
    public void SomebodyWithNoTeamDoesNotStopTheSave()
    {
        var draft = new TeamDraft(Room(("a", 1), ("b", null), ("c", null)), 2);
        Assert.Equal(TeamDraftNote.PlaceEverybody, draft.Note);
        draft.Move("b", 2);
        Assert.Equal((TeamDraftNote.StillWithout, 1), (draft.Note, draft.WithoutTeam));
        Assert.True(draft.CanSave);
    }

    /// <summary>The room goes on under the draft: what the host moved stays, the rest follows it.</summary>
    [Fact]
    public void ItKeepsWhatTheHostMovedWhileTheRoomChanges()
    {
        var draft = new TeamDraft(Room(("a", 1), ("b", 1), ("c", 2)), 2);
        draft.Cross("a");
        draft.Follow(Room(("a", 1), ("b", 2), ("d", null)), 3);
        Assert.Equal(2, draft.TeamOf("a"));
        Assert.Equal(2, draft.TeamOf("b"));
        Assert.Null(draft.TeamOf("d"));
        Assert.DoesNotContain("c", draft.Teams.Keys);
        Assert.Equal(3, draft.TeamSize);
        // The server did it too: then there is nothing of the host's left to save.
        draft.Follow(Room(("a", 2), ("b", 2), ("d", null)), 3);
        Assert.False(draft.Changed);
    }

    [Fact]
    public void ALateAnswerIsToldByItsLineUp()
        => Assert.Equal(TeamDraft.KeyOf(Four), TeamDraft.KeyOf(Four.Reverse()));
}
