using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// The testbed's layout probe (harness only): walks every window on screen and reports text a
/// player could not read in full. A cut text and a text outside its panel throw nothing, build
/// clean and look normal to UI Automation; the only other way to find one was to look at every
/// capture, which misses things. It REPORTS — every hit is then looked at in a capture before it
/// counts as a defect.
///
/// <para>What it reports, one line each:</para>
/// <list type="bullet">
/// <item><c>CUT</c> — a one-line text narrower than its text with no ellipsis: the end is lost with
/// no sign that anything is missing.</item>
/// <item><c>OUTSIDE</c> — text drawn past the edge of a panel that clips it (its layout slot, a
/// <c>ClipToBounds</c> or a <c>Clip</c>); a scroll viewer's own clipping is left alone, since
/// scrolled text is where it should be.</item>
/// <item><c>OVERLAP</c> / <c>TOUCH</c> — two texts on the same line drawn over each other, or
/// closer than the house's 8 px.</item>
/// <item><c>EDGE</c> — a box with an outline (a card, a field, a button) that a clip takes a side
/// from, with nothing left to scroll to that would show it. Text alone never saw this one: every word
/// of the amber card in "Create room" was there, and its bottom line was not.</item>
/// <item><c>BADGE</c> — a rank badge whose crown, laurel or rays are cut off: they are painted past its
/// box, so whatever clips to that box takes them (the hosts of the list of rooms lost the sides of the
/// laurel at 125 %, and no text or outline was missing).</item>
/// <item><c>PANEL</c> — two boxes with a face of their own (a card, a button, a field) where one crosses
/// the other's edge: neither holds the other, so one is lying on its neighbour.</item>
/// <item><c>COVER</c> — words under a painted box that was drawn after them. One line per box, with how
/// many texts it hides. A layer over the whole window (an alert, a card with the page darkened under it)
/// is meant to cover, and is left alone.</item>
/// <item><c>TRIM</c> — a text that ends in an ellipsis right now (by design in many places; a
/// count, and the list, so a new one can be noticed).</item>
/// </list>
///
/// <para>Asked for through a file: the testbed writes <see cref="RequestFile"/> in the data folder
/// and reads the answer back from the path inside it. Polled once a second, harness only, so a
/// player's launcher has no timer and no file to read.</para>
/// </summary>
internal static class LayoutAudit
{
    internal const string RequestFile = "layout-audit.request";
    internal const double TouchGap = 8;

    private static DispatcherTimer? s_poll;

