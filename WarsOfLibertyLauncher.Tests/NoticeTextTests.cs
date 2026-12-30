using System.Text.Json;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The bell kept every notice as a finished sentence, so changing the launcher to English left the whole
/// history in Spanish (reported on 2026-12-25). It keeps what each one says now, and reads the old ones.
/// </summary>
[Collection("wpf-and-language")]
public class NoticeTextTests
{
    private const string En = Strings.LangEn, Es = Strings.LangEs;

    private static void In(string language, Action body)
    {
        var previous = Strings.Language;
        try
        {
            Strings.SetLanguage(language);
            body();
        }
        finally { Strings.SetLanguage(previous); }
    }

    private static NotificationCenter Bell(LauncherConfig config) => new(config, persist: () => { });

    private static MedalRef MedalOf(string id, int tier = 0) => new() { Id = id, Name = "from the server", Tier = tier };

    /// <summary>One of every notice the launcher can raise, with its words in both languages.</summary>
    private static readonly (string What, Action<NotificationCenter> Raise, string[] En, string[] Es)[] Every =
    {
        ("an update waiting", b => b.RaiseUpdateAvailable("wol", "1.2.0f", NoticeText.Of("NotifUpdateAvailableTitle"), NoticeText.Of("NotifUpdateAvailableBody", "Wars of Liberty", "1.2.0f")),
            new[] { "Update available", "Wars of Liberty 1.2.0f is available to download." }, new[] { "Actualización disponible", "Wars of Liberty 1.2.0f está disponible para descargar." }),
        ("an update made", b => b.RaiseUpdateFinished("wol", "1.2.0e", NoticeText.Of("NotifUpdateFinishedTitle"), NoticeText.Of("NotifUpdateFinishedBody", "Wars of Liberty", "1.2.0e")),
            new[] { "Update complete", "Wars of Liberty was updated to 1.2.0e." }, new[] { "Actualización completada", "Wars of Liberty se actualizó a 1.2.0e." }),
        ("an install", b => b.RaiseInstalled("improvement-mod", "1.4", NoticeText.Of("NotifInstalledTitle"), NoticeText.Of("NotifInstalledBody", "Improvement Mod", "1.4")),
            new[] { "Installation complete", "Improvement Mod was installed (1.4)." }, new[] { "Instalación completada", "Improvement Mod se instaló (1.4)." }),
        ("a copy", b => b.RaiseInstalled("wol", "1.4", NoticeText.Of("NotifCopyInstalledTitle"), NoticeText.Of("NotifCopyInstalledBody", "Wars of Liberty", "1.4")),
            new[] { "Copy installed", "A new copy of Wars of Liberty was installed (1.4)." }, new[] { "Copia instalada", "Se instaló una nueva copia de Wars of Liberty (1.4)." }),
        ("a version picked", b => b.RaiseInstalled("wol", "1.0", NoticeText.Of("NotifVersionInstalledTitle"), NoticeText.Of("NotifVersionInstalledBody", "Wars of Liberty", "1.0")),
            new[] { "Version installed", "Wars of Liberty is now on 1.0." }, new[] { "Versión instalada", "Wars of Liberty quedó en la versión 1.0." }),
        ("a repair", b => b.RaiseInstalled("wol", "1.0", NoticeText.Of("NotifRepairFinishedTitle"), NoticeText.Of("NotifRepairFinishedBody", "Wars of Liberty")),
            new[] { "Repair complete", "Wars of Liberty's files were restored." }, new[] { "Reparación completada", "Se restauraron los archivos de Wars of Liberty." }),
        ("the launcher", b => b.RaiseLauncherUpdate("v1.2.0", NoticeText.Of("NotifLauncherUpdateTitle"), NoticeText.Of("NotifLauncherUpdateBody", "v1.2.0")),
            new[] { "Launcher update available", "Version v1.2.0 of the launcher is available. Click to update." }, new[] { "Actualización del launcher", "La versión v1.2.0 del launcher está disponible. Haz clic para actualizar." }),
        ("offline", b => b.RaiseConnectivity(true, NoticeText.Of("NotifOfflineTitle"), NoticeText.Of("NotifOfflineBody")),
            new[] { "You're offline", "Installed mods stay playable; online features are paused until you reconnect." }, new[] { "Sin conexión", "Los mods instalados siguen jugables; las funciones en línea se pausan hasta reconectar." }),
        ("online", b => b.RaiseConnectivity(false, NoticeText.Of("NotifOnlineTitle"), NoticeText.Of("NotifOnlineBody")),
            new[] { "Back online", "Online features are available again." }, new[] { "Conexión restaurada", "Las funciones en línea vuelven a estar disponibles." }),
        ("a translation", b => b.RaiseNewTranslation("wol", "es@1", "es", NoticeText.Of("NotifNewTranslationTitle"), NoticeText.Of("NotifNewTranslationBody", "Wars of Liberty", "Español")),
            new[] { "New translation", "A new translation is available for Wars of Liberty: Español." }, new[] { "Nueva traducción", "Hay una nueva traducción para Wars of Liberty: Español." }),
        ("a version of a translation", b => b.RaiseNewTranslation("wol", "es@2", "es", NoticeText.Of("NotifNewTranslationTitle"), NoticeText.Of("NotifNewTranslationVersionBody", "Wars of Liberty", "Español", "2.1", "Papillo")),
            new[] { "New translation", "Español 2.1 by Papillo is available for Wars of Liberty." }, new[] { "Nueva traducción", "Ya está disponible Español 2.1 de Papillo para Wars of Liberty." }),
        ("a mod", b => b.RaiseNewMod("hundred-days", NoticeText.Of("NotifNewModTitle"), NoticeText.Of("NotifNewModBody", "Hundred Days")),
            new[] { "New mod available", "Hundred Days was just added to the Workshop." }, new[] { "Nuevo mod disponible", "Hundred Days se acaba de añadir al Workshop." }),
        ("a patch", b => { b.SeedCatalogVersionBaseline(new Dictionary<string, string> { ["hundred-days"] = "1.2" }); b.RaiseModPatch("hundred-days", "1.3", NoticeText.Of("NotifModPatchTitle"), NoticeText.Of("NotifModPatchBody", "Hundred Days", "1.3")); },
            new[] { "New patch published", "Hundred Days released 1.3. You don't have this mod installed." }, new[] { "Nuevo parche publicado", "Hundred Days ha publicado la 1.3. No tienes este mod instalado." }),
        ("a medal", b => b.RaiseAchievements("wol", new[] { "a" }, NoticeText.Of("NotifAchievementTitle"), NoticeText.Of("NotifAchievementBody", AchievementsView.NoticeName(MedalOf("iron_streak")), "Wars of Liberty")),
            new[] { "Achievement unlocked", "Iron Streak · Wars of Liberty" }, new[] { "Logro desbloqueado", "Racha de hierro · Wars of Liberty" }),
        ("a general medal", b => b.RaiseAchievements("*", new[] { "d" }, NoticeText.Of("NotifAchievementTitle"), AchievementsView.NoticeBody(new[] { MedalOf("iron_streak") }, "*")),
            new[] { "Achievement unlocked", "Iron Streak · General" }, new[] { "Logro desbloqueado", "Racha de hierro · Generales" }),
        ("several general medals", b => b.RaiseAchievements("*", new[] { "e", "f" }, NoticeText.Of("NotifAchievementTitle"), AchievementsView.NoticeBody(new[] { MedalOf("iron_streak"), MedalOf("veteran") }, "*")),
            new[] { "Achievement unlocked", "2 new general medals" }, new[] { "Logro desbloqueado", "2 medallas generales nuevas" }),
        ("several medals", b => b.RaiseAchievements("wol", new[] { "b", "c" }, NoticeText.Of("NotifAchievementTitle"), NoticeText.Of("NotifAchievementsBody", 2, "Wars of Liberty")),
            new[] { "Achievement unlocked", "2 new medals in Wars of Liberty" }, new[] { "Logro desbloqueado", "2 medallas nuevas en Wars of Liberty" }),
        ("the month", b => b.RaiseMonthlyHighlights("2026-10", NoticeText.Of("NotifHighlightsTitle", NoticeText.MonthOf("2026-10")),
                NoticeText.InOneLine(NoticeText.Of("NotifHighlightsClimb", "El Taita", 197), NoticeText.Of("NotifHighlightsMatches", "NathanR06", 41), NoticeText.Of("NotifHighlightsStreak", "Siux", 7))),
            new[] { "October's highlights", "El Taita climbed 197 ELO · NathanR06 played 41 matches · Siux won 7 in a row" }, new[] { "Destacados de octubre", "El Taita subió 197 de ELO · NathanR06 jugó 41 partidas · Siux ganó 7 seguidas" }),
        ("a match", b => b.RaiseMatchRated("wol", "m1", NoticeText.Of("NotifMatchRatedTitle"), NoticeText.Of("NotifMatchRatedBodyDelta", NoticeText.Of("MpResultWin"), "+12")),
            new[] { "A match of yours was rated", "The recording was read after the match ended: Victory (+12)." }, new[] { "Se puntuó una partida tuya", "La grabación se leyó después de terminar la partida: Victoria (+12)." }),
        ("a match without points", b => b.RaiseMatchRated("wol", "m2", NoticeText.Of("NotifMatchRatedTitle"), NoticeText.Of("NotifMatchRatedBody", NoticeText.Of("MpResultLoss"))),
            new[] { "A match of yours was rated", "The recording was read after the match ended: Defeat." }, new[] { "Se puntuó una partida tuya", "La grabación se leyó después de terminar la partida: Derrota." }),
        ("a refund", b => b.RaiseRatingRefund("r1", NoticeText.InOneLine(NoticeText.Of("NotifRefundTitle"), NoticeText.Of("MpModeTeams")), RefundView.Notice(34)),
            new[] { "Points refunded · Teams", "You got 34 points back: an opponent you lost to was penalized for cheating." }, new[] { "Puntos devueltos · Equipos", "Recuperaste 34 puntos: un rival contra el que perdiste fue sancionado por hacer trampas." }),
        ("a refund of one", b => b.RaiseRatingRefund("r2", NoticeText.InOneLine(NoticeText.Of("NotifRefundTitle"), NoticeText.Of("MpModeOneVsOne")), RefundView.Notice(1)),
            new[] { "Points refunded · 1v1", "You got 1 point back: an opponent you lost to was penalized for cheating." }, new[] { "Puntos devueltos · 1v1", "Recuperaste 1 punto: un rival contra el que perdiste fue sancionado por hacer trampas." }),
    };

