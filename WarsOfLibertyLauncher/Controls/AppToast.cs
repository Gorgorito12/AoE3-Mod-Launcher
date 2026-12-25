using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The floating notice: a small, NON-modal, auto-dismissing card that slides into the bottom-right
/// corner — of the window, or of the desktop through <see cref="DesktopToastWindow"/> — and stacks.
/// Distinct from the persistent bell and from <see cref="MpAlertOverlay"/> (modal, centred).
///
/// <para><b>ONE drawing for every notice (<see cref="ToastCard"/>, design 142,
/// docs/design/design_avisos_launcher).</b> A notice states a <see cref="ToastTone"/>, a
/// <see cref="ToastIcon"/> (never a character: Windows' symbol font paints it black) and, when it is
/// about somebody, the <see cref="ToastPerson"/>; the card derives everything else from them. The
/// sentence says who did what in the title, and the second line only what the title does not.</para>
///
/// <para>The countdown stands still while the pointer is on the card, while a reply is being written
/// and while something is being sent (<see cref="ToastCountdown"/>). All work is best-effort: a
/// notice must never take the app down.</para>
/// </summary>
public static class AppToast
{
    /// <summary>What kind of news it is: the tile, the corner glow, the important rim and the time
    /// bar all take this colour. Fixed colours of the design base, never a mod's.</summary>
    public enum ToastTone
    {
        /// <summary>Green: good news, something ready.</summary>
        Ok,
        /// <summary>Blue: information, an invitation.</summary>
        Info,
        /// <summary>Amber: a problem, something missing.</summary>
        Warn,
        /// <summary>Grey: something stopped, and that is all.</summary>
        Neutral,
        /// <summary>Gold: an achievement unlocked (design 121d), and nothing else.</summary>
        Gold,
    }

    /// <summary>The pictogram in the tile (or in a mod icon's badge): a stroke from Styles/Toasts.xaml.</summary>
    public enum ToastIcon { Swords, Check, Plus, Stop, Clock, Warn, Info, Offline, Up, Download }

    /// <summary>
    /// The class of a button. ONE coloured button per notice (<see cref="ButtonKinds"/>): blue when
    /// the notice asks you to act, green only for "Join", solid for everything else.
    /// </summary>
    public enum ToastButton { Solid, Action, Join, Gold }

    /// <summary>One action button on a notice.</summary>
    /// <param name="KeepOpen">
    /// Run the action and leave the card where it is. For an action that is not the card's
    /// answer — copying a list next to a Repair button: closing the card on Copy took the
    /// Repair button with it, and that was the one worth pressing next.
    /// </param>
    /// <param name="DoneLabel">What the button says after it has been pressed, so an action that
    /// happens off screen (the clipboard) still shows that it happened.</param>
    /// <param name="Settle">The press is answered on the card itself (a friend request): it waits
    /// for this, then the title says what happened and the buttons go. <paramref name="OnClick"/> does
    /// not run.</param>
    public sealed record ToastAction(
        string Label, ToastButton Kind, Action OnClick, bool KeepOpen = false, string? DoneLabel = null,
        Func<Task<ToastAnswer>>? Settle = null);

    /// <summary>What came of a <see cref="ToastAction.Settle"/>. Done: <paramref name="Title"/> replaces the
    /// title and the buttons go. Not done: <paramref name="Body"/> says why and they stay.</summary>
    public sealed record ToastAnswer(bool Done, string? Title = null, string? Body = null);

    /// <summary>Who the notice is about: their photo in the tile with their badge on it.</summary>
    /// <param name="Name">As it stands in the title. A long one is cut there, never the sentence.</param>
    /// <param name="Badge">The badge they wear, or null when it is not known: then none is drawn.</param>
    /// <param name="Friend">Marks the title with the two people of a friend.</param>
    /// <param name="Id">Their user id, which keeps the badge's drawing the same everywhere.</param>
    public sealed record ToastPerson(
        string Name, string? AvatarUrl = null, Services.Multiplayer.ShownBadge? Badge = null, bool Friend = false, string? Id = null);

