using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Every notice's words, measured on the card they are drawn on (design 142d). Seven of the old ones were
/// cut: a title that ends in "…" does not say what happened, and a third line of body was never drawn.
/// </summary>
[Collection("wpf-and-language")]
public class ToastTextsTests
{
    private const string Name = "Rioplatense";
    private const string Mod = "Wars of Liberty";
    private const string RoomName = "WoL 1v1 · mapas ESOC";
    private const string Match = "Kaiser vs Gorgo · ESOC Florida";

    /// <summary>What one notice says: its title, its body, whose it is, its buttons.</summary>
    private sealed record Said(string Title, object[]? With = null, string? Body = null, object[]? BodyWith = null,
        string? Raw = null, bool Person = false, bool Reply = false, string? Room = null, params string[] Buttons)
    {
        internal IEnumerable<string> Keys => new[] { Title, Body }.OfType<string>().Concat(Buttons);
    }

    private static Said Of(string title, string? body = null, object[]? bodyWith = null, string? raw = null, params string[] buttons)
        => new(title, null, body, bodyWith, raw, Buttons: buttons);

    private static Said By(string title, string? body = null, object[]? bodyWith = null, string? raw = null, bool reply = false, params string[] buttons)
        => new(title, new object[] { Name }, body, bodyWith, raw, true, reply, Buttons: buttons);

