using System.Windows;
using System.Windows.Media.Animation;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A light that loops for as long as somebody can see it and costs nothing the rest of the time.
///
/// <para>A looping clock makes WPF draw every frame, whoever is looking. Each light used to carry its
/// own rule for stopping and each forgot a different case: the dots of the Rooms page went on behind
/// the Library, the waiting wheels and the assistant's dot behind a minimized window (measured
/// 2026-12-24, 60 to 76 redraws a second for nobody). The cases live here, once.</para>
/// </summary>
internal static class LoopingLight
{
    /// <summary>Tests only: a window shown by the test runner never reports itself loaded or visible.</summary>
    internal static Func<bool>? SeenOverride { get; set; }

    /// <summary>Starts the parts now or when <paramref name="host"/> is shown, and follows it from there.</summary>
    /// <param name="onlyInFront">Decoration rests while another program is in front, like the rank
    /// badges. False for a wheel that says work is under way: still, it would read as frozen.</param>
    /// <returns>Ends it for good. Not needed when the light goes away with its element.</returns>
    internal static Action Attach(FrameworkElement host, bool onlyInFront,
        params (IAnimatable On, DependencyProperty What, Func<AnimationTimeline> Make)[] parts)
    {
        var clocks = new List<AnimationClock>();
        bool listening = false, ended = false;

        void Stop()
        {
            if (clocks.Count == 0) return;
            // Through the controller: a clock that is only detached goes on ticking.
            foreach (var clock in clocks) clock.Controller?.Stop();
            clocks.Clear();
            foreach (var part in parts) part.On.ApplyAnimationClock(part.What, null);
        }
        void Sync()
        {
            var run = !ended && RankBadge.AnimationsEnabled && (SeenOverride?.Invoke() ?? (host.IsLoaded
                && (onlyInFront ? RankBadge.MayRunOn(host) : RankBadge.OnScreen(host))));
            if (!run) { Stop(); return; }
            if (clocks.Count > 0) return;
            foreach (var part in parts)
            {
                var timeline = part.Make();
                timeline.RepeatBehavior = RepeatBehavior.Forever;
                Timeline.SetDesiredFrameRate(timeline, RankBadge.FrameRate);
                var clock = timeline.CreateClock();
                clocks.Add(clock);
                part.On.ApplyAnimationClock(part.What, clock);
            }
        }
        // The event is static: listening only while the element is in a window lets it be collected.
        void Listen(bool on)
        {
            if (listening == on) return;
            listening = on;
            if (on) RankBadge.RunConditionsChanged += Sync;
            else RankBadge.RunConditionsChanged -= Sync;
        }
        void OnLoaded(object sender, RoutedEventArgs e) { Listen(true); Sync(); }
        void OnUnloaded(object sender, RoutedEventArgs e) { Listen(false); Stop(); }
        void OnVisible(object sender, DependencyPropertyChangedEventArgs e) => Sync();

        host.Loaded += OnLoaded;
        host.Unloaded += OnUnloaded;
        host.IsVisibleChanged += OnVisible;
        if (host.IsLoaded) { Listen(true); Sync(); }

        return () =>
        {
            ended = true;
            host.Loaded -= OnLoaded;
            host.Unloaded -= OnUnloaded;
            host.IsVisibleChanged -= OnVisible;
            Listen(false);
            Stop();
        };
    }
}