    /// <summary>The notice can be answered in place: a "Reply" button that opens a field.</summary>
    /// <param name="Send">Sends the text. Null when it went; otherwise why it did not, which the card
    /// shows under the field with the text still in it.</param>
    public sealed record ToastReply(Func<string, Task<string?>> Send);

    /// <summary>What to show.</summary>
    /// <param name="PreferDesktop">
    /// Put this card on the DESKTOP even when the user is looking at the launcher — for the notices
    /// that expire and carry a button worth pressing. It does not add a second surface, and it does
    /// not override the game-is-running suppression (see <see cref="Services.ToastRouting"/>).
    /// </param>
    /// <param name="Subtitle">An achievement's small gold line over the medal's name. Nothing else has one.</param>
    /// <param name="Cause">Why the card exists, which is what "Do not disturb" reads.</param>
    /// <param name="Crest">The team's shield instead of the pictogram (team invitations).</param>
    /// <param name="ModId">The notice is about this mod's room or this mod: its icon fills the tile and
    /// <paramref name="Icon"/> becomes the badge on it. A mod with no icon falls back to the pictogram.</param>
    /// <param name="Important">The rim and halo in the tone. ONLY the two "your rival is in" notices,
    /// which are what the player was waiting for.</param>
    /// <param name="Person">Who the notice is about; their photo takes the tile over the mod's icon.</param>
    /// <param name="OnOpen">A click on the card itself, for a notice that opens something its buttons do not.</param>
    /// <param name="Reply">Answer without leaving what one is doing (a private message).</param>
    /// <param name="Key">Notices with the same key share one card: a second message from somebody goes
    /// into the card that is already up instead of stacking another.</param>
    /// <param name="BodyLead">The beginning of <paramref name="Body"/> that is the news itself: drawn bold.</param>
    /// <param name="Named">A room's name as it stands in the title, cut there when it is long like a person's.</param>
    public sealed record ToastOptions(
        ToastTone Tone,
        ToastIcon Icon,
        string Title,
        string? Body,
        IReadOnlyList<ToastAction> Actions,
        int AutoDismissMs = 9000,
        bool PreferDesktop = false,
        string? Subtitle = null,
        Services.ToastCause Cause = Services.ToastCause.News,
        ToastCrest? Crest = null,
        string? ModId = null,
        bool Important = false,
        Medal.Look? Medal = null,
        ToastPerson? Person = null,
        Action? OnOpen = null,
        ToastReply? Reply = null,
        string? Key = null,
        string? BodyLead = null,
        string? Named = null);

    /// <summary>The team's shield (design 83l): its initials on the crest colour.</summary>
    /// <param name="Team">Its name as it stands in the title: a long one is cut there, like a person's.</param>
    /// <param name="Fill">Its colour in the tournament's bracket; without one, the crest's usual blue.</param>
    public sealed record ToastCrest(string Initials, string? Team = null, Brush? Fill = null);

    /// <summary>Max cards visible at once; the oldest is evicted past this.</summary>
    private const int MaxVisible = 4;

    /// <summary>The card's width and corner, on both surfaces (design 142b).</summary>
    internal const double CardWidth = 344;
    internal const double CardRadius = 11;
    internal const double TileSize = 38;
    internal const double TileRadius = 9;

    /// <summary>An achievement's coin: 28 across makes the medal 38 x 54 with its ribbon, the width of
    /// every other tile.</summary>
    internal const double MedalTileSize = 28;

    /// <summary>The <c>Tag</c> of the close button and of the time bar, for the tests.</summary>
    internal const string ToastCloseTag = "ToastClose";
    internal const string ToastBarTag = "ToastBar";

    /// <summary>
    /// The class each action is drawn in, in order: the FIRST coloured one keeps its colour and any
    /// other coloured one is drawn solid, so a notice can never wear two colours.
    /// </summary>
    internal static IReadOnlyList<ToastButton> ButtonKinds(IReadOnlyList<ToastAction> actions)
    {
        var coloured = false;
        var kinds = new List<ToastButton>(actions.Count);
        foreach (var a in actions)
        {
            if (a.Kind == ToastButton.Solid || coloured) kinds.Add(ToastButton.Solid);
            else { kinds.Add(a.Kind); coloured = true; }
        }
        return kinds;
    }