    private static readonly Said[] All =
    {
        // Rooms and invitations
        By("MpToastNewRoomTitle", raw: "WoL 1v1 · mapas ESOC · " + Mod, buttons: "MpToastJoin"),
        By("MpInviteToastTitle", raw: "WoL 1v1 · mapas ESOC · " + Mod, buttons: new[] { "MpToastMute", "MpToastJoin" }),
        By("RoomRematchToastTitle", raw: "WoL 1v1 · mapas ESOC · " + Mod, buttons: "MpToastJoin"),
        By("MpInviteMutedConfirm", "MpInviteMutedBody"),
        By("MpInviteSent", "MpInviteSentBody"),
        By("MpInviteFailedTitle", "MpInviteErrOffline"),
        By("MpInviteFailedTitle", "MpInviteErrRefused"),
        By("MpInviteFailedTitle", "MpInviteErrRate"),
        Of("MpInviteErrGeneric", "MpInviteErrNotInRoom"),
        Of("MpInviteErrGeneric", "ToastTryAgain"),
        By("MpInviteTargetInGame", "MpInviteTargetInGameBody"),

        new("RmBellEndedTitle", new object[] { RoomName }, "RmBellClosedBody", Room: RoomName),
        new("RmBellEndedTitle", new object[] { "Revancha" }, "RmBellOpenBody", Buttons: "RmActJoin"),
        new("RmBellSeatTitle", new object[] { "Exhibición 2v2" }, "RmBellOpenBody", Room: "Exhibición 2v2", Buttons: "RmActJoin"),
        // Who won goes before "the room closed" (RoomEnding): the longest names a notice takes.
        new("RmBellEndedTitle", new object[] { "Revancha" }, "ToastWonOne", new object[] { "UnstoppableStre…" }),
        new("RmBellEndedTitle", new object[] { "Revancha" }, "ToastWonTwo", new object[] { "Unstoppable…", "Unstoppable…" }),
        new("RmBellEndedTitle", new object[] { "Revancha" }, "ToastWonTeam", new object[] { "UnstoppableStre…" }),
        new("RmBellEndedTitle", new object[] { "Revancha" }, "ToastWonIn", new object[] { 124 }),

        // Friends and the chat
        By("DmCardTitle", raw: "Mañana te paso la grabación", reply: true),
        By("FrCardRequest", buttons: new[] { "MtToastDecline", "MtToastAccept" }),
        Of("FrCardDeclined"),
        By("FrCardAccepted", "FrCardAcceptedBody", buttons: "FrCardWrite"),
        By("FrCardOnline", "FrCardOnlineBody", buttons: "FrCardWrite"),
        By("MentionToastTitle", raw: "@Gorgo ¿te sumas al 3v3? Nos falta uno", buttons: "MentionToastOpen"),
        Of("FrInvisibleCardTitle", "FrInvisibleCardBody"),
        Of("DmActionFailedTitle", "ToastTryAgain"),

        // The search
        Of("QmFoundTitle", "QmFoundBody", new object[] { Name }, buttons: "QmFoundView"),
        By("MmSomeoneSearchingTitle", "MmSomeoneSearchingRanked", new object[] { Mod }, buttons: "MmPlay"),
        Of("QmStoppedTitle", "QmTimedOut"),
        Of("QmStoppedTitle", "QmNobodyFound"),
        Of("QmStoppedTitle", "QmStoppedByGame"),
        By("MmRivalNeverEntered", "MmRivalNeverEnteredBody"),
        By("MmRivalDidNotAccept", "MmRivalDidNotAcceptRequeued"),
        Of("QmOtherVersionOne", "QmOtherVersionOneBody", new object[] { Mod }),
        new("QmOtherVersion", new object[] { 12 }, "QmOtherVersionBody", new object[] { Mod }),
        Of("MmCantSearch", "MmErrInRoom"),
        Of("MmCantSearch", "MmErrInGame"),
        Of("MmCantSearch", "MmPenalty"),
        Of("MmCantSearch", "MmPenaltyUntil", new object[] { "22:45" }),
        Of("MmCantSearch", "MmErrModNotRanked"),
        Of("MmCantSearch", "MmErrRateLimited"),
        Of("MmCantSearch", "MmErrOther"),
        By("MmChallengeFailed", "MmChallengeOtherVersion"),
        By("MmChallengeFailed", "MmErrNotSearching"),
        By("MmChallengeFailed", "MmErrBusy"),
        Of("QmRadminTitle", "QmRadminNotice", buttons: "ToastOpen"),
        Of("QmRadminMissing", "QmRadminNotice", buttons: "ToastOpen"),
        Of("RoomRematchFailed", "RoomRematchFailedBody"),

        // Teams
        new("MpTeamsInviteToastTitle", new object[] { "Tercios de Flandes" }, "MpTeamsInviteToastBody", Buttons: new[] { "MtToastDecline", "MtToastAccept" }),
        new("MtToastJoinedTitle", new object[] { "Tercios de Flandes" }, "MtToastJoinedBody", Buttons: "MtToastView"),
        Of("MtToastDeclinedTitle", "MtToastDeclinedBody", new object[] { "Tercios de Flandes" }),

        // A tournament match: the rival's name is what may be cut
        By("ToastTurnAgainst", raw: "Copa de Octubre · Octavos", buttons: new[] { "ToastSeeTournament", "ToastOpenMyRoom" }),
        By("ToastRivalOpenedRoom", raw: "Copa de Octubre · Octavos", buttons: new[] { "ToastSeeTournament", "MpToastJoin" }),
        Of("ToastTeamOpenedRoom", raw: "Copa de Octubre · Octavos", buttons: new[] { "ToastSeeTournament", "MpToastJoin" }),

        Of("ToastWhenSavedTitle", "ToastWhenSavedBody"),

        // The match and its recording
        Of("MpResultCardPending", "MpResultCardPendingBody"),
        Of("MpResultCardPending", "MpResultCardAgainst", new object[] { Name }),
        Of("MpDetachedTitle", "MpDetachedBody"),
        Of("MpDetachedTitleGuest", "MpDetachedBody"),
        Of("MpToastMatchResumedTitle", "MpToastMatchResumedBodyRunning"),
        Of("MpToastMatchResumedTitle", "MpToastMatchResumedBodyReading"),
        Of("MpMatchReportedTitle", "MpMatchSavedWin"),
        Of("MpMatchReportedTitle", "MpMatchSavedLoss"),
        Of("MpMatchReportedTitle", "MpMatchSavedNoResult"),
        Of("MpMatchNotReportedTitle", "MpMatchHostMovedCard"),
        Of("MpMatchNotReportedTitle", "MpMatchNotSavedCard", new object[] { 422 }),
        Of("MpMatchNotReportedTitle", "ToastNoServer"),
        Of("MpNoRecordingTitle", "MpNoRecordingUnknownCard"),
        Of("MpNoRecordingTitle", "MpNoRecordingCheckboxCard"),
        Of("MpNoRecordingTitle", "MpNoRecordingProfileOffCard"),
        Of("MpReplaySavedTitle", raw: Match, buttons: "MpReplayShowInFolder"),
        Of("MpReplaySavedTitle", "MpReplaySavedNotInstalled", new object[] { Mod }, buttons: "MpReplayShowInFolder"),
        Of("MpReplaySavedTitle", "MpReplaySavedUnknownMod", new object[] { Mod }, buttons: "MpReplayShowInFolder"),
        Of("MpReplayDownloadFailedTitle", "MpReplayDownloadFailed", new object[] { Match }, buttons: "MpReplayRetry"),
        Of("MpReplayDownloadFailedTitle", "MpReplaySignInFirst"),
        Of("MpReplayGoneTitle", "MpReplayGoneBody"),

        // The launcher, the game and the mods
        Of("StartupUpdateDoneTitle", "StartupUpdateDoneBody", new object[] { "1.1.0a" }),
        Of("MpUpdateGateActionTitle", "MpUpdateGateActionBody", new object[] { "1.2.0" }, buttons: "ToastUpdate"),
        Of("MpSessionExpiredTitle", "MpSessionExpiredCard"),
        Of("InterruptedOperationTitle", "InterruptedOperationBody", new object[] { Mod }, buttons: "InterruptedOperationRepair"),
        Of("InterruptedUpdateTitle", "InterruptedOperationBody", new object[] { Mod }, buttons: "InterruptedOperationRepair"),
        Of("ToastVerifyProblemsOne", "ToastVerifyMod", new object[] { Mod }, buttons: new[] { "ToastActionCopyList", "ToastActionRepairNow" }),
        new("ToastVerifyProblemsTitle", new object[] { 1204 }, "ToastVerifyEngineIsolated", new object[] { Mod }, Buttons: new[] { "ToastActionCopyList", "ToastActionRepairNow" }),
        Of("ToastVerifyProblemsOne", "ToastVerifyEngineInPlace", buttons: new[] { "ToastActionCopied", "ToastActionRepairNow" }),
        Of("ToastVerifyProblemsOne", "ToastVerifyLeftover", buttons: new[] { "ToastActionCopyList", "ToastActionRepairNow" }),
        Of("ToastVerifyProblemsOne", "ToastVerifyBlocked", buttons: new[] { "ToastActionCopyList", "ToastActionRepairNow" }),
        Of("ToastVerifyProblemsOne", "ToastVerifyInUse", buttons: new[] { "ToastActionCopyList", "ToastActionRepairNow" }),
        Of("ToastTournamentGone", "ToastTournamentGoneBody"),
        Of("ToastTournamentNotRead", "ToastTournamentNotReadBody"),
        Of("AvBlockedToastTitle", "AvBlockedToastBody", new object[] { "age3y.exe" }, buttons: "AvBlockedToastShow"),
        Of("ToastGameNotOpenedTitle", "ToastGameNotOpenedBody"),
        Of("ToastCompatRemovedTitle", "ToastCompatRemovedBody"),
        Of("ToastCompatFailedTitle", "ToastCompatFailedBody"),
        Of("ToastGameClosedTitle", "ToastGameClosedImmediatelyBody", buttons: "ToastVerify"),
        Of("ToastGameClosedTitle", "ToastGameClosedImmediatelyBodyFilesOk"),
    };

