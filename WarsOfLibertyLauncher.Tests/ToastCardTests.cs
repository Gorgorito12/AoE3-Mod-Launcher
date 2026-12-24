using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// What a notice does (designs 142 and 141k): where its buttons go, what it cuts when nothing fits, the
/// reply written on it, and when it may close.
/// </summary>
[Collection("wpf-and-language")]
public class ToastCardTests
{
    private static readonly AppToast.ToastPerson Kaiser = new("Kaiser");

    private static AppToast.ToastAction Act(string label, Action? press = null) => new(label, AppToast.ToastButton.Solid, press ?? (() => { }));

    private static AppToast.ToastOptions Notice(string title, string? body, params AppToast.ToastAction[] actions)
        => new(AppToast.ToastTone.Info, AppToast.ToastIcon.Info, title, body, actions);

    private static AppToast.ToastOptions Letter(Func<string, Task<string?>> send, string body = "¿Otra?")
        => Notice("Kaiser te escribió", body) with { Person = Kaiser, Reply = new AppToast.ToastReply(send), Key = "dm-kaiser" };

    private static void Run(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(body);
        Assert.Null(error);
    }

    private static ToastCard Card(AppToast.ToastOptions opts, Action? close = null)
    {
        var card = (ToastCard)AppToast.Build(opts, close ?? (() => { })).Tag;
        Lay(card);
        return card;
    }