    /// <summary>The coloured button goes last: the primary sits at the right end of the row.</summary>
    internal static IReadOnlyList<(ToastAction Action, ToastButton Kind)> ButtonOrder(IReadOnlyList<ToastAction> actions)
    {
        var kinds = ButtonKinds(actions);
        return actions.Select((a, i) => (a, kinds[i]))
            .OrderBy(x => x.Item2 == ToastButton.Solid ? 0 : 1)
            .ToList();
    }

    internal static string ToneKey(ToastTone tone) => "ToastTone" + tone;

    internal static string IconKey(ToastIcon icon) => "ToastIcon" + icon;

    /// <summary>
    /// Build a card and add it to <paramref name="host"/> (newest on top). Slides and fades in,
    /// counts down <see cref="ToastOptions.AutoDismissMs"/> (paused under the pointer), and closes
    /// when an action runs or the ✕ is pressed. <paramref name="desktop"/>: the card stands on the
    /// desktop (<see cref="DesktopToastWindow"/>).
    /// </summary>
    public static void Show(Panel host, ToastOptions opts, bool desktop = false)
    {
        if (host == null || opts == null) return;
        try
        {
            if (opts.Key != null && Cards(host).FirstOrDefault(c => c.Key == opts.Key && !c.Closing) is { } standing)
            {
                standing.Update(opts);
                return;
            }
            MakeRoom(host);

            ToastCard? card = null;
            void Close()
            {
                if (card is not { Closing: false } closing) return;
                closing.Closing = true;
                closing.Countdown?.Stop();
                var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
                fade.Completed += (_, _) => { try { host.Children.Remove(closing.Shell); } catch { } };
                closing.Shell.BeginAnimation(UIElement.OpacityProperty, fade);
                closing.Shell.RenderTransform.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(28, TimeSpan.FromMilliseconds(160)));
            }

            card = new ToastCard(opts, Close, desktop);
            var shell = card.Shell;
            shell.Opacity = 0;
            shell.RenderTransform = new TranslateTransform(28, 0);
            host.Children.Insert(0, shell);
            shell.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)));
            shell.RenderTransform.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(0, TimeSpan.FromMilliseconds(220))
                { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });

            if (opts.AutoDismissMs > 0)
            {
                var countdown = new ToastCountdown(TimeSpan.FromMilliseconds(opts.AutoDismissMs), Close, card.Bar,
                    animate: !RankBadge.ReducedEffects && SystemParameters.ClientAreaAnimation);
                card.Countdown = countdown;
                shell.MouseEnter += (_, _) => countdown.Hold(ToastHold.Pointer);
                shell.MouseLeave += (_, _) => countdown.Release(ToastHold.Pointer);
                countdown.Start();
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"AppToast.Show failed: {ex.Message}");
        }
    }

    private static IEnumerable<ToastCard> Cards(Panel host)
        => host.Children.OfType<FrameworkElement>().Select(e => e.Tag).OfType<ToastCard>();

    /// <summary>Drops the oldest cards past the cap (the host stacks the newest at index 0), but never
    /// one the player is writing in: their words would go with it.</summary>
    internal static void MakeRoom(Panel host)
    {
        while (host.Children.Count >= MaxVisible)
        {
            var oldest = Cards(host).LastOrDefault(c => !c.Busy);
            if (oldest == null) return;
            oldest.Closing = true;
            oldest.Countdown?.Stop();
            host.Children.Remove(oldest.Shell);
        }
    }

    /// <summary>The card alone, neither placed nor counting down.</summary>
    internal static Grid Build(ToastOptions opts, Action close, bool desktop = false)
        => new ToastCard(opts, close, desktop).Shell;

    /// <summary>A pictogram from its 20 x 20 stroke, drawn at <paramref name="size"/> with a stroke of
    /// <paramref name="stroke"/> at that size: the geometry is scaled, the pen is not.</summary>
    internal static Path Pictogram(ToastIcon icon, double size, double stroke, Brush ink)
    {
        var geometry = ((Geometry)Application.Current.FindResource(IconKey(icon))).Clone();
        geometry.Transform = new ScaleTransform(size / 20, size / 20);
        geometry.Freeze();
        return new Path
        {
            Data = geometry,
            Width = size,
            Height = size,
            Stroke = ink,
            StrokeThickness = stroke,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Tag = icon,
        };
    }
}

