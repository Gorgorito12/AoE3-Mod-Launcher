using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>With which copy of the mod the room plays (design 172): what the chip and its list say, and
/// which copies can be picked.</summary>
[Collection("wpf-and-language")]
public sealed class RoomCopiesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("copies-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Game(string name, params (string Map, string Text)[] maps)
    {
        var root = Path.Combine(_root, name);
        Directory.CreateDirectory(root);
        if (maps.Length > 0) Directory.CreateDirectory(Path.Combine(root, "RM4"));
        foreach (var (map, text) in maps) File.WriteAllText(Path.Combine(root, "RM4", map), text);
        return root;
    }

    [Fact]
    public void TheMapsSayWhetherACopyHasTheObserverMode()
    {
        const string plain = "void main(void) {\n   if (false == true) {\n   }\n}";
        const string watched = "void main(void) {\n   if (rmIsObserverMode() == true) {\n   }\n}";
        Assert.False(ObserverMaps.In(Game("normal", ("andes.xs", plain), ("pampas.xs", plain))));
        // One map is enough, whichever comes first.
        Assert.True(ObserverMaps.In(Game("observer", ("andes.xs", plain), ("pampas.xs", watched))));
        // Another mod: no such folder, or maps that know nothing of it.
        Assert.Null(ObserverMaps.In(Game("other")));
        Assert.Null(ObserverMaps.In(Game("other maps", ("andes.xs", "void main(void) { }"))));
        Assert.Null(ObserverMaps.In(null));
    }

    private static RoomCopy Copy(bool active = false, bool same = true, bool? observer = true, RoomLanAvailability entry = RoomLanAvailability.Available, bool read = true)
        => new("id", "WoL", "1.2.0e", @"D:\WoL", active, read ? new RoomCopyCheck(observer, entry, same) : null);

    /// <summary>The server compares the version only on the way in, so a copy of another one is never
    /// offered, and neither is one that has not been looked at yet.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_OnlyAnotherCopyOfTheSameVersionCanBePicked()
    {
        Assert.True(Copy().CanPick);
        Assert.False(Copy(active: true).CanPick);
        Assert.False(Copy(same: false).CanPick);
        Assert.False(Copy(read: false).CanPick);
    }

    [Fact]
    public void EachCopySaysWhatItIsGoodFor()
    {
        var previous = Strings.Language;
        try
        {
            Strings.SetLanguage(Strings.LangEs);
            Assert.Equal("Con modo observador · entrada automática lista", Copy().Says());
            Assert.Equal("Sin modo observador · entrada automática sin preparar", Copy(observer: false, entry: RoomLanAvailability.NotSetUp).Says());
            // A mod whose maps know nothing of observers is not said to lack them.
            Assert.Equal("Entrada automática lista", Copy(observer: null).Says());
            Assert.Equal("Otra versión: no sirve para esta sala.", Copy(same: false).Says());
            Assert.Equal("Revisando esta copia…", Copy(read: false).Says());
        }
        finally { Strings.SetLanguage(previous); }
    }

    /// <summary>A single copy leaves the chip of always. With several it names the one in use, and opens only
    /// while the room waits.</summary>
    [Theory]
    [InlineData("172-watch", false, false)]
    [InlineData("172-copies", true, true)]
    [InlineData("172-count", true, false)]
    [InlineData("172-game", true, false)]
    public void TheChipNamesTheCopyAndOpensOnlyInTheWaitingRoom(string sample, bool several, bool opens)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = EloPreviewTests.RoomTab();
            tab.ShowSampleRoom(RoomDemoData.ByName(sample));
            var w = tab.LobbyWindowForTests!;
            Assert.Equal(several ? Visibility.Collapsed : Visibility.Visible, w.RoomVersionChip.Visibility);
            Assert.Equal(several ? Visibility.Visible : Visibility.Collapsed, w.RoomCopyChip.Visibility);
            if (!several) return;
            Assert.Equal("WoL normal", w.RoomCopyName.Text);
            Assert.Equal(opens, w.RoomCopyArrow.Visibility == Visibility.Visible);
            Assert.Equal(opens, w.RoomCopyChip.Focusable);
        });
        Assert.Null(error);
    }

    [Fact]
    public void ARowIsPressedOnlyWhenItsCopyCanBePicked()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            foreach (var (copy, canSwitch, free) in new[]
            {
                (Copy(), true, true), (Copy(), false, false), (Copy(active: true), true, false), (Copy(same: false), true, false), (Copy(read: false), true, false),
            })
            {
                var pressed = false;
                var row = MultiplayerTab.BuildRoomCopy(copy, canSwitch, () => pressed = true);
                row.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal(free, pressed);
                Assert.Equal(free, row.IsHitTestVisible);
                // The keyboard finds the one in use, and nothing that cannot be picked.
                Assert.Equal(free || copy.Active, row.Focusable);
            }
        });
        Assert.Null(error);
    }

    /// <summary>A copy without the helper says so of THIS copy: the other one may have it.</summary>
    [Fact]
    public void TheStripSpeaksOfThisCopyWhenThereAreSeveral()
    {
        Assert.Equal("LanCardNotSetUpShort", RoomLanEntryView.For(RoomLanAvailability.NotSetUp, true, true).ShortKey);
        var card = RoomLanEntryView.For(RoomLanAvailability.NotSetUp, true, true, severalCopies: true);
        Assert.Equal(("LanCardCopyNotSetUpShort", "LanCardSetUp"), (card.ShortKey, card.ActionKey));
    }
}