    /// <summary>Starts the request poll. Harness only.</summary>
    internal static void StartIfHarness(Dispatcher dispatcher)
    {
        if (!HarnessMode.Active || s_poll != null) return;
        s_poll = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Poll(), dispatcher);
        s_poll.Start();
    }

    private static void Poll()
    {
        var request = Path.Combine(AppPaths.DataDir, RequestFile);
        if (!File.Exists(request)) return;
        string target;
        try
        {
            target = File.ReadAllText(request).Trim();
            File.Delete(request);
        }
        catch { return; }
        if (string.IsNullOrEmpty(target)) target = Path.Combine(AppPaths.DataDir, "layout-audit.txt");
        // "memory|<file>": the leak loops' reading, after a full collection, so a number that
        // grows between two readings is memory something still holds.
        if (target.StartsWith("memory|", StringComparison.Ordinal))
        {
            target = target["memory|".Length..];
            try { File.WriteAllText(target, MemoryReading(), Encoding.UTF8); } catch { }
            return;
        }
        try
        {
            var report = Run(Application.Current.Windows.OfType<Window>());
            File.WriteAllText(target, report, Encoding.UTF8);
            DiagnosticLog.Write($"LAYOUT AUDIT  written to {target}");
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(target, "ERROR " + ex); } catch { }
        }
    }

    /// <summary>Managed heap after a full collection, open windows, handles and threads, as JSON.</summary>
    private static string MemoryReading()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var p = System.Diagnostics.Process.GetCurrentProcess();
        var gdi = GetGuiResources(p.Handle, 0);
        var user = GetGuiResources(p.Handle, 1);
        var windows = Application.Current?.Windows.Count ?? 0;
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            managed_mb = Math.Round(GC.GetTotalMemory(false) / 1048576.0, 2),
            private_mb = Math.Round(p.PrivateMemorySize64 / 1048576.0, 1),
            handles = p.HandleCount,
            gdi,
            user,
            threads = p.Threads.Count,
            windows,
        });
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr process, uint flags);

    internal sealed record Finding(string Kind, string Window, string Where, string Text, string Detail);

    /// <summary>The whole report for these windows, as text.</summary>
    internal static string Run(IEnumerable<Window> windows)
    {
        var sb = new StringBuilder();
        foreach (var w in windows.Where(w => w.IsVisible && w.ActualWidth > 0))
        {
            var findings = Audit(w, w.Title);
            var title = string.IsNullOrWhiteSpace(w.Title) ? w.GetType().Name : w.Title;
            sb.AppendLine($"WINDOW {w.GetType().Name} \"{title}\" {w.ActualWidth:0}x{w.ActualHeight:0}  " +
                          $"{findings.Count(f => f.Kind is not ("TRIM" or "NEAR"))} problems, {findings.Count(f => f.Kind == "NEAR")} near, {findings.Count(f => f.Kind == "TRIM")} trimmed");
            foreach (var f in findings.OrderBy(f => f.Kind is "TRIM" or "NEAR" ? 1 : 0).ThenBy(f => f.Kind))
                sb.AppendLine($"  {f.Kind,-7} {f.Where} | \"{f.Text}\" | {f.Detail}");
        }
        return sb.ToString();
    }

    /// <summary>Every finding under <paramref name="window"/>: a window on screen, or (in a test) a
    /// tree that was measured and arranged but never shown, which is why "shown" is read from
    /// <c>Visibility</c> up the tree rather than from <c>IsVisible</c> there.</summary>
    internal static List<Finding> Audit(Visual window, string? title)
    {
        var onScreen = window is Window;
        title ??= "";
        var findings = new List<Finding>();
        var texts = new List<(TextBlock Tb, Rect Box, string Text)>();
        foreach (var tb in Descendants(window).OfType<TextBlock>())
        {
            if (!IsShown(tb, onScreen)) continue;
            var text = RevealText.PlainTextOf(tb);
            if (string.IsNullOrWhiteSpace(text)) continue;
            Rect slot;
            try { slot = tb.TransformToAncestor(window).TransformBounds(new Rect(tb.RenderSize)); }
            catch { continue; }
            if (slot.Width < 1 || slot.Height < 1) continue;
            var where = PathOf(tb);
            var shortText = text.Length > 60 ? text[..57] + "…" : text;
            var content = SafeContentWidth(tb);
            var oneLine = tb.TextWrapping == TextWrapping.NoWrap;
            // What the block really shows. A block given less room than its text is ARRANGED at
            // the text's own width (WPF never lays an element out below its unclipped desired
            // size) and then clipped by a layout clip — so ActualWidth reads the full text and
            // only the clip says where it stops.
            var shown = tb.ActualWidth;
            try
            {
                if (LayoutInformation.GetLayoutClip(tb) is { } own && !own.IsEmpty())
                    shown = Math.Min(shown, own.Bounds.Width);
            }
            catch { }

            // The text's own box: as wide as the text, aligned as the block aligns it.
            // The slot is in WINDOW units and the text's own widths are in the block's: a surface
            // scaled down to fit a small window (UiScale's LayoutTransform) makes them differ, so
            // the text's drawn width is carried across by the same factor.
            var scale = tb.RenderSize.Width > 0 ? slot.Width / tb.RenderSize.Width : 1;
            var drawn = Math.Min(content, oneLine ? shown : content) * scale;
            var left = tb.TextAlignment switch
            {
                TextAlignment.Right => slot.Right - drawn,
                TextAlignment.Center => slot.Left + (slot.Width - drawn) / 2,
                _ => slot.Left,
            };
            // A wrapping block whose text fits on one line draws one line: as wide as the text.
            var singleLine = oneLine || content <= shown + 1;
            var box = singleLine ? new Rect(left, slot.Top, Math.Max(0, drawn), slot.Height) : slot;

            if (oneLine && content > shown + 1)
                findings.Add(new Finding(tb.TextTrimming == TextTrimming.None ? "CUT" : "TRIM", title, where, shortText,
                    $"needs {content:0.#} px, has {shown:0.#}"));

            var region = VisibleRegion(tb, window, forOverflow: true);
            var seenRegion = VisibleRegion(tb, window, forOverflow: false);
            if (seenRegion is { } o && Rect.Intersect(o, box) is var seenNow && (seenNow.IsEmpty || seenNow.Width < 2 || seenNow.Height < 2)) continue;
            // Entirely clipped away — or given a slot with no height or width, which is how the
            // fitting panels hide what does not fit — so not on screen and not a reading problem.
            if (region is { } r0 && (r0.IsEmpty || r0.Width < 2 || r0.Height < 2)) continue;
            if (region is { } r1 && Rect.Intersect(r1, box) is var seenPart && (seenPart.IsEmpty || seenPart.Width < 2 || seenPart.Height < 2)) continue;
            if (region is { } visible)
            {
                var outL = visible.Left - box.Left;
                var outR = box.Right - visible.Right;
                var outT = visible.Top - box.Top;
                var outB = box.Bottom - visible.Bottom;
                var worst = Math.Max(Math.Max(outL, outR), Math.Max(outT, outB));
                // Vertical overflow of a few pixels is the font's own ascent/descent padding.
                if (outL > 1 || outR > 1 || outT > 3 || outB > 3)
                    findings.Add(new Finding("OUTSIDE", title, where, shortText,
                        $"{worst:0.#} px past {(outR > 1 ? "the right" : outL > 1 ? "the left" : outB > 3 ? "the bottom" : "the top")} edge of its panel"));
            }
            // Only the part on screen can collide with anything.
            texts.Add((tb, seenRegion is { } v ? Rect.Intersect(box, v) : box, shortText));
        }

        foreach (var box in Descendants(window).OfType<Border>())
        {
            if (!IsShown(box, onScreen) || LostEdge(box, window) is not { } lost) continue;
            findings.Add(new Finding("EDGE", title, PathOf(box), FirstText(box), lost));
        }

        foreach (var badge in Descendants(window).OfType<FrameworkElement>())
        {
            if (AgeOf(badge) is not { } age || !IsShown(badge, onScreen) || LostOrnament(badge, age, window) is not { } lost) continue;
            findings.Add(new Finding("BADGE", title, PathOf(badge), age.ToString(), lost));
        }

        // Two texts on one line: drawn over each other, or closer than the house's 8 px.
        for (var i = 0; i < texts.Count; i++)
        for (var j = i + 1; j < texts.Count; j++)
        {
            var (a, ab, at) = texts[i];
            var (b, bb, bt) = texts[j];
            if (IsAncestorText(a, b) || IsAncestorText(b, a)) continue;
            // A glyph beside its label (a chevron, an arrow, an icon font) is not two texts, and
            // the same words drawn twice in one place are a shadow or a glow.
            if (IsGlyph(a) || IsGlyph(b) || at == bt) continue;
            // One sentence set in pieces (a path's root, middle and leaf) touches by design; and
            // a toast or an alert card is drawn OVER the page on purpose.
            if (ReferenceEquals(VisualTreeHelper.GetParent(a), VisualTreeHelper.GetParent(b)) && Math.Abs(ab.Left <= bb.Left ? bb.Left - ab.Right : ab.Left - bb.Right) <= 0.5) continue;
            if (InOverlay(a) != InOverlay(b)) continue;
            // The letter of a photo and the numeral of the badge on its edge are one drawing.
            if (FaceOf(a) is { } face && ReferenceEquals(face, FaceOf(b))) continue;
            // The later of the two is drawn on top; when it sits on a painted card the earlier
            // one is hidden BEHIND that card (an alert over the page), not written over it.
            var vertical = Math.Min(ab.Bottom, bb.Bottom) - Math.Max(ab.Top, bb.Top);
            if (vertical < Math.Min(ab.Height, bb.Height) * 0.5) continue;
            var gap = ab.Left <= bb.Left ? bb.Left - ab.Right : ab.Left - bb.Right;
            if (gap >= TouchGap) continue;
            if (gap < 0 && SitsOnACardOver(b, a, Rect.Intersect(ab, bb), window)) continue;
            // Under 4 px the two read as one; 4 to 8 is short of the house rule but legible, and
            // listed apart so it does not bury the first kind.
            var kind = gap < -1 ? "OVERLAP" : gap < 4 ? "TOUCH" : "NEAR";
            findings.Add(new Finding(kind, title, PathOf(a) + "  <->  " + PathOf(b), at + "\" / \"" + bt,
                gap < 0 ? $"{-gap:0.#} px over each other" : $"{gap:0.#} px apart"));
        }
        findings.AddRange(BoxesOnOthers(window, title, onScreen, texts));
        return findings;
    }

    /// <summary>The smallest box looked at: under this it is a dot, a badge or a counter, and those sit
    /// on the edge of what they belong to on purpose.</summary>
    private const double SmallestBox = 26;

    /// <summary>
    /// A box lying across another one's edge (<c>PANEL</c>), and words under a box painted after them
    /// (<c>COVER</c>). The walk is in painting order: <see cref="VisualTreeHelper.GetChild"/> of a panel
    /// goes by <see cref="Panel.ZIndexProperty"/>.
    /// </summary>
    private static IEnumerable<Finding> BoxesOnOthers(Visual window, string title, bool onScreen,
        List<(TextBlock Tb, Rect Box, string Text)> texts)
    {
        var order = new Dictionary<DependencyObject, int>();
        var boxes = new List<(Border Box, Rect Seen, bool Solid)>();
        foreach (var d in Descendants(window))
        {
            order[d] = order.Count;
            if (d is not Border b || b.ActualWidth < SmallestBox || b.ActualHeight < SmallestBox || !IsShown(b, onScreen)) continue;
            var lined = Paints(b.BorderBrush, 40) && b.BorderThickness is var t && t.Left > 0 && t.Top > 0 && t.Right > 0 && t.Bottom > 0;
            if (!lined && !Paints(b.Background, 40)) continue;
            Rect seen;
            try { seen = b.TransformToAncestor(window).TransformBounds(new Rect(b.RenderSize)); }
            catch { continue; }
            if (VisibleRegion(b, window, forOverflow: false) is { } region) seen = Rect.Intersect(seen, region);
            if (!seen.IsEmpty && seen.Width >= SmallestBox && seen.Height >= SmallestBox) boxes.Add((b, seen, Paints(b.Background, 200)));
        }
        var whole = window is FrameworkElement root ? root.ActualWidth * root.ActualHeight : 0;

        for (var i = 0; i < boxes.Count; i++)
        for (var j = i + 1; j < boxes.Count; j++)
        {
            var (a, ar, _) = boxes[i];
            var (b, br, _) = boxes[j];
            var over = Rect.Intersect(ar, br);
            if (over.IsEmpty || over.Width <= 2 || over.Height <= 2) continue;
            if (Holds(ar, br) || Holds(br, ar)) continue;
            if (a.IsAncestorOf(b) || b.IsAncestorOf(a) || InOverlay(a) != InOverlay(b)) continue;
            if (OnALayer(b, a, window, whole)) continue;
            // A light, a frost or a second outline has nothing in it: only two boxes that hold
            // something can be in each other's way.
            if (!HoldsSomething(a) || !HoldsSomething(b)) continue;
            yield return new Finding("PANEL", title, PathOf(a) + "  <->  " + PathOf(b), FirstText(a) + "\" / \"" + FirstText(b),
                $"{over.Width:0.#}x{over.Height:0.#} px of one on the other");
        }

        foreach (var (box, seen, solid) in boxes)
        {
            if (!solid) continue;
            var at = order[box];
            var hidden = texts.Where(t => order[t.Tb] < at && Rect.Intersect(t.Box, seen) is var over && !over.IsEmpty
                    && over.Width > 2 && over.Height > t.Box.Height * .3 && !box.IsAncestorOf(t.Tb)
                    && InOverlay(box) == InOverlay(t.Tb) && !OnALayer(box, t.Tb, window, whole))
                .ToList();
            // The box inside a box that already says it.
            if (hidden.Count == 0 || boxes.Any(o => o.Solid && !ReferenceEquals(o.Box, box) && o.Box.IsAncestorOf(box) && !o.Box.IsAncestorOf(hidden[0].Tb))) continue;
            yield return new Finding("COVER", title, PathOf(box), hidden[0].Text, $"{hidden.Count} text(s) under {FirstText(box)}");
        }
    }

    private static bool HoldsSomething(DependencyObject box)
        => Descendants(box).Skip(1).Any(d => d is TextBlock or Image or System.Windows.Controls.Primitives.TextBoxBase or System.Windows.Shapes.Shape);

    private static bool Paints(Brush? brush, byte from) => brush switch
    {
        null => false,
        SolidColorBrush solid => solid.Color.A * solid.Opacity >= from,
        GradientBrush gradient => gradient.Opacity > .1 && gradient.GradientStops.Any(s => s.Color.A >= from),
        _ => brush.Opacity > .1,
    };

    private static bool Holds(Rect outer, Rect inner)
        => inner.Left >= outer.Left - 1 && inner.Top >= outer.Top - 1 && inner.Right <= outer.Right + 1 && inner.Bottom <= outer.Bottom + 1;

    /// <summary>The one on top belongs to a layer painted over (nearly) the whole window, which the one
    /// below is not part of.</summary>
    private static bool OnALayer(DependencyObject top, DependencyObject below, Visual window, double whole)
    {
        if (whole <= 0) return false;
        for (DependencyObject? d = top; d != null && !ReferenceEquals(d, window); d = VisualTreeHelper.GetParent(d))
        {
            if (d is Visual v && v.IsAncestorOf(below))
            {
                // Both in one panel: the layer may be a third child, drawn between them.
                if (d is not Panel both) return false;
                var children = both.Children.OfType<FrameworkElement>().ToList();
                int under = children.FindIndex(c => ReferenceEquals(c, below) || c.IsAncestorOf(below));
                int over = children.FindIndex(c => ReferenceEquals(c, top) || c.IsAncestorOf(top));
                return children.Where((c, i) => i > under && i < over).Any(IsLayer);
            }
            foreach (var layer in d is Panel p ? p.Children.OfType<FrameworkElement>().Prepend(p) : new[] { d as FrameworkElement })
                if (layer != null && IsLayer(layer)) return true;
        }
        return false;

        bool IsLayer(FrameworkElement layer)
        {
            if (layer.ActualWidth * layer.ActualHeight < whole * .7 || !IsShown(layer, false)) return false;
            return Paints(layer switch { Border b => b.Background, Panel q => q.Background, Control c => c.Background, System.Windows.Shapes.Shape s => s.Fill, _ => null }, 60);
        }
    }

    /// <summary>Which side of an outlined box is cut off for good, or null. A side that scrolling
    /// brings back is not lost, and a box with nothing on screen is hidden, not cut.</summary>
    private static string? LostEdge(Border box, Visual window)
    {
        var line = box.BorderThickness;
        if (box.BorderBrush is null or SolidColorBrush { Color.A: < 12 } || box.BorderBrush.Opacity < .05) return null;
        if (line.Left + line.Top + line.Right + line.Bottom <= 0 || box.ActualWidth < 12 || box.ActualHeight < 12) return null;
        return LostSide(box, new Rect(box.RenderSize), line, window);
    }

    private static RankAge? AgeOf(FrameworkElement e) => e.Tag switch
    {
        RankAge age => age,
        RankBadge.TeamBadgeTag team => team.Age,
        _ => null,
    };

    /// <summary>What cuts a badge's picture, ornaments included, or null. The glow is not looked at.</summary>
    private static string? LostOrnament(FrameworkElement badge, RankAge age, Visual window)
    {
        // The front shield is as wide as its height says: a team badge has a second one at its left.
        var width = badge.ActualHeight * 6 / 7;
        if (width < 8 || badge.ActualWidth < 8) return null;
        var past = RankBadgeArt.Overhang(age, width);
        var picture = new Rect(-past.Left, -past.Top, badge.ActualWidth + past.Left + past.Right, badge.ActualHeight + past.Top + past.Bottom);
        return LostSide(badge, picture, new Thickness(1), window);
    }

    /// <summary>The worst cut of <paramref name="own"/>, a rectangle in the element's own units, among the
    /// sides that have a line.</summary>
    private static string? LostSide(FrameworkElement box, Rect own, Thickness line, Visual window)
    {
        Rect whole;
        try { whole = box.TransformToAncestor(window).TransformBounds(own); }
        catch { return null; }
        var cuts = new (double Px, string Side, bool HasLine, FrameworkElement? By)[]
        {
            (0, "left", line.Left > 0, null), (0, "top", line.Top > 0, null), (0, "right", line.Right > 0, null), (0, "bottom", line.Bottom > 0, null),
        };
        void Cut(int side, double px, FrameworkElement by)
        {
            if (px > cuts[side].Px + .01) cuts[side] = (px, cuts[side].Side, cuts[side].HasLine, by);
        }
        for (DependencyObject? d = box; d != null && !ReferenceEquals(d, window); d = VisualTreeHelper.GetParent(d))
        {
            if (d is not FrameworkElement fe || fe.ActualWidth <= 0) continue;
            // Clipped to a shape of its own on purpose (a rounded picture, a cut avatar).
            if (fe.Clip != null) return null;
            Geometry? clip = null;
            try { clip = LayoutInformation.GetLayoutClip(fe); } catch { }
            if (clip == null && fe.ClipToBounds) clip = new RectangleGeometry(new Rect(fe.RenderSize));
            if (clip == null || clip.IsEmpty()) continue;
            Rect seen;
            try { seen = fe.TransformToAncestor(window).TransformBounds(clip.Bounds); }
            catch { continue; }
            if (Rect.Intersect(seen, whole) is var part && (part.IsEmpty || part.Width < 4 || part.Height < 4)) return null;
            var scroll = fe is ScrollContentPresenter ? fe.TemplatedParent as ScrollViewer : null;
            bool up = scroll?.VerticalOffset > .5, down = scroll?.ScrollableHeight - scroll?.VerticalOffset > .5;
            bool back = scroll?.HorizontalOffset > .5, on = scroll?.ScrollableWidth - scroll?.HorizontalOffset > .5;
            if (!up) Cut(1, seen.Top - whole.Top, fe);
            if (!down) Cut(3, whole.Bottom - seen.Bottom, fe);
            if (!back) Cut(0, seen.Left - whole.Left, fe);
            if (!on) Cut(2, whole.Right - seen.Right, fe);
            // What scrolling brings back is not looked for again in what is around the scroller.
            double l = back ? Math.Max(whole.Left, seen.Left) : whole.Left, t = up ? Math.Max(whole.Top, seen.Top) : whole.Top;
            double r = on ? Math.Min(whole.Right, seen.Right) : whole.Right, b = down ? Math.Min(whole.Bottom, seen.Bottom) : whole.Bottom;
            if (r <= l || b <= t) return null;
            whole = new Rect(l, t, r - l, b - t);
        }
        var worst = cuts.Where(c => c.HasLine).OrderByDescending(c => c.Px).First();
        if (worst.Px <= .6 || worst.By is not { } by) return null;
        var who = ReferenceEquals(by, box) ? "its own size" : string.IsNullOrEmpty(by.Name) ? by.GetType().Name : by.Name;
        return $"{worst.Px:0.#} px of its {worst.Side} side cut off by {who} ({by.ActualWidth:0.#}x{by.ActualHeight:0.#})";
    }

    private static string FirstText(DependencyObject box)
    {
        var text = Descendants(box).OfType<TextBlock>().Select(RevealText.PlainTextOf).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? "";
        return text.Length > 60 ? text[..57] + "…" : text;
    }

    private static bool SitsOnACardOver(DependencyObject top, DependencyObject below, Rect overlap, Visual window)
    {
        if (overlap.IsEmpty) return false;
        var belowChain = new HashSet<DependencyObject>();
        for (var d = below; d != null; d = VisualTreeHelper.GetParent(d)) belowChain.Add(d);
        for (var d = VisualTreeHelper.GetParent(top); d != null && !belowChain.Contains(d); d = VisualTreeHelper.GetParent(d))
        {
            var fill = d switch { Border bd => bd.Background, Panel p => p.Background, Control c => c.Background, _ => null };
            if (fill is SolidColorBrush { Color.A: >= 200 } || fill is GradientBrush)
            {
                try
                {
                    var box = ((Visual)d).TransformToAncestor(window).TransformBounds(new Rect(((UIElement)d).RenderSize));
                    if (box.Contains(overlap)) return true;
                }
                catch { }
            }
        }
        return false;
    }

    private static DependencyObject? FaceOf(DependencyObject text)
    {
        for (var d = VisualTreeHelper.GetParent(text); d != null; d = VisualTreeHelper.GetParent(d))
            if (d is FrameworkElement { Tag: Controls.RankedFace.FaceTag }) return d;
        return null;
    }

    private static bool InOverlay(DependencyObject e)
    {
        for (var d = e; d != null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is FrameworkElement fe
                && (fe.Name.Contains("Overlay", StringComparison.Ordinal) || fe.Name == "ToastHost"
                    || fe.GetType().Name.Contains("Overlay", StringComparison.Ordinal)
                    || fe.GetType().Name.Contains("Toast", StringComparison.Ordinal)))
                return true;
        }
        return false;
    }

    private static bool IsGlyph(TextBlock tb)
    {
        var family = tb.FontFamily?.Source ?? "";
        if (family.Contains("MDL2", StringComparison.OrdinalIgnoreCase)
            || family.Contains("Fluent", StringComparison.OrdinalIgnoreCase)
            || family.Contains("Symbol", StringComparison.OrdinalIgnoreCase)
            || family.Contains("Emoji", StringComparison.OrdinalIgnoreCase)) return true;
        var text = RevealText.PlainTextOf(tb).Trim();
        return text.Length <= 1 && !char.IsLetterOrDigit(text.FirstOrDefault());
    }

    private static bool IsAncestorText(DependencyObject a, DependencyObject b)
    {
        for (var d = VisualTreeHelper.GetParent(b); d != null; d = VisualTreeHelper.GetParent(d))
            if (ReferenceEquals(d, a)) return true;
        return false;
    }

    private static double SafeContentWidth(TextBlock tb)
    {
        try { return RevealText.MeasureContentWidth(tb); }
        catch { return tb.ActualWidth; }
    }

    /// <summary>On screen: visible all the way up, not transparent, inside a window.</summary>
    private static bool IsShown(FrameworkElement e, bool onScreen)
    {
        if (onScreen && !e.IsVisible) return false;
        for (DependencyObject? d = e; d != null; d = VisualTreeHelper.GetParent(d))
            if (d is UIElement u && (u.Opacity <= 0.01 || u.Visibility != Visibility.Visible)) return false;
        return true;
    }

    /// <summary>
    /// The part of the window where this text can be seen: the intersection of every clipping
    /// ancestor's box (layout clip, ClipToBounds, Clip), in window coordinates. A scroll viewer's
    /// presenter ends the walk — scrolled-away text is where it should be. Null when nothing clips.
    /// </summary>
    /// <param name="forOverflow">True: the region a text may not run past — a scroll viewer ends
    /// the vertical part (text scrolled out of view is where it belongs) and, when it scrolls
    /// sideways, all of it. False: what is actually on screen, every clip included.</param>
    private static Rect? VisibleRegion(FrameworkElement e, Visual window, bool forOverflow)
    {
        Rect? region = null;
        var sidesOnly = false;
        for (var d = VisualTreeHelper.GetParent(e); d != null && !ReferenceEquals(d, window); d = VisualTreeHelper.GetParent(d))
        {
            if (forOverflow && d is ScrollContentPresenter scp)
            {
                if (scp.CanHorizontallyScroll) break;
                sidesOnly = true;
            }
            if (d is not FrameworkElement fe || fe.ActualWidth <= 0) continue;
            Geometry? clip = null;
            try { clip = LayoutInformation.GetLayoutClip(fe); } catch { }
            if (clip == null && fe.ClipToBounds) clip = new RectangleGeometry(new Rect(fe.RenderSize));
            if (clip == null && fe.Clip != null) clip = fe.Clip;
            if (clip == null || clip.IsEmpty()) continue;
            Rect box;
            try { box = fe.TransformToAncestor(window).TransformBounds(clip.Bounds); }
            catch { continue; }
            if (sidesOnly) box = new Rect(box.X, -1e6, box.Width, 2e6);
            region = region is { } r ? Rect.Intersect(r, box) : box;
            if (region.Value.IsEmpty) return Rect.Empty;
        }
        return region;
    }

    private static string PathOf(FrameworkElement e)
    {
        var parts = new List<string>();
        for (DependencyObject? d = e; d != null && parts.Count < 4; d = VisualTreeHelper.GetParent(d))
        {
            if (d is not FrameworkElement fe) continue;
            var id = AutomationProperties.GetAutomationId(fe);
            var name = !string.IsNullOrEmpty(fe.Name) ? fe.Name : !string.IsNullOrEmpty(id) ? id
                : fe.Tag is string tag && !string.IsNullOrEmpty(tag) ? "[" + tag + "]" : null;
            if (name != null) parts.Add(name);
            else if (ReferenceEquals(fe, e)) parts.Add(fe.GetType().Name);
        }
        parts.Reverse();
        return string.Join("/", parts);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            yield return d;
            int n;
            try { n = VisualTreeHelper.GetChildrenCount(d); } catch { continue; }
            for (var i = n - 1; i >= 0; i--) stack.Push(VisualTreeHelper.GetChild(d, i));
        }
    }
}