/// <summary>Why a notice's countdown stands still. It runs again when every reason is gone.</summary>
[Flags]
internal enum ToastHold { None = 0, Pointer = 1, Writing = 2, Sending = 4 }

/// <summary>
/// A notice's countdown: the close timer and the time bar, paused together while anything holds them
/// (<see cref="ToastHold"/>) and resumed where they were afterwards. With reduced effects the bar stays full and
/// only the timer runs. The bar's clock is STOPPED through its controller when the notice closes —
/// detaching alone would leave it ticking (see the animation-clock rule in .claude/rules/ui-layout.md).
/// </summary>
internal sealed class ToastCountdown
{
    private readonly TimeSpan _total;
    private readonly Action _expired;
    private readonly Border? _bar;
    private readonly bool _animate;
    private readonly Func<DateTime> _now;
    private readonly DispatcherTimer _timer = new();
    private AnimationClock? _clock;
    private TimeSpan _remaining;
    private DateTime _resumedAt;
    private bool _running;
    private bool _stopped;
    private ToastHold _holds;

    internal ToastCountdown(TimeSpan total, Action expired, Border? bar, bool animate, Func<DateTime>? now = null)
    {
        _total = total;
        _remaining = total;
        _expired = expired;
        _bar = bar;
        _animate = animate && bar != null;
        _now = now ?? (() => DateTime.UtcNow);
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (_stopped) return;
            Stop();
            _expired();
        };
    }

    /// <summary>What is left of the countdown now.</summary>
    internal TimeSpan Remaining => _running ? Max0(_remaining - (_now() - _resumedAt)) : _remaining;

    internal bool IsRunning => _running;

    internal void Start()
    {
        if (_animate && _bar?.RenderTransform is ScaleTransform scale)
        {
            var anim = new DoubleAnimation(1, 0, _total) { FillBehavior = FillBehavior.HoldEnd };
            Timeline.SetDesiredFrameRate(anim, RankBadge.FrameRate);
            _clock = anim.CreateClock();
            scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, _clock);
        }
        Resume();
    }

    internal void Hold(ToastHold why)
    {
        _holds |= why;
        Pause();
    }

    internal void Release(ToastHold why)
    {
        _holds &= ~why;
        if (_holds == ToastHold.None) Resume();
    }

    /// <summary>From the top again: the card has something new to say.</summary>
    internal void Restart() => SetRemaining(_total);

    /// <summary>Leaves time to read what the card just changed to.</summary>
    internal void AtLeast(TimeSpan time)
    {
        if (Remaining < time) SetRemaining(time < _total ? time : _total);
    }

    private void SetRemaining(TimeSpan time)
    {
        if (_stopped) return;
        var held = !_running;
        Pause();
        _remaining = time;
        _clock?.Controller?.Seek(_total - time, TimeSeekOrigin.BeginTime);
        if (!held) Resume();
    }

    internal void Pause()
    {
        if (!_running || _stopped) return;
        _remaining = Remaining;
        _running = false;
        _timer.Stop();
        _clock?.Controller?.Pause();
    }

    internal void Resume()
    {
        if (_running || _stopped) return;
        _running = true;
        _resumedAt = _now();
        _timer.Interval = _remaining <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : _remaining;
        _timer.Start();
        _clock?.Controller?.Resume();
    }

    internal void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        _running = false;
        _timer.Stop();
        _clock?.Controller?.Stop();
        _clock = null;
    }

    private static TimeSpan Max0(TimeSpan t) => t < TimeSpan.Zero ? TimeSpan.Zero : t;
}
