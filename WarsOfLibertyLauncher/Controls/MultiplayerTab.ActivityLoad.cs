using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>The community's activity while it is not there yet (design 164): what was saved the last time,
/// the grey rows, and the notice of a failure with its countdown.</summary>
public partial class MultiplayerTab
{
    /// <summary>Failures in a row since the last answer, and when the next request goes.</summary>
    private int _activityFailures;
    private DateTime _activityRetryUtc = DateTime.MinValue;

    /// <summary>The player pressed "Try now" and the answer has not come.</summary>
    private bool _activityTrying;

    private bool _activityRestored;
    private DispatcherTimer? _activityRetryTimer;

    /// <summary>What a failure says matters only with nothing to show: what is on screen stays.</summary>
    private int ActivityErrorShown => _communityStats != null ? 0 : _activityTrying ? -1 : (int)_activityError;

    /// <summary>Draws what was saved the last time, once, before the first answer of this run.</summary>
    private async Task RestoreActivityAsync()
    {
        if (_activityRestored || _communityStats != null) return;
        _activityRestored = true;
        var saved = await Task.Run(ActivityStore.Load);
        // Signed out, or a preview began, while it was read.
        if (_demoStats || _demoRooms || _session?.CurrentUser == null || _communityStats != null) return;
        if (saved != null) DiagnosticLog.Write("Community stats: drawn from the last answer saved, until the new one comes.");
        // With nothing saved too: the grey rows.
        PaintActivityIfChanged(saved);
        if (_activeSubtab == Subtab.Ranking && _rankingMode != RankingMode.Matches) RenderRankingIfChanged();
    }

    /// <summary>A request that failed: what is on screen stays, and the next one is set.</summary>
    private void ActivityFailed()
    {
        _activityFailures++;
        var wait = ActivityRetry.After(_activityFailures, _activityError == ActivityFailure.RateLimited);
        _activityRetryUtc = DateTime.UtcNow + wait;
        DiagnosticLog.Write($"Community stats: {_activityFailures} in a row, asking again in {wait.TotalSeconds:0} s.");
        PaintActivityIfChanged(_communityStats);
        if (_activeSubtab == Subtab.Ranking && _rankingMode != RankingMode.Matches) RenderRankingIfChanged();
        WatchActivityRetry();
    }

    private void ActivityAnswered()
    {
        _activityError = ActivityFailure.None;
        _activityFailures = 0;
        _activityRetryUtc = DateTime.MinValue;
        _activityRetryTimer?.Stop();
    }

    /// <summary>The countdown, and the request at its end. Nothing else asks: the minute's poll only runs on
    /// the Rooms page and with the launcher in front.</summary>
    private void WatchActivityRetry()
    {
        if (_activityRetryUtc == DateTime.MinValue || !IsVisible || IsHostWindowMinimized()) return;
        if (_activityRetryTimer == null)
        {
            _activityRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _activityRetryTimer.Tick += (_, _) =>
            {
                if (_activityRetryUtc == DateTime.MinValue || !IsVisible || IsHostWindowMinimized())
                {
                    _activityRetryTimer!.Stop();
                    return;
                }
                WriteActivityRetry();
                if (DateTime.UtcNow < _activityRetryUtc) return;
                var limited = _activityError == ActivityFailure.RateLimited;
                if (ActivityRetry.AsksUnseen(_activityFailures, limited) || ForegroundApp.IsThisLauncher()) _ = RefreshActivityStripAsync();
                else _activityRetryUtc = DateTime.UtcNow + ActivityRetry.After(_activityFailures, limited);
            };
        }
        _activityRetryTimer.Start();
    }

    private void WriteActivityRetry()
        => ActivityFailedWait.Text = Strings.Format("MpActivityRetryIn", ActivityRetry.SecondsLeft(DateTime.UtcNow, _activityRetryUtc));

    private void ActivityRetryNow_Click(object sender, RoutedEventArgs e)
    {
        if (_activityInFlight || _demoRooms) return;
        _activityTrying = true;
        _activityRetryUtc = DateTime.MinValue;
        PaintActivityIfChanged(_communityStats);
        _ = RefreshActivityStripAsync();
    }

    /// <summary>What the matches card says with no answer in hand: the grey rows while the first one comes, or
    /// that it could not be loaded.</summary>
    private bool FillRecentWaiting()
    {
        var failed = ActivityErrorShown > 0;
        ActivityRecentTitle.Text = Strings.Get("MpActivityRecentCommunityTitle");
        ActivityRecentSeeAll.Visibility = Visibility.Collapsed;
        ActivityRecentList.Children.Clear();
        if (failed)
        {
            ActivityFailedTitle.Text = Strings.Get("MpActivityLoadFailed");
            ActivityRetryButton.Content = Strings.Get("MpActivityRetryNow");
            WriteActivityRetry();
        }
        else
        {
            var move = new TranslateTransform();
            var light = GhostLight(move);
            foreach (var (name, detail) in new[] { (62, 48), (54, 52), (66, 44) })
                ActivityRecentList.Children.Add(BuildGhostMatch(name, detail, light));
            // On a row, so its clock goes away with the rows. Still with reduced effects.
            LoopingLight.Attach((FrameworkElement)ActivityRecentList.Children[0], onlyInFront: true,
                (move, TranslateTransform.XProperty, () => new DoubleAnimation(0, 2, TimeSpan.FromSeconds(1.4))));
        }
        ActivityFailedNotice.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        ActivityRecentCard.Visibility = Visibility.Visible;
        return true;
    }

    /// <summary>A grey match: the players and what was played, as wide as a share of the card.</summary>
    private static FrameworkElement BuildGhostMatch(int name, int detail, Brush light)
    {
        static Grid Bar(int share, double height, double radius, Brush fill, double above)
        {
            var line = new Grid { Height = height, Margin = new Thickness(0, above, 0, 0) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - share, GridUnitType.Star) });
            line.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = fill });
            return line;
        }
        var lines = new StackPanel();
        lines.Children.Add(Bar(name, 11, 5, light, 0));
        lines.Children.Add(Bar(detail, 8, 4, light, 7));
        return new Border { Child = lines, Tag = "GhostMatch", Padding = new Thickness(0, 8, 0, 8), BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Solid("#1282AFFF") };
    }

    /// <summary>The light that goes over the grey bars.</summary>
    private static Brush GhostLight(Transform move)
    {
        static Color Blue(byte alpha) => Color.FromArgb(alpha, 0x82, 0xAF, 0xFF);
        return new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(2, 0), SpreadMethod = GradientSpreadMethod.Repeat, RelativeTransform = move,
            GradientStops = { new GradientStop(Blue(0x1A), 0), new GradientStop(Blue(0x33), .5), new GradientStop(Blue(0x1A), 1) },
        };
    }
}