    public static TheoryData<int, string> EachWay()
    {
        var data = new TheoryData<int, string>();
        for (var i = 0; i < Every.Length; i++)
        {
            data.Add(i, Es);
            data.Add(i, En);
        }
        return data;
    }

    private static string[] WordsOf(NotificationItem item) => new[] { item.Title, item.Body };

    private static string[] Said(int notice, string language) => language == En ? Every[notice].En : Every[notice].Es;

    private static string Other(string language) => language == En ? Es : En;

    [Theory]
    [MemberData(nameof(EachWay))]
    public void THE_ONE_THAT_MATTERS_ANoticeFollowsTheLanguage(int notice, string raisedIn) => In(raisedIn, () =>
    {
        var config = new LauncherConfig();
        var bell = Bell(config);
        Every[notice].Raise(bell);
        var item = Assert.Single(bell.Items);
        Assert.Equal(Said(notice, raisedIn), WordsOf(item));

        Strings.SetLanguage(Other(raisedIn));
        Assert.Equal(Said(notice, Other(raisedIn)), WordsOf(item));

        // And after a restart, from the file.
        var file = JsonSerializer.Serialize(config);
        Strings.SetLanguage(raisedIn);
        var again = Assert.Single(Bell(JsonSerializer.Deserialize<LauncherConfig>(file)!).Items);
        Assert.Equal(Said(notice, raisedIn), WordsOf(again));
    });