    /// <summary>Said by the reply field and by screen readers, or on the card after a press.</summary>
    private static readonly HashSet<string> NotOnAFreshCard = new()
    {
        "ToastDoReply", "ToastReplyTo", "ToastMessageTo", "ToastWriteTo", "ToastSent",
    };

    [Theory]
    [InlineData("es", 1.0)]
    [InlineData("en", 1.0)]
    [InlineData("es", 1.25)]
    [InlineData("en", 1.25)]
    public void THE_ONE_THAT_MATTERS_EveryNoticeFitsItsCard(string lang, double textSize) => On(lang, textSize, () =>
    {
        var cut = new List<string>();
        foreach (var said in All)
        {
            var title = Text(said.Title, said.With);
            var body = said.Raw ?? (said.Body is { } key ? Text(key, said.BodyWith) : null);
            var card = Card(new AppToast.ToastOptions(AppToast.ToastTone.Info, AppToast.ToastIcon.Info, title, body,
                said.Buttons.Select(b => new AppToast.ToastAction(Text(b, null), AppToast.ToastButton.Solid, () => { })).ToList(),
                Person: said.Person ? new AppToast.ToastPerson(Name) : null,
                Named: said.Room,
                Reply: said.Reply ? new AppToast.ToastReply(_ => System.Threading.Tasks.Task.FromResult<string?>(null)) : null));
            var line = card.Row.Children.OfType<ToastTitle>().Single();
            var shown = line.Children.OfType<TextBlock>().Single();
            // With large text a name may be cut, never the sentence around it (nor a title without a name).
            var around = title.Split(said.Room ?? Name);
            var whole = shown.Text == title || ((said.Person || said.Room != null) && textSize > 1
                && shown.Text.StartsWith(around[0], StringComparison.Ordinal) && shown.Text.EndsWith("…" + around[1], StringComparison.Ordinal));
            if (!whole || ToastText.Width(shown.Text, shown) > line.ActualWidth + 1) cut.Add($"title: {title}");
            if (body == null) continue;
            var text = card.Row.Children.OfType<TextBlock>().Single();
            // The one body that is somebody's own words may be longer than the card; ours may not.
            if (said.Raw == null && ToastText.Lines(text, text.ActualWidth) > ToastRow.BodyLines) cut.Add($"body: {body}");
        }
        Assert.True(cut.Count == 0, $"{lang} at {textSize:P0}: " + string.Join(" | ", cut));
    });

