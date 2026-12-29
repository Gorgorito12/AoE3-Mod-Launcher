using System.Windows;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>"‹ Back to Matches" over the Library, and the keys that do the same anywhere in the window
/// (design 168 F). Multiplayer keeps the way back (<c>MultiplayerTab.Return.cs</c>).</summary>
public partial class MainWindow
{
    private void WireReturn()
    {
        MultiplayerView.Trail.Changed += ShowLibraryReturn;
        ReturnKeys.Attach(this, MultiplayerView.GoBack);
    }

    private void ShowLibraryReturn() => LibraryReturn.Say(MultiplayerView.Trail.Label);

    private void LibraryReturn_Click(object sender, RoutedEventArgs e) => MultiplayerView.GoBack();

    /// <summary>The Library with the mod it is on, while it is what is on screen.</summary>
    private ReturnStop? LibraryStop()
    {
        if (_activeTopTab != TopTab.Play) return null;
        var mod = _updateService.Profile;
        return new(ReturnPage.Library, () =>
        {
            SelectLibraryMod(mod);
            SwitchTopTab(TopTab.Play);
        });
    }
}
