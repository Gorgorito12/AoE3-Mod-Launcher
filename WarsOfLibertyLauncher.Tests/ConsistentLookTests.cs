using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Five things that used to be done in two ways depending on the screen (maintainer, 2026-12-22):
/// the veil under a title, the date of a medal, the name of the settings, the letter of a main
/// button and when "Invite" is offered.
/// </summary>
[Collection("wpf-and-language")]
public class ConsistentLookTests
{
    /// <summary>The colours of the catalog's mods, as the launcher paints them, and its own blue.</summary>
    [Theory]
    [InlineData("#1fa3a3")]
    [InlineData("#3a8cd9")]
    [InlineData("#3b5bd6")]
    [InlineData("#3f9d5a")]
    [InlineData("#6598b6")]
    [InlineData("#8f9a2e")]
    [InlineData("#c8102e")]
    public void AMainButtonHasAWhiteLetterWhateverTheMod(string hex)
    {
        Assert.True(ModAccent.TryParse(hex, out var color));
        var accent = ModAccent.Normalize(color);
        Assert.Equal(Colors.White, ModAccent.OnAccent(accent));
        Assert.True(ModAccent.Contrast(accent, Colors.White) >= 3);
    }

    [Fact]
    public void TheLaunchersBlueHasAWhiteLetterAndAGoldTooLightForItANavyOne()
    {
        Assert.Equal(Colors.White, ModAccent.OnAccent(Color.FromRgb(0x2F, 0x7F, 0xE0)));
        Assert.True(ModAccent.TryParse("#caa14a", out var gold));
        Assert.Equal(ModAccent.Navy, ModAccent.OnAccent(ModAccent.Normalize(gold)));
    }

    [Fact]
    public void AMedalsDateReadsAsEveryOtherDate()
    {
        var previous = Strings.Language;
        var iso = $"{DateTime.Now.Year}-03-02T18:00:00Z";
        try
        {
            Strings.SetLanguage(Strings.LangEs);
            Assert.Equal("2 mar", AchievementsView.ShortDate(iso));
            Assert.Equal("2 mar 2020", AchievementsView.ShortDate("2020-03-02T18:00:00Z"));
            Strings.SetLanguage(Strings.LangEn);
            Assert.Equal("Mar 2", AchievementsView.ShortDate(iso));
        }
        finally { Strings.SetLanguage(previous); }
    }

    /// <summary>"Configuración" is Windows' word, or what a file holds; the launcher's is "Ajustes".</summary>
    [Fact]
    public void SpanishCallsTheLaunchersSettingsAjustes()
    {
        var table = (System.Collections.IDictionary)typeof(Strings)
            .GetFields(BindingFlags.NonPublic | BindingFlags.Static)
            .First(f => typeof(System.Collections.IDictionary).IsAssignableFrom(f.FieldType)
                        && f.GetValue(null) is System.Collections.IDictionary d && d.Contains("DlgLauncherSettingsTitle"))
            .GetValue(null)!;
        var allowed = new[] { "DlgUninstallOptRegistryDesc" };   // Windows' own Settings app
        var wrong = table.Keys.Cast<string>()
            .Where(k => !allowed.Contains(k))
            .Where(k => System.Text.RegularExpressions.Regex.IsMatch(Strings.GetIn(Strings.LangEs, k),
                @"^Configuración( del launcher| de notificaciones)?$|en Configuración\b|Configuración [→›>]"))
            .ToList();
        Assert.True(wrong.Count == 0, string.Join(", ", wrong));
        Assert.True(table.Count > 1000);
    }

    [Theory]
    [InlineData(false, true, 1, 2, true)]    // a free seat
    [InlineData(false, true, 2, 2, false)]   // full
    [InlineData(false, true, 2, 3, true)]    // the two players are in, an observer's seat is free
    [InlineData(false, false, 1, 2, false)]  // the countdown, the game or the result
    [InlineData(true, true, 1, 2, false)]    // a tournament or quick match room
    [InlineData(false, true, 1, 0, true)]    // capacity not known: offered, the server decides
    public void InviteIsOfferedOnlyWhileSomebodyCouldSitDown(bool fixedRoom, bool inLobby, int members, int capacity, bool shows)
        => Assert.Equal(shows, RoomInviteRule.Shows(fixedRoom, inLobby, members, capacity));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void THE_ONE_THAT_MATTERS_APictureNeverGoesUpWithoutTheVeilUnderTheTitle(bool picked)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var (config, current) = (ModDialogChrome.Config, ModDialogChrome.Current);
            var (mod, file) = MatchmakingTests.ModWithPicture();
            try
            {
                ModDialogChrome.Config = new LauncherConfig();
                ModDialogChrome.Current = mod;
                var window = new Window();
                var root = new Grid();
                var bar = new TitleBar();
                root.Children.Add(bar);
                window.Content = root;
                if (picked) ModDialogChrome.AttachPicked(window, bar, root, mod, 700);
                else ModDialogChrome.Attach(window, bar);

                var veil = Assert.Single(root.Children.OfType<Rectangle>(), r => r.Name == ModDialogChrome.AcrossVeilName);
                var picture = root.Children.OfType<Border>().First(b => b.Background is ImageBrush);
                Assert.True(root.Children.IndexOf(picture) < root.Children.IndexOf(veil));
                Assert.True(root.Children.IndexOf(veil) < root.Children.IndexOf(bar));
                Assert.True(veil.Height >= picture.Height);

                // No picture, no veil: over the plain navy it would only be a stain.
                ModDialogChrome.Config = new LauncherConfig { ShowModImage = false };
                var bare = new Grid();
                var plain = new Window { Content = bare };
                if (picked) ModDialogChrome.AttachPicked(plain, bar, bare, mod, 700);
                else ModDialogChrome.Attach(plain, bar);
                Assert.DoesNotContain(bare.Children.OfType<Rectangle>(), r => r.Name == ModDialogChrome.AcrossVeilName);
            }
            finally
            {
                (ModDialogChrome.Config, ModDialogChrome.Current) = (config, current);
                try { System.IO.File.Delete(file); } catch (System.IO.IOException) { }
            }
        });
        Assert.Null(error);
    }
}
