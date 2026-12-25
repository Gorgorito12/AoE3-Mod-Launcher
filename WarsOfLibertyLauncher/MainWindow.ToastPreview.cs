using System;
using System.Linq;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

public partial class MainWindow
{
    /// <summary>How long a preview card stays up: a preview exists to be looked at.</summary>
    private const int PreviewDismissMs = 40_000;

    /// <summary>
    /// Sample notices, to judge how they look without waiting for a real one: an invitation only comes
    /// when another player sends it, from another machine. Same options the real events build, through
    /// the same routing. Two ways in: a button in Settings (developer mode) and <c>--preview-toasts=N</c>,
    /// which is what makes a capture scriptable.
    ///
    /// <para>Nothing is sent. The buttons log and close; the reply and the friend request play their
    /// answer out on the card. Answering "?" is refused, to see that too.</para>
    /// </summary>
    /// <param name="set">1 a rival and rooms, 2 friends, 3 teams and the search, 4 files, 5 answers,
    /// 6 texts that do not fit, 7 the rooms one asked about. Anything else, the review set, on both surfaces.</param>
    public void PreviewNotificationToasts(int set = 0)
    {
        const string room = "WoL 1v1 · mapas ESOC";
        const string team = "Tercios de Flandes";
        const string match = "Kaiser vs Gorgo · ESOC Florida";
        var mod = _updateService?.Profile;
        var modId = mod?.Id;
        var modName = mod?.DisplayName ?? "Wars of Liberty";
        var none = Array.Empty<AppToast.ToastAction>();
        const AppToast.ToastButton Solid = AppToast.ToastButton.Solid;
        const AppToast.ToastButton Act = AppToast.ToastButton.Action;
        const AppToast.ToastButton Join = AppToast.ToastButton.Join;
        const AppToast.ToastTone Ok = AppToast.ToastTone.Ok;
        const AppToast.ToastTone Info = AppToast.ToastTone.Info;
        const AppToast.ToastTone Warn = AppToast.ToastTone.Warn;

        static AppToast.ToastAction Inert(string key, AppToast.ToastButton kind) =>
            new(Strings.Get(key), kind, () => DiagnosticLog.Write($"Toast preview: '{key}' pressed (no-op)."));
        static AppToast.ToastPerson Who(string name, RankAge age, int place = 0, bool friend = false) =>
            new(name, null, new ShownBadge(BadgeKind.Solo, age, place, null, 0), friend, "demo-" + name);
        static AppToast.ToastAction Settles(string key, AppToast.ToastButton kind, string done) =>
            new(Strings.Get(key), kind, () => { }, Settle: async () => { await Task.Delay(700); return new AppToast.ToastAnswer(true, done); });
        static async Task<string?> Reply(string text) { await Task.Delay(700); return text == "?" ? Strings.Get("DmErrRefused") : null; }
        // Asked for, so "Do not disturb" does not hide it.
        void Card(AppToast.ToastOptions opts) => ShowAppToast(opts with
        {
            AutoDismissMs = opts.AutoDismissMs > 0 ? PreviewDismissMs : 0,
            Cause = ToastCause.Answer,
        });

        var kaiser = Who("Kaiser", RankAge.Imperial, 9);
        var found = new AppToast.ToastOptions(Ok, AppToast.ToastIcon.Swords, Strings.Get("QmFoundTitle"), Strings.Format("QmFoundBody", "Kaiser"),
            new[] { Inert("QmFoundView", Act) }, Important: true, Person: kaiser);
        var invited = new AppToast.ToastOptions(Info, AppToast.ToastIcon.Plus, Strings.Format("MpInviteToastTitle", "Kaiser"), $"{room} · {modName}",
            new[] { Inert("MpToastJoin", Join), Inert("MpToastMute", Solid) }, ModId: modId, Person: kaiser);
        var radmin = new AppToast.ToastOptions(Warn, AppToast.ToastIcon.Warn, Strings.Get("QmRadminTitle"), Strings.Get("QmRadminNotice"),
            new[] { Inert("ToastOpen", Act) });
        var message = new AppToast.ToastOptions(Info, AppToast.ToastIcon.Info, Strings.Format("DmCardTitle", "Malinche"),
            Strings.Culture.TwoLetterISOLanguageName == "es" ? "¿Una más? Esta vez elijo yo el mapa." : "One more? This time I pick the map.",
            none, Person: Who("Malinche", RankAge.Industrial), Reply: new AppToast.ToastReply(Reply), Key: "demo-dm",
            OnOpen: () => DiagnosticLog.Write("Toast preview: the conversation was opened (no-op)."));

        switch (set)
        {
            case 1:
                Card(found);
                Card(new(Ok, AppToast.ToastIcon.Swords, Strings.Format("RtToastJoined", "Kaiser"),
                    Strings.Format("RtToastBody", "Copa de otoño", Strings.Get("RtRoundTheFinal")), new[] { Inert("QmFoundView", Act) }, Important: true, Person: kaiser));
                Card(new(Ok, AppToast.ToastIcon.Plus, Strings.Format("MpToastNewRoomTitle", "Cuzco"), $"{room} · {modName}",
                    new[] { Inert("MpToastJoin", Join) }, ModId: modId, Person: Who("Cuzco", RankAge.Fortress, friend: true)));
                Card(new(Info, AppToast.ToastIcon.Swords, Strings.Format("RoomRematchToastTitle", "Kaiser"), $"{room} · {modName}",
                    new[] { Inert("MpToastJoin", Join) }, ModId: modId, Person: kaiser));
                break;
            case 2:
                Card(message);
                Card(new(Info, AppToast.ToastIcon.Info, Strings.Format("FrCardRequest", "Cuzco"), null,
                    new[] { Settles("MtToastDecline", Solid, Strings.Get("FrCardDeclined")), Settles("MtToastAccept", Act, Strings.Format("FrCardAccepted", "Cuzco")) },
                    Person: Who("Cuzco", RankAge.Colonial)));
                Card(new(Info, AppToast.ToastIcon.Info, Strings.Format("FrCardAccepted", "Almirante"), Strings.Get("FrCardAcceptedBody"),
                    new[] { Inert("FrCardWrite", Solid) }, Person: Who("Almirante", RankAge.Sovereign, 1)));
                Card(new(Info, AppToast.ToastIcon.Info, Strings.Format("FrCardOnline", "Bicorne"), Strings.Get("FrCardOnlineBody"),
                    new[] { Inert("FrCardWrite", Solid) }, Person: Who("Bicorne", RankAge.Industrial)));
                break;
            case 3:
                Card(MultiplayerTab.TeamInviteToast(team, new[] { Inert("MtToastDecline", Solid), Inert("MtToastAccept", Act) },
                    () => DiagnosticLog.Write("Toast preview: the invitation was opened (no-op).")) with { PreferDesktop = false });
                Card(MultiplayerTab.TeamJoinedToast(team, new[] { Inert("MtToastView", Solid) }) with { PreferDesktop = false });
                Card(MultiplayerTab.SearchStoppedToast(MultiplayerTab.SearchStop.NobodyJoined, preferDesktop: false));
                Card(new(Info, AppToast.ToastIcon.Info, Strings.Format("QmOtherVersion", 2), Strings.Format("QmOtherVersionBody", modName), none, ModId: modId));
                break;
            case 4:
                Card(new(Warn, AppToast.ToastIcon.Warn, Strings.Format("ToastVerifyProblemsTitle", 3), Strings.Format("ToastVerifyEngineIsolated", modName),
                    new[] { Inert("ToastActionRepairNow", Act), Inert("ToastActionCopyList", Solid) with { KeepOpen = true, DoneLabel = Strings.Get("ToastActionCopied") } }, ModId: modId));
                Card(new(Warn, AppToast.ToastIcon.Warn, Strings.Get("AvBlockedToastTitle"), Strings.Format("AvBlockedToastBody", "age3y.exe"),
                    new[] { Inert("AvBlockedToastShow", Act) }, ModId: modId));
                Card(new(Ok, AppToast.ToastIcon.Download, Strings.Get("MpReplaySavedTitle"), match, new[] { Inert("MpReplayShowInFolder", Solid) }));
                Card(new(Warn, AppToast.ToastIcon.Warn, Strings.Get("MpReplayDownloadFailedTitle"), Strings.Format("MpReplayDownloadFailed", "Kaiser vs Gorgo"),
                    new[] { Inert("MpReplayRetry", Solid) }, AutoDismissMs: 0));
                break;
            case 5:
                Card(new(Ok, AppToast.ToastIcon.Check, Strings.Format("MpInviteSent", "Malinche"), Strings.Get("MpInviteSentBody"), none, Person: Who("Malinche", RankAge.Industrial)));
                Card(new(AppToast.ToastTone.Neutral, AppToast.ToastIcon.Stop, Strings.Format("MpInviteMutedConfirm", "Kaiser"), Strings.Get("MpInviteMutedBody"), none, Person: kaiser));
                Card(new(Ok, AppToast.ToastIcon.Check, Strings.Get("MpResultWin") + " · +19 ELO", Strings.Format("MpResultCardAgainst", "Kaiser"), none));
                Card(radmin);
                break;
            case 6:
                Card(invited with { Title = Strings.Format("MpInviteToastTitle", "Rioplatense_de_la_Banda_Oriental"), Person = Who("Rioplatense_de_la_Banda_Oriental", RankAge.Discovery) });
                Card(new(Info, AppToast.ToastIcon.Info, Strings.Format("FrCardOnline", "Almirante_Cochrane"), Strings.Get("FrCardOnlineBody"),
                    new[] { Inert("FrCardWrite", Solid) }, Person: Who("Almirante_Cochrane", RankAge.Fortress)));
                Card(message with { Key = null, Body = message.Body + " " + message.Body + " " + message.Body });
                Card(new(Warn, AppToast.ToastIcon.Warn, Strings.Get("ToastGameClosedTitle"), Strings.Get("ToastGameClosedImmediatelyBody"),
                    new[] { Inert("ToastVerify", Act) }, ModId: modId));
                break;
            case 7:
                void Ended(string title, RoomAlertKind kind, bool open, int seconds, params string[] won) => Card(MultiplayerTab.RoomAlertToast(
                    new RoomAlertNews("demo", title, modId ?? "wol", kind, open),
                    RoomEnding.Said(new() { DurationSeconds = seconds, Players = won.Select(p => new Models.Multiplayer.LobbyLiveResultPlayer { DisplayName = p, Result = 1 }).ToList() }),
                    () => DiagnosticLog.Write("Toast preview: 'Join' pressed (no-op).")) with { PreferDesktop = false });
                Ended("Revancha", RoomAlertKind.MatchEnds, true, 1440, "Almirante");
                Ended("Exhibición 2v2", RoomAlertKind.MatchEnds, false, 1860, "Aluclown", "Boyero");
                Ended("Práctica 3v3 de la casa", RoomAlertKind.SeatFrees, true, 0);
                Ended("Mapas nuevos 1v1", RoomAlertKind.MatchEnds, false, 0);
                break;
            case 8:
                // Design 155h: a tournament match waits for the player.
                Models.Multiplayer.TournamentUpdateNotice Turn(string kind, string cup, int round, int rounds, string rival, bool team, bool? byRival = null) => new()
                {
                    Kind = kind, TournamentId = "demo", TournamentMatchId = "demo-" + rival, TournamentName = cup, Round = round, RoundsTotal = rounds, OpenedByRival = byRival,
                    Rival = new() { Name = rival, IsTeam = team, Seed = team ? 4 : null, UserId = team ? null : "demo-" + rival, LadderRank = team ? null : 14, LadderRating = team ? null : 1342 },
                };
                foreach (var notice in new[]
                {
                    Turn("match_ready", "Copa de Octubre", 2, 5, "Sombrerete", false),
                    Turn("room_opened", "Copa de ejemplo — equipos de tres", 2, 3, "Hermandad del Sur", true, true),
                    Turn("room_opened", "Copa de Octubre", 5, 5, "Rioplatense_de_la_Banda_Oriental", false, true),
                    Turn("room_opened", "Liga 3v3", 1, 3, "Los Cóndores", true, false),
                })
                    Card(MultiplayerView.TournamentToast(notice) with { PreferDesktop = false });
                break;
            default:
                Card(found);
                Card(radmin);
                Card(found with { PreferDesktop = true });
                Card(radmin with { PreferDesktop = true });
                Card(message with { PreferDesktop = true });
                Card(invited with { PreferDesktop = true });
                break;
        }
        DiagnosticLog.Write($"Toast preview: set {set} shown.");
    }
}