    /// <summary>What every player has in the file today: the sentence and nothing else.</summary>
    [Theory]
    [MemberData(nameof(EachWay))]
    public void THE_ONE_THAT_MATTERS_ANoticeSavedAsASentenceFollowsItToo(int notice, string savedIn) => In(savedIn, () =>
    {
        var before = Bell(new LauncherConfig());
        Every[notice].Raise(before);
        var item = before.Items[0];
        var config = new LauncherConfig
        {
            Notifications = new() { new NotificationItem { Kind = item.Kind, ModId = item.ModId, TargetId = item.TargetId, Read = true, Title = item.Title, Body = item.Body } },
        };

        var after = Assert.Single(Bell(config).Items);
        Assert.Equal(Said(notice, savedIn), WordsOf(after));
        Assert.True(after.Read);
        Strings.SetLanguage(Other(savedIn));
        Assert.Equal(Said(notice, Other(savedIn)), WordsOf(after));
    });

    [Fact]
    public void AMedalOfARankSaysItsAgeInTheLanguageToo() => In(Es, () =>
    {
        var name = AchievementsView.NoticeName(MedalOf("promotion", tier: 1));
        Assert.Equal(AchievementsView.Announce(MedalOf("promotion", tier: 1)).Name, name.ToString());
        var config = new LauncherConfig
        {
            Notifications = new() { new NotificationItem { Kind = NotificationKind.AchievementUnlocked, Title = "Logro desbloqueado", Body = name + " · Wars of Liberty" } },
        };
        var saved = Bell(config).Items[0];
        Strings.SetLanguage(En);
        Assert.Equal(AchievementsView.Announce(MedalOf("promotion", tier: 1)).Name + " · Wars of Liberty", saved.Body);
    });

