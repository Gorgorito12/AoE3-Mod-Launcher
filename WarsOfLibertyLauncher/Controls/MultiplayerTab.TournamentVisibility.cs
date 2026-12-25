using System;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A tournament's visibility and invite code after it was created (2026-11-18): the OWNER only, on
/// a server that says <c>visibility_editable</c> (or the fabricated tournaments, whose simulated
/// server applies the same refusals). Both ask first, because each changes who can open the
/// tournament, and both in blue (design 155n): neither destroys anything. Beside them, the date and the
/// note (design 155l), which any organiser changes.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The server can change a tournament's visibility and renew its code.</summary>
    private bool VisibilityEditable => _demoTournaments || _tournaments?.VisibilityEditable == true;

    private async Task ConfirmVisibilityAsync(TournamentDetail t, string visibility)
    {
        bool toPrivate = visibility == "private";
        if (toPrivate == t.IsPrivate) return;
        bool ok = await MpAlertOverlay.ConfirmAsync(
            TabRootGrid,
            Strings.Get(toPrivate ? "TpOrgVisibilityToPrivateTitle" : "TpOrgVisibilityToPublicTitle"),
            Strings.Get(toPrivate ? "TpOrgVisibilityToPrivateBody" : "TpOrgVisibilityToPublicBody"),
            Strings.Get(toPrivate ? "TpOrgVisibilityPrivate" : "TpOrgVisibilityPublic"),
            Strings.Get("MpAlertCancel"),
            danger: false);
        if (!ok)
        {
            RenderTournamentDetail();
            return;
        }
        DiagnosticLog.Write($"Tournament {t.Id}: visibility -> {visibility}.");
        await RunTournamentActionAsync(() => TournamentApi.SetTournamentVisibilityAsync(t.Id, visibility));
    }

    private async Task ConfirmRenewCodeAsync(TournamentDetail t)
    {
        bool ok = await MpAlertOverlay.ConfirmAsync(
            TabRootGrid,
            Strings.Get("TpOrgCodeRenewTitle"),
            Strings.Get("TpOrgCodeRenewBody"),
            Strings.Get("TpOrgCodeRenew"),
            Strings.Get("MpAlertCancel"),
            danger: false);
        if (!ok) return;
        DiagnosticLog.Write($"Tournament {t.Id}: invite code renewed.");
        await RunTournamentActionAsync(() => TournamentApi.RenewTournamentCodeAsync(t.Id));
    }

    // ---- The date and the note ----

    /// <summary>The server keeps a date and a note for a tournament.</summary>
    private bool ScheduleEditable => _demoTournaments || _tournaments?.Schedule == true;

    /// <summary>Whether Organise offers them: until it is over. Once it has started, the note alone.</summary>
    internal static bool CanEditNote(TournamentSummary t, bool supported)
        => supported && (TournamentPage.IsEarly(t) || t.Status == "running");

    /// <summary>What Organise says of them now.</summary>
    internal static string WhenAndNote(TournamentDetail t)
    {
        var note = Strings.Get(TournamentPage.NoteToShow(t) == null ? "TpOrgNoteNone" : "TpOrgNoteSet");
        if (!TournamentPage.IsEarly(t)) return note;
        var when = TournamentPage.DueAt(t) is { } due ? Strings.Format("TpOrgWhenSet", TournamentWhen.DayHour(due)) : Strings.Get("TpOrgWhenNone");
        return when + " " + note;
    }

    private async Task ChangeWhenAsync(TournamentDetail t)
    {
        var dialog = new TournamentWhenDialog(TournamentWhen.Local(t.StartsAt), t.Note, TournamentPage.IsEarly(t), async changes =>
        {
            try
            {
                await TournamentApi.EditTournamentAsync(t.Id, changes);
                DiagnosticLog.Write($"Tournament {t.Id}: {string.Join(" and ", changes.Keys)} changed.");
                return null;
            }
            catch (LobbyApiException ex)
            {
                return TournamentErrorText(ex);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                return Strings.Get("ToastNoServer");
            }
        });
        dialog.ShowOver(Window.GetWindow(this));
        if (!dialog.Saved) return;
        _showAppToast?.Invoke(new AppToast.ToastOptions(AppToast.ToastTone.Ok, AppToast.ToastIcon.Check,
            Strings.Get("ToastWhenSavedTitle"), Strings.Get("ToastWhenSavedBody"), Array.Empty<AppToast.ToastAction>(),
            AutoDismissMs: 6000, Cause: ToastCause.Answer));
        await RefreshTournamentsAsync(force: true);
    }
}
