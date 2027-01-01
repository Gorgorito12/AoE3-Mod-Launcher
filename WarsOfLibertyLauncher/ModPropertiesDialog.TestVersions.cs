using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher;

/// <summary>"Receive test versions" in the UPDATES group (<see cref="TestChannel"/>).</summary>
public partial class ModPropertiesDialog
{
    /// <summary>Installs what the main window offers, as its Update button does and with no second question:
    /// this window has just asked. Never the version picker's way, which pins.</summary>
    internal System.Func<System.Threading.Tasks.Task>? InstallOffered { get; set; }

    /// <summary>A unit test answers here instead of a window.</summary>
    internal System.Func<string, ConfirmAnswer>? AnswerForTests { get; set; }

    private bool Asked(string title, string body, string yes, string no, ConfirmTone tone = ConfirmTone.Question)
        => AnswerForTests is { } a ? a(title) == ConfirmAnswer.Confirm
            : ThemedConfirmDialog.Ask(this, title, body, yes, no, tone, mod: _profile);

    private ConfirmAnswer AskedThree(string title, string body, string yes, string no, string left, ConfirmTone tone = ConfirmTone.Question)
        => AnswerForTests is { } a ? a(title) : ThemedConfirmDialog.AskThreeWay(this, title, body, yes, no, left, tone);

    private void LoadTestVersions(bool hasVersion)
    {
        bool shown = hasVersion && TestChannel.Available(_profile);
        TestVersionsRow.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        StayOnVersionRow.BorderThickness = new Thickness(0, 0, 0, shown ? 1 : 0);
        TestVersionsTitle.Text = Strings.Get("ModPropTestVersions");
        TestVersionsHint.Text = Strings.Get("ModPropTestVersionsHint");
        System.Windows.Automation.AutomationProperties.SetName(TestVersionsCheck, TestVersionsTitle.Text);
        _settingTestVersions = true;
        TestVersionsCheck.IsChecked = shown && TestChannel.On(_profile, _config.GetState(_profile.Id));
        _settingTestVersions = false;
    }

    /// <summary>What can go wrong, said before turning it on. A mod inside the player's own game says one more:
    /// there the launcher does not put base files back.</summary>
    private string TestVersionsRisk()
        => Strings.Format("DlgTestVersionsBody", _profile.DisplayName)
           + (_profile.InstallType == ModInstallType.InPlaceOverlay ? "\n\n" + Strings.Get("DlgTestVersionsInPlace") : "");

    private bool _settingTestVersions;

    /// <summary>Not <c>Click</c>: a screen reader turns a switch without one.</summary>
    private async void TestVersionsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_settingTestVersions) return;
        // The reader waits for its press to return, and could not read the question meanwhile.
        if (AnswerForTests == null) await System.Windows.Threading.Dispatcher.Yield();
        try
        {
            if (TestVersionsCheck.IsChecked == true) await TurnTestVersionsOnAsync();
            else await TurnTestVersionsOffAsync();
        }
        catch (System.Exception ex)
        {
            DiagnosticLog.Write($"ModProperties: test versions: {ex.Message}");
        }
        LoadTestVersions(!string.IsNullOrWhiteSpace(_service.CurrentVersion?.Ver));
    }

    private async System.Threading.Tasks.Task TurnTestVersionsOnAsync()
    {
        var state = _config.GetState(_profile.Id);
        if (!Asked(Strings.Get("DlgTestVersionsTitle"), TestVersionsRisk(),
                Strings.Get("DlgTestVersionsOn"), Strings.Get("BtnCancel"), ConfirmTone.Caution)) return;

        // Staying on a version and following the test ones are opposite answers; this is the newer one.
        (state.TestVersions, state.PinnedVersion, state.DeclinedStableVersion) = (true, "", "");
        _config.Save();
        DiagnosticLog.Write($"Test versions ON for '{_profile.Id}'.");

        await CheckUpdatesHereAsync();
        var installed = _service.CurrentVersion?.Ver;
        var target = UpdateService.EffectiveTag(_profile, state);
        if (!TestChannel.IsTest(state, target) || string.Equals(installed, target, System.StringComparison.OrdinalIgnoreCase)) return;
        if (Asked(Strings.Get("DlgTestVersionReadyTitle"),
                Strings.Format("DlgTestVersionReadyBody", target, installed ?? "?"),
                Strings.Get("DlgTestVersionInstall"), Strings.Get("DlgNotNow")))
            InstallWhatIsOffered();
    }

    private async System.Threading.Tasks.Task TurnTestVersionsOffAsync()
    {
        var state = _config.GetState(_profile.Id);
        var installed = _service.CurrentVersion?.Ver ?? "";
        var recommended = UpdateService.RecommendedTag(_profile, state);
        bool goBack = false;
        if (TestChannel.Leaves(state, installed, recommended))
        {
            var answer = AskedThree(Strings.Get("DlgTestVersionsOffTitle"),
                Strings.Format("DlgTestVersionsOffBody", installed, recommended),
                Strings.Format("DlgTestVersionGoTo", recommended), Strings.Get("BtnCancel"), Strings.Format("DlgTestVersionStay", installed));
            if (answer == ConfirmAnswer.Cancel) return;
            goBack = answer == ConfirmAnswer.Confirm;
            // Staying is staying: the same pin as a version picked by hand.
            state.PinnedVersion = goBack ? "" : installed;
        }
        (state.TestVersions, state.DeclinedStableVersion) = (false, "");
        _config.Save();
        DiagnosticLog.Write($"Test versions OFF for '{_profile.Id}' (back to the recommended one: {goBack}).");
        if (goBack) InstallWhatIsOffered();
        else await CheckUpdatesHereAsync();
    }

    /// <summary>A test version picked in the list, with the switch off: this one alone, or this one and those
    /// that follow. False = leave it.</summary>
    internal bool AskHowToFollow(string tag, out bool follow)
    {
        follow = false;
        var state = _config.GetState(_profile.Id);
        // Only the last one can be followed: an older one is a version chosen by hand like any other.
        if (TestChannel.On(_profile, state) || !TestChannel.Available(_profile)
            || !string.Equals(tag, state.LatestTestVersion, System.StringComparison.OrdinalIgnoreCase)) return true;
        var answer = AskedThree(Strings.Get("DlgTestVersionPickTitle"),
            Strings.Format("DlgTestVersionPickBody", tag) + "\n\n" + TestVersionsRisk(),
            Strings.Get("DlgTestVersionPickFollow"), Strings.Get("BtnCancel"), Strings.Get("DlgTestVersionPickOnly"), ConfirmTone.Caution);
        if (answer == ConfirmAnswer.Cancel) return false;
        follow = answer == ConfirmAnswer.Confirm;
        if (!follow) return true;
        (state.TestVersions, state.PinnedVersion, state.DeclinedStableVersion) = (true, "", "");
        _config.Save();
        return true;
    }

    private void InstallWhatIsOffered()
    {
        // The progress is in the main window, which this one would cover.
        var run = InstallOffered;
        Close();
        if (run != null) _ = run();
    }
}