    /// <summary>The body with a winner is three pieces put together, so the whole of it is measured too, and
    /// its first piece is the bold one.</summary>
    [Theory]
    [InlineData("es", "RmBellClosedBody", "UnstoppableStreletsy", "UnstoppableStreletsz")]
    [InlineData("en", "RmBellClosedBody", "UnstoppableStreletsy", "UnstoppableStreletsz")]
    [InlineData("es", "RmBellOpenBody", "Aluclown", "Boyero")]
    [InlineData("en", "RmBellOpenBody", "Aluclown", "Boyero")]
    [InlineData("es", "RmBellOpenBody", "UnstoppableStreletsy")]
    [InlineData("en", "RmBellOpenBody", "UnstoppableStreletsy")]
    public void WhoWonFitsAndIsBold(string lang, string room, params string[] names) => On(lang, 1.0, () =>
    {
        var result = new LobbyLiveResult
        {
            DurationSeconds = 7440,
            Players = names.Select(n => new LobbyLiveResultPlayer { DisplayName = n, Result = 1 }).ToList(),
        };
        var said = WarsOfLibertyLauncher.Services.Multiplayer.RoomEnding.Said(result)!.Value;
        var body = said.Who + said.After + " " + Strings.Get(room);
        var text = Card(new AppToast.ToastOptions(AppToast.ToastTone.Neutral, AppToast.ToastIcon.Check, "Revancha", body, Array.Empty<AppToast.ToastAction>(), BodyLead: said.Who))
            .Row.Children.OfType<TextBlock>().Single();
        Assert.Equal(said.Who, ((System.Windows.Documents.Run)text.Inlines.FirstInline).Text);
        Assert.Equal(FontWeights.SemiBold, text.Inlines.FirstInline.FontWeight);
        var plain = new TextBlock { Text = body, FontSize = text.FontSize, FontFamily = text.FontFamily, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        Assert.True(ToastText.Lines(plain, text.ActualWidth) <= ToastRow.BodyLines, body);
    });

    /// <summary>A text added for a notice and left out of the list above would be measured by nobody.</summary>
    [Fact]
    public void EveryTextWrittenForANoticeIsMeasured()
    {
        var table = (Dictionary<string, Dictionary<string, string>>)typeof(Strings)
            .GetField("ToastTable", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var measured = All.SelectMany(s => s.Keys).ToHashSet();
        Assert.Empty(table.Keys.Where(k => !measured.Contains(k) && !NotOnAFreshCard.Contains(k)));
        Assert.Empty(NotOnAFreshCard.Where(k => !table.ContainsKey(k)));
    }

    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public void ATournamentPushFitsToo(string lang) => On(lang, 1.0, () =>
    {
        foreach (var kind in new[] { "match_ready", "room_opened", "match_replay", "match_done", "entry_accepted", "entry_promoted", "something_new" })
        foreach (var won in new[] { true, false })
        {
            var title = MultiplayerTab.TournamentToastTitle(new TournamentUpdateNotice { Kind = kind, YouWon = won, TournamentName = "Copa de otoño" });
            var line = Card(new AppToast.ToastOptions(AppToast.ToastTone.Info, AppToast.ToastIcon.Swords, title, "Copa de otoño", Array.Empty<AppToast.ToastAction>()))
                .Row.Children.OfType<ToastTitle>().Single();
            Assert.True(ToastText.Width(title, line.Children.OfType<TextBlock>().Single()) <= line.ActualWidth + 1, title);
        }
    });

    private static string Text(string key, object[]? with)
    {
        var text = with == null ? Strings.Get(key) : Strings.Format(key, with);
        Assert.NotEqual(key, text);
        Assert.DoesNotContain("{", text);
        return text;
    }

    private static ToastCard Card(AppToast.ToastOptions opts)
    {
        var shell = AppToast.Build(opts, () => { });
        shell.Measure(new Size(AppToast.CardWidth, double.PositiveInfinity));
        shell.Arrange(new Rect(shell.DesiredSize));
        shell.UpdateLayout();
        return (ToastCard)shell.Tag;
    }

    private static void On(string lang, double textSize, Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var before = Strings.Language;
            Strings.SetLanguage(lang);
            TextScale.Apply(textSize);
            try { body(); }
            finally
            {
                TextScale.Apply(1.0);
                Strings.SetLanguage(before);
            }
        });
        Assert.Null(error);
    }
}
