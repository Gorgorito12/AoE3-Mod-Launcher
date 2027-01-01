using System.IO;
using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The switch in the mod's window: what each answer leaves saved and what it installs.</summary>
[Collection("wpf-and-language")]
public class TestVersionsDialogTests
{
    private sealed class Rig
    {
        public LauncherConfig Config = new();
        public ModState State = null!;
        public ModPropertiesDialog Window = null!;
        public int Installs, Checks;
        public List<string> Asked = new();
    }

    private static void With(string installed, bool on, ConfirmAnswer[] answers, Action<Rig> check, ModProfile? mod = null)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            var folder = Path.Combine(Path.GetTempPath(), "tvd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "testmod.txt"), "x");
            File.WriteAllText(Path.Combine(folder, "RockallDLL.dll"), "x");
            try
            {
                var rig = new Rig();
                mod ??= TestChannelTests.Mod(probe: "testmod.txt");
                rig.State = rig.Config.GetState(mod.Id);
                (rig.State.InstallPath, rig.State.LastKnownVersion, rig.State.LastKnownLatestVersion, rig.State.TestVersions)
                    = (folder, installed, "v1", on);
                TestChannel.Learn(rig.State, "owner/mod", [new("b1", "", true), new("v1", "", false)], "v1");
                rig.Window = new ModPropertiesDialog(mod, new UpdateService(rig.Config, mod), rig.Config,
                    translationIndex: null, applyTranslation: _ => { }, revertToEnglish: () => { },
                    openVerify: () => { }, openRepair: () => { },
                    checkForUpdates: () => { rig.Checks++; return Task.FromResult<UpdateService.CheckResult?>(null); },
                    openAoE3Folder: () => { }, changeAoE3Folder: () => { }, openUserDataFolder: () => { },
                    createBackup: () => null, restoreBackup: () => null, viewLogs: () => { },
                    shareDiagnostics: () => { }, uninstall: () => { });
                var left = new Queue<ConfirmAnswer>(answers);
                rig.Window.AnswerForTests = title => { rig.Asked.Add(title); return left.Dequeue(); };
                rig.Window.InstallOffered = () => { rig.Installs++; return Task.CompletedTask; };
                check(rig);
                Assert.Empty(left);
                rig.Window.Close();
            }
            finally { Directory.Delete(folder, true); }
        });
        Assert.Null(error);
    }

    private static void Flip(Rig r) => r.Window.TestVersionsCheck.IsChecked = r.Window.TestVersionsCheck.IsChecked != true;

    [Fact]
    public void TurningItOnWarnsThenOffersAndPinsNothing() => With("v1", false, [ConfirmAnswer.Confirm, ConfirmAnswer.Confirm], r =>
    {
        r.State.PinnedVersion = "v1";
        Assert.Equal(Visibility.Visible, r.Window.TestVersionsRow.Visibility);
        Flip(r);
        Assert.True(r.State.TestVersions);
        Assert.Equal("", r.State.PinnedVersion);
        Assert.Equal((1, 1), (r.Checks, r.Installs));
    });

    [Fact]
    public void SayingNoToTheWarningChangesNothing() => With("v1", false, [ConfirmAnswer.Cancel], r =>
    {
        Flip(r);
        Assert.False(r.State.TestVersions);
        Assert.False(r.Window.TestVersionsCheck.IsChecked);
        Assert.Equal((0, 0), (r.Checks, r.Installs));
    });

    [Theory]
    [InlineData(ConfirmAnswer.Confirm, false, "", 1)]
    [InlineData(ConfirmAnswer.Left, false, "b1", 0)]
    [InlineData(ConfirmAnswer.Cancel, true, "", 0)]
    public void TurningItOffOnATestVersionAsksWhereToGo(ConfirmAnswer answer, bool on, string pin, int installs)
        => With("b1", true, [answer], r =>
        {
            Flip(r);
            Assert.Equal((on, pin, installs), (r.State.TestVersions, r.State.PinnedVersion, r.Installs));
            Assert.Equal(on, r.Window.TestVersionsCheck.IsChecked);
        });

    [Fact]
    public void TurningItOffOnTheStableOneAsksNothing() => With("v1", true, [], r =>
    {
        Flip(r);
        Assert.Equal((false, "", 0), (r.State.TestVersions, r.State.PinnedVersion, r.Installs));
    });

    [Theory]
    [InlineData(ConfirmAnswer.Confirm, true, true)]
    [InlineData(ConfirmAnswer.Left, true, false)]
    [InlineData(ConfirmAnswer.Cancel, false, false)]
    public void PickingOneByHandAsksWhetherToFollow(ConfirmAnswer answer, bool goes, bool follows) => With("v1", false, [answer], r =>
    {
        Assert.Equal(goes, r.Window.AskHowToFollow("b1", out bool follow));
        Assert.Equal((follows, follows), (follow, r.State.TestVersions));
        // The recommended one is a pick like any other.
        Assert.True(r.Window.AskHowToFollow("v1", out follow));
        Assert.False(follow);
    });

    [Fact]
    public void AModThatCannotHaveItDoesNotShowIt() => With("v1", false, [], r =>
        Assert.Equal(Visibility.Collapsed, r.Window.TestVersionsRow.Visibility), TestChannelTests.Mod(follow: false, probe: "testmod.txt"));
}
