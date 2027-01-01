using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher;

/// <summary>The bell makes itself noticed (design 171d): it shakes until its panel is opened, and a
/// bubble says what came. <see cref="BellReminder"/> decides; this paints it.</summary>
public partial class MainWindow
{
    private readonly BellReminder _bellReminder = new();
    private readonly Stopwatch _bellClock = Stopwatch.StartNew();
    private DispatcherTimer? _bellTimer;

    /// <summary>Nothing moves: chosen in Settings, measured to be slow, or asked of Windows.</summary>
    private static bool NothingMoves => RankBadge.ReducedEffects || !SystemParameters.ClientAreaAnimation;

    private void InitializeBell()
    {
        _bellTimer = new DispatcherTimer();
        _bellTimer.Tick += (_, _) => RefreshBell();
        Activated += (_, _) => RefreshBell();
        Deactivated += (_, _) => RefreshBell();
        StateChanged += (_, _) => RefreshBell();
        IsVisibleChanged += (_, _) => RefreshBell();
        NotificationBellButton.MouseEnter += (_, _) => RefreshBell();
        NotificationBellButton.MouseLeave += (_, _) => RefreshBell();
        RankBadge.ReducedEffectsChanged += RefreshNotificationBadge;
        Closed += (_, _) =>
        {
            RankBadge.ReducedEffectsChanged -= RefreshNotificationBadge;
            _bellTimer.Stop();
            NotificationBubble.Hide();
        };
        NotificationBubble.ShownChanged += (_, _) =>
        {
            // As the panel: it follows the bell only while it is out.
            LayoutUpdated -= PlaceBellBubble;
            if (NotificationBubble.IsShown) LayoutUpdated += PlaceBellBubble;
            PlaceBellBubble(null, EventArgs.Empty);
        };
    }

    private BellFacts BellFactsNow()
    {
        var items = _bellPreview ?? (IEnumerable<NotificationItem>)_notifications.Items;
        return new(NotificationView.BellItems(items).Where(i => !i.Read).ToList(),
            PanelOpen: NotificationHost.Visibility == Visibility.Visible,
            MouseOver: NotificationBellButton.IsMouseOver,
            Looking: IsVisible && WindowState != WindowState.Minimized && (IsActive || HarnessHandsOff.On),
            Playing: _isGameRunning || MultiplayerView?.IsGameRunning == true,
            DoNotDisturb: _config.DoNotDisturb,
            ReducedEffects: NothingMoves);
    }

    private void RefreshBell() => Move(_bellReminder.Update(_bellClock.Elapsed, BellFactsNow()));

    private void BellHears(NotificationItem item) => Move(_bellReminder.Arrived(_bellClock.Elapsed, item, BellFactsNow()));

    private void Move(BellMove move)
    {
        if (_bellTimer == null) return;
        _bellTimer.Stop();
        if (_bellReminder.Next is { } next)
        {
            _bellTimer.Interval = next;
            _bellTimer.Start();
        }
        if (move.Shake) ShakeBell();
        if (move.Bubble.Count == 1) TellOne(move.Bubble[0]);
        else if (move.Bubble.Count > 1)
            NotificationBubble.Say(Strings.Format("NotifBubbleSeveral", move.Bubble.Count),
                Strings.Get(move.WhilePlaying ? "NotifBubbleWhilePlaying" : "NotifBubbleWhileAway"),
                TryLoadTileImage("pack://application:,,,/AppIcon.png"), !NothingMoves, () => SetNotificationPanelOpen(true));
    }

    private void TellOne(NotificationItem item) => NotificationBubble.Say(item.Title, item.Body,
        NotificationPanelView.IconFor?.Invoke(item) ?? TryLoadTileImage("pack://application:,,,/AppIcon.png"),
        !NothingMoves, () => { if (_bellPreview == null) OpenNotification(item); });

    private void PlaceBellBubble(object? sender, EventArgs e)
    {
        if (!NotificationBubble.IsShown || !NotificationBellButton.IsVisible) return;
        var width = NotificationBubbleHost.ActualWidth;
        if (width <= 0) return;
        try
        {
            // Without the shake's own two pixels, or the bubble would shake too.
            var left = NotificationBellButton.TransformToVisual(NotificationBubbleHost).Transform(new Point(0, 0)).X - NotificationBellShift.X;
            NotificationBubble.Place(width, left, left + NotificationBellButton.ActualWidth);
        }
        catch (InvalidOperationException)
        {
            // Not in one tree yet: the next layout pass asks again.
        }
    }

    /// <summary>The drawing swings, the whole button trembles and the number jumps. Drawing transforms: none
    /// of the three moves a neighbour. The Friends tile keeps <see cref="ShakeTile"/>.</summary>
    private void ShakeBell()
    {
        static DoubleAnimationUsingKeyFrames Keys(double ms, bool eased, params (double At, double Value)[] keys)
        {
            var frames = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(ms), FillBehavior = FillBehavior.Stop };
            foreach (var (at, value) in keys)
            {
                var time = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(at));
                frames.KeyFrames.Add(eased
                    ? new EasingDoubleKeyFrame(value, time, new SineEase { EasingMode = EasingMode.EaseInOut })
                    : new LinearDoubleKeyFrame(value, time));
            }
            return frames;
        }

        NotificationBellRotate.BeginAnimation(RotateTransform.AngleProperty,
            Keys(1000, true, (0, 0), (80, -26), (200, 24), (330, -20), (460, 16), (600, -10), (760, 5), (1000, 0)));
        NotificationBellShift.BeginAnimation(TranslateTransform.XProperty,
            Keys(620, false, (0, 0), (62, -2), (124, 2), (186, -2), (248, 2), (310, -2), (372, 2), (446.4, -1), (520.8, 1), (620, 0)));
        var jump = Keys(700, true, (0, 1), (210, 1.28), (420, .95), (700, 1));
        NotificationCountScale.BeginAnimation(ScaleTransform.ScaleXProperty, jump);
        NotificationCountScale.BeginAnimation(ScaleTransform.ScaleYProperty, jump);
    }

    /// <summary>
    /// <c>--preview-dialog=bellnews:one|medal|several|away|quiet</c>: a sample notice reaches the bell, with
    /// nothing written to the history. "quiet" is the full blue of reduced effects, with its bubble.
    /// </summary>
    private void PreviewBellNews(string variant)
    {
        NotificationItem Sample(NotificationKind kind, string mod, NoticeText title, NoticeText body)
        {
            var item = new NotificationItem { Kind = kind, ModId = mod, IsPreview = true };
            item.Write(title, body);
            return item;
        }

        var update = Sample(NotificationKind.UpdateAvailable, "wol",
            NoticeText.Of("NotifUpdateAvailableTitle"), NoticeText.Of("NotifUpdateAvailableBody", "Wars of Liberty", "1.2.0g"));
        var mod = Sample(NotificationKind.NewMod, "hundred-days",
            NoticeText.Of("NotifNewModTitle"), NoticeText.Of("NotifNewModBody", "Hundred Days"));
        var medal = Sample(NotificationKind.AchievementUnlocked, "wol", NoticeText.Of("NotifAchievementTitle"), "");
        if (variant == "quiet") RankBadge.SetUserReducedEffects(true);

        var several = variant is "several" or "away";
        _bellPreview = several ? new() { mod, update } : new() { variant == "medal" ? medal : update };
        RefreshNotificationBadge();
        if (several) foreach (var item in _bellPreview)
            _bellReminder.Arrived(_bellClock.Elapsed, item, BellFactsNow() with { Looking = false, Playing = variant == "several" });
        else BellHears(_bellPreview[0]);
        RefreshBell();
    }
}