    private static void Lay(ToastCard card)
    {
        card.Shell.Measure(new Size(AppToast.CardWidth, double.PositiveInfinity));
        card.Shell.Arrange(new Rect(card.Shell.DesiredSize));
        card.Shell.UpdateLayout();
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in Walk(child)) yield return d;
    }

    private static List<string> Texts(ToastCard card)
        => Walk(card.Shell).OfType<TextBlock>().Where(t => t.Visibility == Visibility.Visible).Select(t => t.Text).ToList();

    private static List<Button> Buttons(ToastCard card)
        => Walk(card.Row).OfType<Button>().Where(b => !Equals(b.Tag, AppToast.ToastCloseTag)).ToList();

    private static T ById<T>(ToastCard card, string id) where T : DependencyObject
        => Walk(card.Shell).OfType<T>().Single(e => AutomationProperties.GetAutomationId(e) == id);

    private static void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    // ------------------------------------------------------------------- the row

    [Fact]
    public void TheCardIsAsTallAsTheDesignDrawsIt() => Run(() =>
    {
        double Tall(AppToast.ToastOptions opts) => Card(opts).Shell.ActualHeight;
        const string two = "No verá invitaciones hasta que termine. Invítalo después.";
        Assert.InRange(Tall(Notice("Título", "Una línea")), 60, 62);
        Assert.InRange(Tall(Notice("Título", "Una línea", Act("Ver"))), 60, 62);
        Assert.InRange(Tall(Notice("Título", two)), 75, 77);
        Assert.InRange(Tall(Notice("Título", null, Act("Rechazar"), Act("Aceptar"))), 93, 95);
        Assert.InRange(Tall(Notice("Título", two, Act("Rechazar"), Act("Aceptar"))), 108, 110);
    });

    [Fact]
    public void OneButtonStandsBesideTheTextAndTwoGoUnderIt() => Run(() =>
    {
        var one = Card(Notice("Kaiser abrió una sala", "WoL 1v1", Act("Unirse"))).Row;
        Assert.False(one.ActionsUnder);
        var two = Card(Notice("Kaiser te invita", "WoL 1v1", Act("Silenciar"), Act("Unirse"))).Row;
        Assert.True(two.ActionsUnder);
    });

    [Fact]
    public void THE_ONE_THAT_MATTERS_TheButtonGoesDownRatherThanCutTheWords() => Run(() =>
    {
        // Beside the button this title does not fit; under it, it does.
        var title = Card(Notice("Rioplatense quiere ser tu amigo", "Aceptó.", Act("Responder")));
        Assert.True(title.Row.ActionsUnder);
        Assert.Contains("Rioplatense quiere ser tu amigo", Texts(title));
        // The same with a body that would need a third line.
        var body = Notice("Título", "El juego sigue abierto y el resultado se envía cuando termine la partida.", Act("Responder"));
        Assert.True(Card(body).Row.ActionsUnder);
        // Somebody's long message is cut either way: the button stays where it is.
        Assert.False(Card(body with { Body = string.Concat(Enumerable.Repeat("palabras y más palabras ", 12)) }).Row.ActionsUnder);
    });

    [Fact]
    public void THE_ONE_THAT_MATTERS_ALongNameIsCutAndTheSentenceIsNot()
    {
        static double Wide(string s) => s.Length;
        const string name = "Rioplatense_de_la_Frontera";
        var title = name + " te invita a su sala";
        Assert.Equal(title, ToastTitle.Fit(title, name, 60, Wide));
        var cut = ToastTitle.Fit(title, name, 32, Wide);
        Assert.Equal("Rioplatense… te invita a su sala", cut);
        Assert.True(cut.Length <= 32);
        // With no name, or no room even without it, the title stays whole and the ellipsis falls at the end.
        Assert.Equal(title, ToastTitle.Fit(title, null, 32, Wide));
        Assert.Equal(title, ToastTitle.Fit(title, name, 10, Wide));
        // Never half of a character that takes two.
        Assert.Equal("Invitación a 😀… lista", ToastTitle.Fit("Invitación a 😀😀😀 lista", "😀😀😀", 23, Wide));
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_TheSecondLineOfABodyIsDrawn() => Run(() =>
    {
        // Rounded half a pixel short, two lines no longer fitted in their own height and the text
        // ended in "…" after the first, with room for the second under it.
        foreach (var words in new[] { "¿Una más? Esta vez elijo yo el mapa.", "Suele ser por archivos que faltan en el juego." })
        {
            var card = Card(Notice("Malinche te escribió", words, Act("Responder")) with { Person = new("Malinche") });
            var body = card.Row.Children.OfType<TextBlock>().Single();
            Assert.Equal(2, ToastText.Lines(body, body.ActualWidth));
            Assert.True(body.ActualHeight >= 2 * body.LineHeight, $"{body.ActualHeight} for two lines of {body.LineHeight}");
        }
    });

    [Fact]
    public void AClickOnTheCardOpensWhatItIsAboutAndClosesIt() => Run(() =>
    {
        int opened = 0, closed = 0;
        var card = Card(Notice("Tercios te invita", "Quieren que te unas.") with { OnOpen = () => opened++ }, () => closed++);
        ((Border)card.Shell.Children[1]).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonUpEvent,
        });
        Assert.Equal((1, 1), (opened, closed));
    });

    // ------------------------------------------------------------------- the reply

    [Fact]
    public void THE_ONE_THAT_MATTERS_AReplyIsSentFromTheCardWhichSaysSo() => Run(() =>
    {
        var sent = new List<string>();
        var closed = 0;
        var card = Card(Letter(text => { sent.Add(text); return Task.FromResult<string?>(null); }), () => closed++);
        Assert.Equal(new[] { Strings.Get("ToastDoReply") }, Buttons(card).Select(b => (string)b.Content));
        Press(Buttons(card)[0]);
        Assert.True(card.Busy);
        var entry = ById<TextBox>(card, "ToastReplyText");
        var send = ById<Button>(card, "ToastReplySend");
        Assert.False(send.IsEnabled);
        entry.Text = "   ";
        Assert.False(send.IsEnabled);
        Press(send);
        Assert.Empty(sent);   // nothing written, nothing sent

        entry.Text = " Dale, en cinco ";
        Assert.True(send.IsEnabled);
        Press(send);
        Assert.Equal(new[] { "Dale, en cinco" }, sent);
        Assert.False(card.Busy);
        Assert.Contains(Strings.Format("DmYouSaid", "Dale, en cinco"), Texts(card));
        Assert.Contains(Strings.Get("ToastSent"), Texts(card));
        Assert.Empty(Walk(card.Shell).OfType<TextBox>());
        Assert.Equal(0, closed);   // it stays long enough to be read
    });

    [Fact]
    public void THE_ONE_THAT_MATTERS_AReplyThatDoesNotGoKeepsItsWordsAndSaysWhy() => Run(() =>
    {
        foreach (var throws in new[] { false, true })
        {
            var tries = 0;
            var card = Card(Letter(_ =>
            {
                tries++;
                return throws ? throw new InvalidOperationException("no server") : Task.FromResult<string?>("Está bloqueado.");
            }));
            Press(Buttons(card)[0]);
            var entry = ById<TextBox>(card, "ToastReplyText");
            entry.Text = "Hola";
            Press(ById<Button>(card, "ToastReplySend"));
            Assert.Equal("Hola", ById<TextBox>(card, "ToastReplyText").Text);
            Assert.False(entry.IsReadOnly);
            Assert.True(card.Busy);
            var why = throws ? Strings.Get("DmErrFailed") : "Está bloqueado.";
            Assert.Contains(why, Texts(card));
            entry.Text = "Hola de nuevo";
            Assert.DoesNotContain(why, Texts(card));
            Press(ById<Button>(card, "ToastReplySend"));
            Assert.Equal(2, tries);
        }
    });

    [Fact]
    public void EscapeClosesTheFieldAndTheButtonComesBack() => Run(() =>
    {
        var card = Card(Letter(_ => Task.FromResult<string?>(null)));
        Press(Buttons(card)[0]);
        var entry = ById<TextBox>(card, "ToastReplyText");
        entry.Text = "a medias";
        using var source = new HwndSource(new HwndSourceParameters("toast"));
        entry.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Assert.False(card.Busy);
        Assert.Empty(Walk(card.Shell).OfType<TextBox>());
        Assert.Equal(Strings.Get("ToastDoReply"), Assert.Single(Buttons(card)).Content);
    });

    // ------------------------------------------------------------------- an answer on the card

    [Fact]
    public void AFriendRequestIsAnsweredOnTheCard() => Run(() =>
    {
        AppToast.ToastAction Settles(AppToast.ToastAnswer answer) => Act("Aceptar") with { Settle = () => Task.FromResult(answer) };
        var closed = 0;
        var done = Card(Notice("Cuzco quiere ser tu amigo", null, Settles(new(true, "Cuzco ya es tu amigo"))), () => closed++);
        Press(Buttons(done)[0]);
        Assert.Contains("Cuzco ya es tu amigo", Texts(done));
        Assert.Empty(Buttons(done));

        var refused = Card(Notice("Cuzco quiere ser tu amigo", null, Settles(new(false, Body: "Prueba de nuevo."))), () => closed++);
        Press(Buttons(refused)[0]);
        Assert.Contains("Cuzco quiere ser tu amigo", Texts(refused));
        Assert.Contains("Prueba de nuevo.", Texts(refused));
        Assert.True(Assert.Single(Buttons(refused)).IsEnabled);   // it can be pressed again
        Assert.Equal(0, closed);
    });

    // ------------------------------------------------------------------- the stack

    private static List<ToastCard> Cards(Panel host) => host.Children.OfType<FrameworkElement>().Select(e => (ToastCard)e.Tag).ToList();

    [Fact]
    public void THE_ONE_THAT_MATTERS_TheCardBeingWrittenInIsNeverPushedOut() => Run(() =>
    {
        var host = new StackPanel();
        AppToast.Show(host, Letter(_ => Task.FromResult<string?>(null)));
        var letter = Assert.Single(Cards(host));
        Press(Buttons(letter)[0]);
        ById<TextBox>(letter, "ToastReplyText").Text = "a medias";
        for (var i = 0; i < 6; i++) AppToast.Show(host, Notice("Aviso " + i, null));
        Assert.Equal(4, host.Children.Count);
        Assert.Contains(letter, Cards(host));
        Assert.Equal("a medias", ById<TextBox>(letter, "ToastReplyText").Text);
        // The others go oldest first.
        Assert.Contains("Aviso 5", Texts(Cards(host)[0]));
        Assert.Contains("Aviso 3", Texts(Cards(host)[2]));
    });

    [Fact]
    public void ASecondMessageGoesIntoTheSameCard() => Run(() =>
    {
        var host = new StackPanel();
        AppToast.Show(host, Letter(_ => Task.FromResult<string?>(null), "¿Otra?"));
        Press(Buttons(Cards(host)[0])[0]);
        ById<TextBox>(Cards(host)[0], "ToastReplyText").Text = "a medias";
        AppToast.Show(host, Letter(_ => Task.FromResult<string?>(null), "Yo elijo el mapa"));
        var card = Assert.Single(Cards(host));
        Assert.Contains("Yo elijo el mapa", Texts(card));
        Assert.DoesNotContain("¿Otra?", Texts(card));
        Assert.Equal("a medias", ById<TextBox>(card, "ToastReplyText").Text);
        // Somebody else's is another card.
        AppToast.Show(host, Letter(_ => Task.FromResult<string?>(null)) with { Key = "dm-malinche" });
        Assert.Equal(2, host.Children.Count);
    });

    [Fact]
    public void THE_ONE_THAT_MATTERS_TheCountdownWaitsForEveryReasonToEnd() => Run(() =>
    {
        var now = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
        var countdown = new ToastCountdown(TimeSpan.FromSeconds(9), () => { }, bar: null, animate: false, () => now);
        countdown.Start();
        now = now.AddSeconds(4);
        countdown.Hold(ToastHold.Pointer);
        countdown.Hold(ToastHold.Writing);
        countdown.Release(ToastHold.Pointer);   // the pointer left; the player is still writing
        now = now.AddMinutes(3);
        Assert.False(countdown.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(5), countdown.Remaining);
        countdown.Hold(ToastHold.Sending);
        countdown.Release(ToastHold.Writing);
        Assert.False(countdown.IsRunning);
        countdown.Release(ToastHold.Sending);
        Assert.True(countdown.IsRunning);

        now = now.AddSeconds(4);
        countdown.AtLeast(TimeSpan.FromSeconds(4));
        Assert.Equal(TimeSpan.FromSeconds(4), countdown.Remaining);
        countdown.AtLeast(TimeSpan.FromSeconds(2));   // never shortens
        Assert.Equal(TimeSpan.FromSeconds(4), countdown.Remaining);
        countdown.Restart();
        Assert.Equal(TimeSpan.FromSeconds(9), countdown.Remaining);
        countdown.Stop();
    });

    // ------------------------------------------------------------------- what is said when

    /// <summary>The icon was chosen by comparing the TEXT of the notice, so it broke with every rewording.</summary>
    [Fact]
    public void ASearchThatEndedSaysWhyAndWearsTheClockOnlyWhenTimeRanOut()
    {
        foreach (var why in Enum.GetValues<MultiplayerTab.SearchStop>())
        {
            var toast = MultiplayerTab.SearchStoppedToast(why, preferDesktop: false);
            var late = why is MultiplayerTab.SearchStop.NobodyFound or MultiplayerTab.SearchStop.NobodyJoined;
            Assert.Equal(late ? AppToast.ToastIcon.Clock : AppToast.ToastIcon.Stop, toast.Icon);
            Assert.Equal(why == MultiplayerTab.SearchStop.Pressed, toast.Body == null);
        }
    }

    /// <summary>"You can't look for a rival" was said of a challenge too, whose search went on.</summary>
    [Fact]
    public void ARefusedChallengeIsNotARefusedSearch()
    {
        foreach (var code in new[] { "mod_mismatch", "not_searching", "busy" }) Assert.True(MultiplayerTab.IsChallengeRefusal(code));
        foreach (var code in new[] { "penalty", "in_room", "in_game", "mod_not_ranked", "rate_limited", "" }) Assert.False(MultiplayerTab.IsChallengeRefusal(code));
    }

    [Fact]
    public void TheResultSaysWhatItWasWorthAndAgainstWhom()
    {
        static MatchOutcomeView Match(MatchVerdict verdict, double? after, string? rival = "Kaiser")
            => new(verdict, "wol", "Florida", 1500, 2, 1500, after, rival, 1500, 1, 0, 60);
        var before = Strings.Language;
        Strings.SetLanguage("es");
        try
        {
            var won = MultiplayerTab.ResultToast(Match(MatchVerdict.Win, 1519));
            Assert.Equal("Victoria · +19 ELO", won.Title);
            Assert.Equal("Resultado de la partida contra Kaiser", won.Body);
            Assert.Equal("Derrota · \u221220 ELO", MultiplayerTab.ResultToast(Match(MatchVerdict.Loss, 1480)).Title);
            // Not rated: no number, rather than a zero.
            Assert.Equal("Victoria", MultiplayerTab.ResultToast(Match(MatchVerdict.Win, null)).Title);
            var open = MultiplayerTab.ResultToast(Match(MatchVerdict.NoResult, null));
            Assert.Equal("Resultado pendiente", open.Title);
            Assert.Equal(AppToast.ToastTone.Info, open.Tone);
        }
        finally { Strings.SetLanguage(before); }
    }

    [Fact]
    public void AVerifySaysWhereTheFilesAre()
    {
        var isolated = new ModProfile { Id = "wol", DisplayName = "Wars of Liberty", InstallType = ModInstallType.IsolatedFolder };
        static string Of(ModProfile mod, params IntegrityKind[] kinds)
            => MainWindow.IntegrityCardText(new IntegrityReport(kinds.Select((k, i) => new IntegrityFinding(k, "f" + i)).ToArray(), true, 9), mod);
        Assert.Equal(Strings.Format("ToastVerifyMod", "Wars of Liberty"), Of(isolated, IntegrityKind.Missing, IntegrityKind.Engine));
        Assert.Equal(Strings.Format("ToastVerifyEngineIsolated", "Wars of Liberty"), Of(isolated, IntegrityKind.Engine));
        Assert.Equal(Strings.Get("ToastVerifyLeftover"), Of(isolated, IntegrityKind.Leftover));
        Assert.Equal(Strings.Get("ToastVerifyBlocked"), Of(isolated, IntegrityKind.Blocked, IntegrityKind.Damaged));
        Assert.Equal(Strings.Get("ToastVerifyInUse"), Of(isolated, IntegrityKind.Unreadable));
        var inPlace = Enum.GetValues<ModInstallType>().First(t => t != ModInstallType.IsolatedFolder);
        Assert.Equal(Strings.Get("ToastVerifyEngineInPlace"), Of(new ModProfile { Id = "im", DisplayName = "IM", InstallType = inPlace }, IntegrityKind.Engine));
    }
}