    /// <summary>What it says when nobody here could have written it, or it could be read in two ways.</summary>
    [Theory]
    // Its author's words, even when they are the launcher's own.
    [InlineData(NotificationKind.Announcement, "Conexión restaurada", "Las funciones en línea vuelven a estar disponibles.")]
    // A sentence of another version of the launcher.
    [InlineData(NotificationKind.NewMod, "Nuevo mod disponible", "Hundred Days llegó al Workshop.")]
    // The title of one with the text of another.
    [InlineData(NotificationKind.Installed, "Copia instalada", "Se restauraron los archivos de Wars of Liberty.")]
    // Which "de" parts the version from the translator?
    [InlineData(NotificationKind.NewTranslation, "Nueva traducción", "Ya está disponible Español 2.1 de Juan de Dios para Wars of Liberty.")]
    // A medal that is gone.
    [InlineData(NotificationKind.AchievementUnlocked, "Logro desbloqueado", "Una medalla retirada · Wars of Liberty")]
    public void OneThatCannotBeToldStaysWhole(NotificationKind kind, string title, string body) => In(En, () =>
    {
        var config = new LauncherConfig { Notifications = new() { new NotificationItem { Kind = kind, Title = title, Body = body } } };
        Assert.Equal(new[] { title, body }, WordsOf(Bell(config).Items[0]));
    });

    [Fact]
    public void AnAnnouncementWrittenInOneLanguageIsNeverTranslated() => In(Es, () =>
    {
        var config = new LauncherConfig();
        var bell = Bell(config);
        bell.RaiseAnnouncement("v120", "v1.2.0 is out", "Medals and friends.", "https://example.org");
        Strings.SetLanguage(En);
        Assert.Equal(new[] { "v1.2.0 is out", "Medals and friends." }, WordsOf(bell.Items[0]));
        Assert.Null(bell.Items[0].TitleText);
        Assert.DoesNotContain("titleText", JsonSerializer.Serialize(config));
    });

    /// <summary>Written in both, it is read in the launcher's, also after a restart; and the launcher of
    /// before, which does not know of two, shows the words saved with it.</summary>
    [Fact]
    public void AnAnnouncementWrittenInBothFollowsTheLanguage() => In(Es, () =>
    {
        var config = new LauncherConfig();
        Bell(config).RaiseAnnouncement("v120i", NoticeText.InEach("Out", "Ya está"), NoticeText.InEach("Medals.", "Medallas."), "");
        var saved = JsonSerializer.Serialize(config);
        var item = Bell(JsonSerializer.Deserialize<LauncherConfig>(saved)!).Items[0];
        Assert.Equal(new[] { "Ya está", "Medallas." }, WordsOf(item));
        Strings.SetLanguage(En);
        Assert.Equal(new[] { "Out", "Medals." }, WordsOf(item));

        var raw = JsonDocument.Parse(saved).RootElement.GetProperty("notifications")[0];
        Assert.Equal("Ya está", raw.GetProperty("title").GetString());
        var unknown = JsonSerializer.Deserialize<NotificationItem>(raw.GetRawText().Replace("\"each\"", "\"of-the-future\""))!;
        Assert.Equal(new[] { "Ya está", "Medallas." }, WordsOf(unknown));

        Assert.True(NoticeText.InEach("Only English", " ").IsPlain);
        Assert.Equal("In a third language", new NoticeText { Each = new() { ["en"] = "In a third language" } }.SayIn("pt"));
    });

    /// <summary>A launcher of before reads "title" and "body"; one of after may not know the key.</summary>
    [Fact]
    public void TheWordsGoInTheFileTooForTheLauncherThatOnlyReadsThose() => In(Es, () =>
    {
        var config = new LauncherConfig();
        Every[0].Raise(Bell(config));
        var item = JsonDocument.Parse(JsonSerializer.Serialize(config)).RootElement.GetProperty("notifications")[0];
        Assert.Equal(Said(0, Es)[0], item.GetProperty("title").GetString());
        Assert.Equal(Said(0, Es)[1], item.GetProperty("body").GetString());

        var newer = new NotificationItem { Title = "Algo nuevo", Body = "Con más datos.", TitleText = NoticeText.Of("NotifOfTheFuture"), BodyText = NoticeText.Of("NotifUpdateAvailableBody", "only one") };
        Assert.Equal(new[] { "Algo nuevo", "Con más datos." }, WordsOf(newer));
        Assert.Equal("Algo nuevo", JsonDocument.Parse(JsonSerializer.Serialize(newer)).RootElement.GetProperty("title").GetString());
    });

    /// <summary>The kinds the launcher raises are all in the list above, so a new one cannot be left out of
    /// the reader of saved notices without this saying so.</summary>
    [Fact]
    public void EveryKindIsTriedHere() => In(En, () =>
    {
        var bell = Bell(new LauncherConfig());
        foreach (var (_, raise, _, _) in Every) raise(bell);
        // RoomCreated and SeasonEnded are not raised any more, and an announcement is its author's.
        var missing = Enum.GetValues<NotificationKind>().Except(bell.Items.Select(i => i.Kind))
            .Except(new[] { NotificationKind.RoomCreated, NotificationKind.SeasonEnded, NotificationKind.Announcement, NotificationKind.UpdateAvailable });
        Assert.Empty(missing);
    });
}
