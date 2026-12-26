using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Design 158: the player's cover runs behind the page and is darkened only where there are words, as much as
/// that picture needs. The figures it is compared with come from the design's own page, run on its own pictures.
/// </summary>
[Collection("wpf-and-language")]
public class ProfileCoverTests
{
    private static readonly string Design = Path.Combine(AgentRulesTests.RepoRoot(), "docs", "design", "design_portada_158");

    // ---------------------------------------------------------------- against the design

    private static readonly Lazy<Dictionary<string, (double Width, double Height, byte[] Cells)>> Pictures = new(() =>
    {
        var page = File.ReadAllText(Path.Combine(Design, "Perfil portada.dc.html"));
        return Regex.Matches(page, "\"((?:portadas|logros_arte)/[^\"]+)\":\\[(\\d+),(\\d+),\"([0-9a-f]+)\"\\]").ToDictionary(
            m => m.Groups[1].Value,
            m => (double.Parse(m.Groups[2].Value), double.Parse(m.Groups[3].Value), Convert.FromHexString(m.Groups[4].Value)));
    });

    private static ProfileCoverLight LightOf(string picture)
    {
        var (width, height, cells) = Pictures.Value[picture];
        return new ProfileCoverLight(width, height, cells);
    }

    /// <summary>The part each picture keeps in the page is the launcher's own table.</summary>
    private static (double X, double Y) FocusOf(string picture)
    {
        string id = Path.GetFileNameWithoutExtension(picture);
        if (picture.StartsWith("portadas/", StringComparison.Ordinal)) return ProfileCoverView.FocusOf(id);
        return (.5, AchievementArt.Of(id.Replace("_alt", ""))!.FocusY);
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_TheVeilsAreTheDesigns()
    {
        var lines = File.ReadAllLines(Path.Combine(Design, "specs", "velos.txt")).Where(l => !l.StartsWith('#')).ToList();
        Assert.Equal(125, lines.Count);
        Assert.Equal(25, Pictures.Value.Count);
        foreach (var line in lines)
        {
            var part = line.Split('|');
            var size = part[1].Split('x').Select(double.Parse).ToArray();
            double width = size[0], height = size[1], header = double.Parse(part[2]), under = header + 46;
            var shape = ProfileLayout.For(width, height);
            Assert.Equal(header, ProfileLayout.Hero(shape).Height);
            var (x, y) = FocusOf(part[0]);
            var veils = ProfileCoverVeils.For(LightOf(part[0]), x, y, width, header, under, ProfileCoverVeils.Foot(under, height),
                ProfileCoverWords.Drawn(width, header, shape.Tall, shape.OneColumn));
            var expected = part[3].Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            var real = new[] { veils.Name, veils.Rank, veils.Tabs, veils.Page };
            for (int i = 0; i < 4; i++)
                Assert.True(Math.Abs(expected[i] - real[i]) <= .0051, $"{line}: number {i + 1} is {real[i]:0.000}");
        }
    }

    /// <summary>The design read its squares from the same files the launcher ships.</summary>
    [Fact]
    public void ThePicturesAreReadAsTheDesignReadThem() => OnSta(() =>
    {
        foreach (var id in AchievementArt.Ids)
        {
            string name = "logros_arte/" + id + (id == "war_triple_alliance" ? "_alt" : "") + ".jpg";
            var painting = AchievementPictures.Scene(id, earned: true, AchievementPictures.FileHeight)!;
            var (x, y) = FocusOf(name);
            ProfileCoverVeils With(ProfileCoverLight light) => ProfileCoverVeils.For(light, x, y, 1100, 244, 290, 456, ProfileCoverWords.Drawn(1100, 244, tall: true, oneColumn: false));
            var (ours, theirs) = (With(ProfileCoverBackdrop.LightOf(painting)), With(LightOf(name)));
            foreach (var (a, b) in new[] { (ours.Name, theirs.Name), (ours.Rank, theirs.Rank), (ours.Tabs, theirs.Tabs), (ours.Page, theirs.Page) })
                Assert.True(Math.Abs(a - b) <= .02, $"{id}: {ours} and the design's {theirs}");
        }
    });

    // ---------------------------------------------------------------- the sums

    [Theory]
    [InlineData(.2, 0)]
    [InlineData(.25, 0)]
    [InlineData(1, .806)]
    public void OnlyWhatThePictureNeeds(double light, double dark)
        => Assert.Equal(dark, ProfileCoverVeils.Needed(light, 0), 3);

    [Fact]
    public void ThePictureEndsAtSixTenthsAndAlwaysPastTheTabs()
    {
        Assert.Equal(456, ProfileCoverVeils.Foot(290, 760));
        Assert.Equal(380, ProfileCoverVeils.Foot(290, 620));
    }

    [Fact]
    public void AGradientHasNoPointOutsideItsStretch()
    {
        var stops = ProfileCoverVeils.Within(new VeilStop[] { new(-100, 0), new(100, 1), new(300, .5) }, 200);
        Assert.Equal(new VeilStop[] { new(0, .5), new(100, 1), new(200, .75) }, stops);
        Assert.Equal(new VeilStop[] { new(0, .5), new(56, 0), new(456, 0) }, ProfileCoverVeils.Within(ProfileCoverVeils.FromTitle, 456));
    }

    /// <summary>The design's words are the least; a longer name takes the veil with it and the tabs' after.</summary>
    [Fact]
    public void LongerWordsTakeTheVeilFurtherAndShorterOnesDoNotShortenIt()
    {
        var drawn = ProfileCoverWords.Drawn(1100, 244, tall: true, oneColumn: false);
        Assert.Equal(new ProfileCoverWords(430, 500, 715, 954, 110), drawn);
        Assert.Equal(drawn, drawn.Reach(300, 400, 800, 960, 130));
        Assert.Equal(drawn, drawn.Reach(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN));
        var longer = drawn.Reach(name: 610, tabs: 520, rank: 640, badge: 940, rankTop: 90);
        Assert.Equal(new ProfileCoverWords(650, 720, 616, 940, 84), longer);
    }

    // ---------------------------------------------------------------- as it is drawn

    private static BitmapSource Flat(byte grey, int width = 320, int height = 180)
    {
        var pixels = Enumerable.Repeat(grey, width * height * 4).ToArray();
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        picture.Freeze();
        return picture;
    }

    private static void Lay(FrameworkElement e, double width, double height)
    {
        e.Measure(new Size(width, height));
        e.Arrange(new Rect(0, 0, width, height));
        e.UpdateLayout();
    }

    private static (Func<double, double, double> Light, ProfileCoverBackdrop Backdrop) Draw(byte grey, double width, double height)
    {
        var shape = ProfileLayout.For(width, height);
        var backdrop = new ProfileCoverBackdrop();
        var page = new Grid { Background = new SolidColorBrush(GlassTheme.PageNavy), Children = { backdrop } };
        backdrop.Show("k", () => new CoverPicture(Flat(grey), .5, .5), null, shape, ProfileLayout.Hero(shape).Height, 46);
        Lay(page, width, height);
        var shot = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        shot.Render(page);
        var pixels = new byte[(int)width * (int)height * 4];
        shot.CopyPixels(pixels, (int)width * 4, 0);
        return ((x, y) =>
        {
            int at = ((int)y * (int)width + (int)x) * 4;
            return (.114 * pixels[at] + .587 * pixels[at + 1] + .299 * pixels[at + 2]) / 255;
        }, backdrop);
    }

    /// <summary>White is the worst cover there is: behind every word it is left at a quarter of its light.</summary>
    [Theory]
    [InlineData(1100, 760)]
    [InlineData(780, 640)]
    [InlineData(1100, 560)]
    [InlineData(780, 500)]
    [InlineData(1920, 1040)]
    public void THE_ONE_THAT_MATTERS_AWhiteCoverStillLetsTheWordsBeRead(double width, double height) => OnSta(() =>
    {
        var (light, backdrop) = Draw(255, width, height);
        var (_, words, foot, _) = backdrop.Drawn!.Value;
        double header = ProfileLayout.Hero(ProfileLayout.For(width, height)).Height, under = header + 46;
        void Under(double limit, string where, double left, double top, double right, double bottom)
        {
            for (double y = top; y < bottom; y += 6)
                for (double x = left; x < right; x += 9)
                    Assert.True(light(x, y) <= limit, $"{where} at {x},{y}: {light(x, y):0.00}");
        }
        Under(.27, "the name", 2, 44, words.Name - 20, header);
        Under(.27, "the rank", words.Rank + 14, words.RankTop + 8, width - 2, header - 18);
        Under(.27, "the tabs", 2, header + 10, words.Tabs, under - 4);
        Under(.31, "the page", 2, under + 26, width - 2, foot);
        // Past its end there is only the page.
        Under(light(5, height - 5) + .005, "past the picture", 2, foot + 1, width - 2, height - 2);
    });

    [Fact]
    public void WhereThereAreNoWordsThePictureIsLeftAlone() => OnSta(() =>
    {
        // As light as may be left behind words, so nothing has to be darkened for it.
        var (light, _) = Draw(64, 1920, 1040);
        for (double y = 60; y < 200; y += 10) Assert.Equal(64 / 255d, light(1000, y), 2);
        // It is still there behind the first lines of the page, and going.
        double first = light(1000, 320), later = light(1000, 560);
        Assert.InRange(first, .1, .25);
        Assert.InRange(later, light(1000, 1000) - .01, first);
    });

    // ---------------------------------------------------------------- in the window

    private static void OnSta(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            try
            {
                Strings.SetLanguage(Strings.LangEs);
                body();
            }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    private static object? Field(MultiplayerTab tab, string name)
        => typeof(MultiplayerTab).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tab);

    private static (MultiplayerTab Tab, ProfileWindow Window) Open(string name, bool hidden = false)
    {
        var tab = new MultiplayerTab { SuppressLobbyShow = true };
        var entry = ((ProfileCache)Field(tab, "_profileCache")!).Get("p1", DateTime.UtcNow);
        entry.Standing = new EloSnapshot
        {
            Rating = hidden ? 0 : 1650, GamesPlayed = 40, RatingPrivate = hidden,
            Ladders = hidden ? null : new LadderStandings { Default = new LadderStanding { Rating = 1650, GamesPlayed = 40, PlacementPlayed = 10, PlacementRequired = 10, LadderRank = 3, LadderSize = 20 } },
        };
        entry.History = new();
        entry.AskedUtc = DateTime.UtcNow;
        tab.OpenProfileOf("p1", name, "kaiser");
        var window = (ProfileWindow)Field(tab, "_profileWindow")!;
        Lay((FrameworkElement)window.Content, window.Width, window.Height);
        return (tab, window);
    }

    private static IEnumerable<T> Under<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in Under<T>(child)) yield return deeper;
        }
    }

    [Theory]
    [InlineData("Kaiser")]
    [InlineData("Maximiliano de Habsburgo-Lorena")]
    public void TheVeilIsAsLongAsTheName(string name) => OnSta(() =>
    {
        var (tab, window) = Open(name);
        var words = window.ProfileBackdrop.Drawn!.Value.Words;
        var text = Under<TextBlock>(window.ProfileHeroHost).Single(t => t.Text == name);
        double end = text.TranslatePoint(new Point(text.DesiredSize.Width, 0), window.ProfileBackdrop).X;
        Assert.True(words.Name - 20 >= end, $"the name ends at {end}, its veil at {words.Name - 20}");
        Assert.True(words.Tabs >= words.Name + ProfileCoverWords.NameToTabs);
        if (name == "Kaiser") Assert.Equal(430, words.Name, 1);
        else Assert.True(words.Name > 430);
        tab.CloseProfileWindow();
    });

    /// <summary>It was tall in the Summary alone: every other tab moved the page and started the badge again.</summary>
    [Fact]
    public void TheHeaderIsTheSameInEverySection() => OnSta(() =>
    {
        var (tab, window) = Open("Kaiser");
        var header = window.ProfileHeroHost.Children[0];
        foreach (var section in new[] { "History", "Civs", "Overview" })
        {
            Under<Button>((DependencyObject)window.Content).Single(b => AutomationProperties.GetAutomationId(b) == "ProfileTab:" + section)
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Lay((FrameworkElement)window.Content, window.Width, window.Height);
            Assert.Same(header, window.ProfileHeroHost.Children[0]);
            Assert.Equal(244, window.ProfileHeroHost.ActualHeight, 1);
        }
        tab.CloseProfileWindow();
    });

    [Fact]
    public void TheCoverIsBehindEverythingAndHoldsNoText() => OnSta(() =>
    {
        var (tab, window) = Open("Kaiser");
        Assert.Same(window.ProfileBackdrop, window.ProfileContentRoot.Children[0]);
        Assert.Equal(3, Grid.GetRowSpan(window.ProfileBackdrop));
        Assert.Equal(0, VisualTreeHelper.GetChildrenCount(window.ProfileBackdrop));
        Assert.False(window.ProfileBackdrop.IsHitTestVisible);
        // The title bar still drags the window, and lets the picture through.
        Assert.Equal(0, ((SolidColorBrush)window.TitleBarControl.Background).Color.A);
        Assert.Empty(Under<ScenePicture>(window.ProfileHeroHost));
        // The header clipped the cover it used to hold. Now that would cut the badge's glow in a straight line.
        Assert.False(window.ProfileHeroHost.ClipToBounds);
        tab.CloseProfileWindow();
    });

    /// <summary>The colour under the badge is the rank's: it would tell what a private profile keeps.</summary>
    [Fact]
    public void APrivateProfileHasNoGlow() => OnSta(() =>
    {
        var (tab, window) = Open("Kaiser");
        Assert.NotNull(window.ProfileBackdrop.Drawn!.Value.Glow);
        tab.CloseProfileWindow();
        (tab, window) = Open("Kaiser", hidden: true);
        Assert.Null(window.ProfileBackdrop.Drawn!.Value.Glow);
        tab.CloseProfileWindow();
    });

    // ---------------------------------------------------------------- the picture in a large window

    [Fact]
    public void ALargerPictureIsReadOnlyWhenThereIsOneAndNeverHeldOpen() => OnSta(() =>
    {
        string file = Path.Combine(Path.GetTempPath(), "cover-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            void Save(int width)
            {
                var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(Flat(90, width, 40)) } };
                using var to = File.Create(file);
                encoder.Save(to);
            }
            Save(1920);
            Assert.Null(ProfileCoverBackdrop.ReadWhole(file, 1920));
            Assert.Equal(1920, ProfileCoverBackdrop.ReadWhole(file, 1280)!.PixelWidth);
            // The catalog can still replace it.
            Save(3840);
            Assert.Equal(ProfileCoverBackdrop.Widest, ProfileCoverBackdrop.ReadWhole(file, 1280)!.PixelWidth);
        }
        finally { File.Delete(file); }
    });
}
