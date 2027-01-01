using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models;

namespace WarsOfLibertyLauncher.Services;

/// <summary>What the bell's reminder looks at, gathered by the window each time.</summary>
/// <param name="Unread">The bell's own unread notices (<see cref="NotificationView.BellItems"/>).</param>
/// <param name="Looking">The window is active, visible and not minimised.</param>
/// <param name="Playing">A game is running, from the Library or from a room.</param>
public readonly record struct BellFacts(IReadOnlyList<NotificationItem> Unread, bool PanelOpen, bool MouseOver,
    bool Looking, bool Playing, bool DoNotDisturb, bool ReducedEffects);

/// <summary>What the window does now.</summary>
/// <param name="Shake">The bell shakes once.</param>
/// <param name="Bubble">The notices to tell in the bubble: one is told, several are counted.</param>
/// <param name="WhilePlaying">They came during a game, and not only while the player was elsewhere.</param>
public readonly record struct BellMove(bool Shake, IReadOnlyList<NotificationItem> Bubble, bool WhilePlaying)
{
    public static readonly BellMove None = new(false, Array.Empty<NotificationItem>(), false);
}

/// <summary>
/// When the bell insists (design 171d): on a notice's arrival, then every 20 seconds, and every minute
/// once two have gone by, until its panel is opened. Whatever keeps it still stops the count too, so it
/// goes on from where it was. Knows neither WPF nor the time: the window tells it both.
/// </summary>
public sealed class BellReminder
{
    public static readonly TimeSpan Often = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan Seldom = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan SeldomAfter = TimeSpan.FromMinutes(2);

    /// <summary>A game's end is not announced to the window, so it is asked for this often, and only
    /// with something waiting to be told.</summary>
    public static readonly TimeSpan WhilePlayingAsk = TimeSpan.FromSeconds(5);

    /// <summary>A timer may fire a hair early.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromMilliseconds(50);

    private readonly List<NotificationItem> _missed = new();
    private bool _missedPlaying;
    // Notices left from another session are told once, as if they had just come.
    private bool _insists = true;
    private bool _counting;
    private TimeSpan _at, _since, _left;

    /// <summary>When to call <see cref="Update"/> again if nothing happens before; null: no clock at all.</summary>
    public TimeSpan? Next { get; private set; }

    /// <summary>A notice came. <paramref name="facts"/> already hold it.</summary>
    public BellMove Arrived(TimeSpan now, NotificationItem item, BellFacts facts)
    {
        if (!NotificationView.BelongsInTheBell(item.Kind)) return BellMove.None;
        Advance(now);
        if (!facts.PanelOpen)
        {
            _insists = true;
            _since = _left = TimeSpan.Zero;
            _missed.Add(item);
            _missedPlaying |= facts.Playing;
        }
        return Decide(facts);
    }

    /// <summary>Something changed, or the time <see cref="Next"/> gave is up.</summary>
    public BellMove Update(TimeSpan now, BellFacts facts)
    {
        Advance(now);
        return Decide(facts);
    }

    private void Advance(TimeSpan now)
    {
        if (_counting)
        {
            _since += now - _at;
            _left -= now - _at;
        }
        _at = now;
    }

    private BellMove Decide(BellFacts facts)
    {
        _counting = false;
        Next = null;
        if (facts.PanelOpen || facts.Unread.Count == 0)
        {
            _insists = false;
            Forget();
            return BellMove.None;
        }
        if (!facts.Looking) return BellMove.None;
        if (facts.Playing)
        {
            if (_insists) Next = WhilePlayingAsk;
            return BellMove.None;
        }

        // Looking, and not playing: what came in the meantime is told now.
        var told = _missed.Where(facts.Unread.Contains).ToList();
        var whilePlaying = _missedPlaying;
        Forget();
        if (facts.DoNotDisturb) return BellMove.None;
        // A medal has a card of its own.
        var bubble = told.Where(i => i.Kind != NotificationKind.AchievementUnlocked).ToList();
        if (told.Count > 0) _since = _left = TimeSpan.Zero;

        var shake = false;
        if (_insists && !facts.MouseOver && !facts.ReducedEffects)
        {
            if (_left <= Slack)
            {
                shake = true;
                _left = _since + Slack < SeldomAfter ? Often : Seldom;
            }
            _counting = true;
            Next = _left;
        }
        return shake || bubble.Count > 0 ? new BellMove(shake, bubble, whilePlaying) : BellMove.None;
    }

    private void Forget()
    {
        _missed.Clear();
        _missedPlaying = false;
    }
}
