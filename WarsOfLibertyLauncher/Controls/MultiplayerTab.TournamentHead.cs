using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The head of a tournament (design 155): its name, its chips and facts, and the card with what the
/// viewer has to do in it.
///
/// <para>Two shapes, chosen by <see cref="TournamentPageLayout"/>. With room, the name and the card
/// side by side. Without it, the name, ONE line of chips and facts, and a card one row tall: at
/// 1100 x 700 the head used to leave the bracket about 120 px.</para>
///
/// <para>A player is always the photo with the badge on its edge (<see cref="RankedFace"/>), then the name.</para>
/// </summary>
public partial class MultiplayerTab
{
    internal const string CalendarIcon = "M4,5.5 H16 V16.5 H4 Z M4,9 H16 M7.5,3.5 V7.5 M12.5,3.5 V7.5";
    internal const string NoteIcon = "M5,3 H12 L15,6 V17 H5 Z M8,9 H12 M8,12 H12";
    private const string WriteIcon = "M4,4.5 H16 V13 H9 L5.5,16 V13 H4 Z";

    /// <summary>The rival's light and the words beside it, repainted when somebody comes or goes.</summary>
    private Action? _repaintRivalOnline;

    /// <summary>One of the design's line icons, drawn in a 20-unit box.</summary>
    internal static FrameworkElement LineIcon(string data, double size, Brush ink)
    {
        var host = new Canvas { Width = 20, Height = 20 };
        host.Children.Add(new Path
        {
            Data = Geometry.Parse(data),
            Stroke = ink,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        });
        return new Viewbox { Width = size, Height = size, Child = host, VerticalAlignment = VerticalAlignment.Center };
    }

    // ---------------------------------------------------------------- the head

    /// <summary>The name, the chips and the facts, with the card beside them or under them.</summary>
    internal UIElement BuildTournamentHeader(TournamentDetail t, string? me)
    {
        var layout = _tournamentLayout;
        _tournamentTitle = new TextBlock
        {
            Text = t.Name,
            FontSize = layout.TitleSize,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
        };
        _tournamentTitle.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        ModDialogChrome.SetTightLine(layout.Wide ? 1.08 : 1.12, _tournamentTitle);

        var meta = Say(TournamentPage.Meta(t, me), layout.Wide ? "DialogBodySize" : "SetRowDescSize", "#C3D2E5");
        meta.TextWrapping = TextWrapping.Wrap;
        var chips = BuildTournamentChips(t, me);
        var call = BuildCallCard(t, me);
        _tournamentCallCard = call;

        if (!layout.Wide)
        {
            var column = new StackPanel();
            column.Children.Add(_tournamentTitle);
            meta.Margin = new Thickness(3, 0, 0, 6);
            chips.Children.Add(meta);
            // Every chip keeps 6 below it for the line that may follow: not after the last one.
            chips.Margin = new Thickness(0, 8, 0, -6);
            column.Children.Add(chips);
            if (call != null)
            {
                call.Margin = new Thickness(0, 11, 0, 0);
                column.Children.Add(call);
            }
            return column;
        }

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        left.Children.Add(chips);
        _tournamentTitle.Margin = new Thickness(0, 4, 0, 0);
        left.Children.Add(_tournamentTitle);
        meta.Margin = new Thickness(0, 10, 0, 0);
        left.Children.Add(meta);
        if (!layout.Low) left.Children.Add(BuildTournamentSteps(t.Status));

        var grid = new Grid();
        grid.Children.Add(left);
        if (call == null) return grid;
        // Beside the card a team's match needs more of the row: each side has its players under it.
        bool teamMatch = TournamentPage.IsTeam(t);
        double spare = (Math.Max(TournamentPageLayout.WideFrom, TournamentDetailWidth()) - 940) / 2;
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((teamMatch ? 380 : 420) + spare, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((teamMatch ? 560 : 520) + spare, GridUnitType.Star) });
        Grid.SetColumn(call, 1);
        call.Margin = new Thickness(20, 0, 0, 0);
        grid.Children.Add(call);
        return grid;
    }

    /// <summary>The mod, the state, private, yours, the day it is due and the organiser's note.</summary>
    private WrapPanel BuildTournamentChips(TournamentDetail t, string? me)
    {
        var chips = new WrapPanel();
        void Add(FrameworkElement chip)
        {
            chip.Margin = new Thickness(0, 0, 8, 6);
            chips.Children.Add(chip);
        }

        Brush fill = Frozen(0x8C, 0x0A, 0x13, 0x21);
        if (!string.IsNullOrEmpty(t.ModId) && ModRegistry.Find(t.ModId) is { } mod)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 7, 0), Background = TournamentIcon(t) });
            // The mod's own chip wears its colour; the state chip beside it keeps the state's.
            var ambient = _ambient ?? TournamentAmbient.For(_pageAccent);
            line.Children.Add(Say(ResolveModDisplayName(mod.Id), "SetControlSize", ToHex(ambient.ChipText), FontWeights.SemiBold));
            var chip = Pill(line, 26, 5, 10, Solid(ambient.ChipFill), Solid(ambient.ChipRim), 13);
            if (MayOpenMod(mod.Id))
                LinkTo(chip, "TournamentMod", Strings.Format("LinkMod", ResolveModDisplayName(mod.Id)), () => OpenModPage(mod.Id), word: (TextBlock)line.Children[1]);
            Add(chip);
        }

        var state = new StackPanel { Orientation = Orientation.Horizontal };
        var stateDot = Dot(7, StatusDot(t.Status));
        if (StateColors.Pulses(t.Status)) AttachChipPulse(stateDot);
        state.Children.Add(stateDot);
        state.Children.Add(Say(StatusLabel(t.Status, false), "SetControlSize", StatusInk(t.Status), FontWeights.SemiBold));
        var tone = StateColors.Mark(StateColors.ForTournament(t.Status));
        Add(Pill(state, 26, 11, 11, Over(tone, .2, .72), Tint(tone, .55), 13));

        if (t.IsPrivate)
        {
            var tag = PrivateTournamentTag();
            tag.Height = 26;
            tag.CornerRadius = new CornerRadius(13);
            tag.Padding = new Thickness(10, 0, 10, 0);
            Add(tag);
        }
        if (TournamentPermissions.IsOwner(t, me))
            Add(Pill(Say(Strings.Get("TpOrganisingTag"), "SetCaptionSize", "#DCE7F5", FontWeights.Bold), 26, 10, 10, fill, Frozen(0x1F, 0xFF, 0xFF, 0xFF), 13));

        if (TournamentPage.DueAt(t) is { } due)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(LineIcon(CalendarIcon, 14, Ink("#8CBCF5")));
            line.Children.Add(Say(TournamentWhen.DayHour(due), "SetControlSize", "#F0F5FB", FontWeights.SemiBold, new Thickness(7, 0, 0, 0)));
            line.Children.Add(Say(TournamentWhen.Relative(due, DateTime.Now), "SetControlSize", "#A8BCD2", margin: new Thickness(8, 0, 0, 0)));
            var chip = Pill(line, 26, 9, 11, fill, Frozen(0x4D, 0x82, 0xAF, 0xFF), 13);
            chip.ToolTip = TooltipHelper.Wrap(TournamentWhen.Tip(due, DateTime.Now));
            Spoken(chip, "TournamentDue", TournamentWhen.DayHour(due));
            Add(chip);
        }
        if (TournamentPage.NoteToShow(t) is { } note) Add(BuildNoteChip(t, me, note));
        return chips;
    }

    /// <summary>What a sentence says on each side of the name it carries.</summary>
    private static (string Before, string After) AroundName(string sentence)
        => sentence.IndexOf("{0}", StringComparison.Ordinal) is >= 0 and var at ? (sentence[..at], sentence[(at + 3)..]) : (sentence, "");

    /// <summary>"Organiser's note": the whole of it in a card under the chip.</summary>
    private Button BuildNoteChip(TournamentDetail t, string? me, string note)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(LineIcon(NoteIcon, 14, Ink("#8CBCF5")));
        line.Children.Add(Say(Strings.Get("TpNoteChip"), "SetControlSize", "#CFE3FB", FontWeights.SemiBold, new Thickness(6, 0, 0, 0)));
        var button = new Button
        {
            Content = line,
            Height = 26,
            Padding = new Thickness(8, 0, 11, 0),
            Background = Tint(Color.FromRgb(0x2F, 0x7F, 0xE0), .2),
            BorderBrush = Tint(Color.FromRgb(0x5A, 0xA2, 0xF5), .55),
            Tag = 13d,
        };
        button.SetResourceReference(StyleProperty, "TournamentChip");
        Spoken(button, "TournamentNote", Strings.Get("TpNoteChip"));
        button.Click += (_, _) =>
        {
            var by = TournamentPermissions.IsOwner(t, me) && _session?.CurrentUser?.DisplayName is { Length: > 0 } mine ? mine : t.OwnerName ?? "";
            var head = new DockPanel();
            var body = new StackPanel();
            var popup = TournamentPopup(button, body, 360, new Thickness(16, 14, 16, 15), 0, 7);
            var close = TournamentGlyph("✕", 22, () => popup.IsOpen = false);
            Spoken(close, "TournamentNoteClose", Strings.Get("TpClose"));
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            var title = Say("", "SetCaptionSize", "#A8BCD2", FontWeights.Bold, new Thickness(0, 0, 8, 0));
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var organiser = new Run(by.ToUpper(Strings.Culture));
            var (before, after) = AroundName(Strings.Get("TpNoteOf"));
            title.Inlines.Add(new Run(before));
            title.Inlines.Add(organiser);
            title.Inlines.Add(new Run(after));
            if (by.Length > 0 && MayOpenEntrant(t.OwnerUserId))
                InlineLinks.Wrap(title, organiser, "TournamentOrganiser", ProfileTip(t.OwnerUserId, by), () =>
                {
                    popup.IsOpen = false;
                    OpenProfileOf(t.OwnerUserId, by);
                });
            head.Children.Add(title);
            body.Children.Add(head);
            var text = Say(note, "DialogBodySize", "#E8F0FA", margin: new Thickness(0, 8, 0, 0));
            text.TextWrapping = TextWrapping.Wrap;
            ModDialogChrome.SetTightLine(1.55, text);
            // 500 characters can be a line each: past half a window it scrolls.
            body.Children.Add(new ScrollViewer { Padding = new Thickness(0), MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = text });
            OpenTournamentPopup(popup, button);
        };
        return button;
    }

    // ---------------------------------------------------------------- small cards that open from a button

    /// <summary>A card of the page's own look under a button; <paramref name="dx"/> moves it sideways.</summary>
    private static Popup TournamentPopup(UIElement under, UIElement content, double width, Thickness padding, double dx, double dy)
    {
        var card = new Border
        {
            Padding = padding,
            CornerRadius = new CornerRadius(11),
            Background = Ink("#16263E"),
            BorderBrush = Frozen(0x47, 0x82, 0xAF, 0xFF),
            BorderThickness = new Thickness(1),
            Child = content,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 10, Direction = 270, Opacity = .6 },
        };
        if (width > 0) card.Width = TextScale.Widened(width);
        return new Popup
        {
            PlacementTarget = under,
            Placement = PlacementMode.Bottom,
            HorizontalOffset = dx,
            VerticalOffset = dy,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = card,
        };
    }

    /// <summary>Opens it, or leaves it closed when this very press is what closed it.</summary>
    private static void OpenTournamentPopup(Popup popup, UIElement owner)
    {
        if (ChromePopups.ConsumeToggleOff(owner)) return;
        ChromePopups.Track(popup, owner);
        popup.IsOpen = true;
    }

    private static Button TournamentGlyph(string glyph, double size, Action click)
    {
        var button = new Button { Content = glyph, Width = size, Height = size, Foreground = Ink("#A8BCD2"), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Tag = 6d };
        button.SetResourceReference(StyleProperty, "TournamentChip");
        button.SetResourceReference(Control.FontSizeProperty, "SetControlSize");
        button.Click += (_, _) => click();
        return button;
    }

    // ---------------------------------------------------------------- the card

    /// <summary>What the viewer has to do here, with its one primary button; the champion once it is over.</summary>
    internal FrameworkElement? BuildCallCard(TournamentDetail t, string? me)
    {
        var layout = _tournamentLayout;
        _repaintRivalOnline = null;
        var call = TournamentPage.Call(t, me);
        if (call.Champion) return BuildChampionCallCard(t, layout.Wide);
        if (string.IsNullOrEmpty(call.Kicker) && string.IsNullOrEmpty(call.Title)) return null;

        var accentText = Solid(ModAccent.TextOn(_pageAccent));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

        TextBlock? next = null;
        if (!string.IsNullOrEmpty(call.Next))
        {
            var ifYouWin = Strings.Get(TournamentPage.IsTeam(t) ? "TpIfTeamWins" : "TpIfYouWin");
            next = new TextBlock { Foreground = Ink(layout.Wide ? "#DCE7F5" : "#C3D2E5") };
            next.SetResourceReference(TextBlock.FontSizeProperty, layout.Wide ? "SetRowDescSize" : "SetControlSize");
            next.Inlines.Add(new Run(ifYouWin) { FontWeight = FontWeights.SemiBold, Foreground = accentText });
            next.Inlines.Add(new Run(call.Next));
            if (layout.Wide) next.TextWrapping = TextWrapping.Wrap;
            else
            {
                next.TextTrimming = TextTrimming.CharacterEllipsis;
                next.ToolTip = TooltipHelper.Wrap(ifYouWin + call.Next);
            }
        }

        if (!string.IsNullOrEmpty(call.Kicker))
        {
            var kicker = Say(call.Kicker, "SetCaptionSize",
                t.Status == "registration" ? ToHex(StateColors.GreenText) : ToHex(ModAccent.TextOn(_pageAccent)), FontWeights.Bold);
            if (layout.Wide || next == null)
            {
                // "TU RIVAL ABRIÓ LA SALA · SEMIFINAL" was cut mid-word in a narrow window.
                kicker.TextWrapping = TextWrapping.Wrap;
                words.Children.Add(kicker);
            }
            else
            {
                // One line for both: what happens next gives way first, and is whole on hover.
                kicker.VerticalAlignment = next.VerticalAlignment = VerticalAlignment.Bottom;
                ShrinkRow.SetShrinks(next, true);
                var line = new ShrinkRow { Gap = 10 };
                line.Children.Add(kicker);
                line.Children.Add(next);
                words.Children.Add(line);
            }
        }
        if (call.Match != null) words.Children.Add(BuildVersus(t, me, call.Match));
        else if (!string.IsNullOrEmpty(call.Title))
        {
            var title = Say(call.Title, "SetSubTitleSize", "#FFFFFF", FontWeights.SemiBold, new Thickness(0, layout.Wide ? 7 : 5, 0, 0));
            title.FontSize = layout.Wide ? 16 : 15;
            title.TextWrapping = TextWrapping.Wrap;
            // What is left out for room is a hover away: it may be why the button is not there.
            if (!string.IsNullOrEmpty(call.Sub) && (layout.Low || !layout.Wide)) title.ToolTip = TooltipHelper.Wrap(call.Sub);
            words.Children.Add(title);
        }
        if (!string.IsNullOrEmpty(call.Sub) && layout is { Wide: true, Low: false })
        {
            var sub = Say(call.Sub, "SetRowDescSize", "#C3D2E5", margin: new Thickness(0, 7, 0, 0));
            sub.TextWrapping = TextWrapping.Wrap;
            words.Children.Add(sub);
        }
        if (next != null && layout.Wide)
        {
            next.Margin = new Thickness(0, 7, 0, 0);
            words.Children.Add(next);
        }
        if (!string.IsNullOrEmpty(call.Warn)) words.Children.Add(BuildCallWarning(call.Warn, layout.Wide));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(words);
        if (BuildCallButtons(t, me, call, layout.Wide) is { } buttons)
        {
            buttons.Margin = new Thickness(16, 0, 0, 0);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(buttons, 1);
            grid.Children.Add(buttons);
        }

        var card = new Border
        {
            Padding = layout.Wide ? new Thickness(16, 14, 16, 14) : new Thickness(15, 11, 12, 12),
            CornerRadius = new CornerRadius(14),
            VerticalAlignment = VerticalAlignment.Bottom,
            BorderThickness = new Thickness(1),
            BorderBrush = AmbientRim(),
            Child = grid,
        };
        card.SetResourceReference(Border.BackgroundProperty, "GlassPanel");
        return card;
    }

    /// <summary>A team match that does not count unless both sides are placed right: in a box with
    /// room, a line without it.</summary>
    private static FrameworkElement BuildCallWarning(string text, bool wide)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        var mark = Say("!", "SetControlSize", "#F4900C", FontWeights.Bold, new Thickness(0, 0, wide ? 9 : 7, 0));
        mark.VerticalAlignment = VerticalAlignment.Top;
        line.Children.Add(mark);
        var warn = Say(text, wide ? "SetRowDescSize" : "SetControlSize", "#F5BD76");
        warn.TextWrapping = TextWrapping.Wrap;
        Grid.SetColumn(warn, 1);
        line.Children.Add(warn);
        if (!wide)
        {
            line.Margin = new Thickness(0, 8, 0, 0);
            return line;
        }
        return new Border
        {
            Margin = new Thickness(0, 7, 0, 0),
            Padding = new Thickness(10, 8, 10, 8),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Background = Frozen(0x1F, 0xF4, 0x90, 0x0C),
            BorderBrush = Frozen(0x73, 0xF4, 0x90, 0x0C),
            Child = line,
        };
    }

    /// <summary>The primary button, the second one and "Write": a column with room, a row without it.</summary>
    private FrameworkElement? BuildCallButtons(TournamentDetail t, string? me, TournamentCall call, bool wide)
    {
        var buttons = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Orientation = wide ? Orientation.Vertical : Orientation.Horizontal };
        void Add(FrameworkElement button)
        {
            if (buttons.Children.Count > 0) button.Margin = wide ? new Thickness(0, 6, 0, 0) : new Thickness(8, 0, 0, 0);
            buttons.Children.Add(button);
        }

        FrameworkElement? primary = null;
        if (call.Primary != TournamentPrimary.None)
        {
            bool delete = call.Primary == TournamentPrimary.Delete;
            var button = new Button
            {
                Content = call.PrimaryText,
                MinWidth = wide ? 156 : 136,
                Height = wide ? 52 : 40,
                Padding = wide ? new Thickness(22, 0, 22, 0) : new Thickness(18, 0, 18, 0),
                FontSize = wide ? 16 : 14.5,
                FontWeight = FontWeights.SemiBold,
                // Deleting is destructive: red, never the mod's colour, which says "go ahead".
                Foreground = delete ? Brushes.White : Solid(ModAccent.OnAccent(_pageAccent)),
                Background = delete ? Ink("#C84A4A") : Solid(_pageAccent),
                BorderBrush = delete ? Ink("#C84A4A") : Solid(_pageAccent),
                Tag = wide ? 10d : 9d,
            };
            if (!string.IsNullOrEmpty(call.Note)) button.ToolTip = TooltipHelper.Wrap(call.Note);
            button.SetResourceReference(StyleProperty, "TournamentChip");
            Spoken(button, "TournamentCall", call.PrimaryText ?? "");
            button.Click += (_, _) => RunCall(t, call.Primary, call.Match);
            // The one action of the page glows in the mod's colour (a blurred sibling, never an
            // Effect on the button's text); deleting stays plain red.
            primary = delete ? button : WithGlow(button, wide ? 10 : 9, 22, .55, _pageAccent);
        }

        Button? second = null;
        if (call.Secondary is TournamentPrimary.Enter or TournamentPrimary.MyEntry && call.Primary != call.Secondary)
            second = Secondary(Strings.Get(call.Secondary == TournamentPrimary.Enter ? "MpTournamentEnter" : "EnMyEntry"), () => RunCall(t, call.Secondary, null), wide ? 32 : 40);
        else if (call.Secondary == TournamentPrimary.Delete)
            second = Secondary(Strings.Get("TpDeleteTournament"), () => RunCall(t, TournamentPrimary.Delete, null), wide ? 32 : 40,
                ink: Ink("#F0A6A6"), rim: Frozen(0x99, 0xC8, 0x4A, 0x4A));

        var write = call.Match is { } match ? BuildWriteToRival(t, me, match, wide ? 32 : 40) : null;
        // The main one is where the eye ends: at the right of a row, on top of a column.
        if (wide && primary != null) Add(primary);
        if (!wide && write != null) Add(write);
        if (second != null) Add(second);
        if (wide && write != null) Add(write);
        if (!wide && primary != null) Add(primary);
        return buttons.Children.Count > 0 ? buttons : null;
    }

    // ---------------------------------------------------------------- the match

    /// <summary>Both sides of the viewer's match. Between equals: the photo with its badge and the name, with the
    /// rival mirrored when they face each other and in the same order when they follow.</summary>
    internal UIElement BuildVersus(TournamentDetail t, string? me, TournamentMatch m)
    {
        bool wide = _tournamentLayout.Wide;
        bool team = TournamentPage.IsTeam(t);
        var mine = TournamentPermissions.MyEntrant(t, me);
        var rival = EntrantById(t, m.Entrant1Id == mine?.Id ? m.Entrant2Id : m.Entrant1Id);
        double photo = wide ? 32 : 30, radius = team ? 9 : photo / 2;

        FrameworkElement Side(TournamentEntrant? e, bool isRival)
        {
            bool mirrored = wide && isRival;
            var fill = isRival ? EntrantDisc(e, team) : Solid(_pageAccent);
            var letter = Say(team ? EnrollView.CrestOf(e?.DisplayName) : Initial(e?.DisplayName), wide ? "SetRowDescSize" : "SetControlSize", "#FFFFFF", FontWeights.Bold);
            if (!isRival) letter.Foreground = Solid(ModAccent.OnAccent(_pageAccent));
            Ellipse? light = null;
            var disc = new Border
            {
                Width = photo,
                Height = photo,
                CornerRadius = new CornerRadius(radius),
                Background = fill,
                BorderBrush = Frozen(0x2E, 0xFF, 0xFF, 0xFF),
                BorderThickness = new Thickness(2),
                Child = LetterWithPhoto(letter, PhotoOf(e, team), photo - 4, Math.Max(0, radius - 2)),
            };

            var role = Strings.Get(isRival ? "TpRival" : team ? "TpYourTeam" : "TpYou");
            string Line(string who) => Strings.Format("TpSeedLine", who, e?.Seed?.ToString() ?? "—");
            var name = Say(e?.DisplayName ?? "", "SetSubTitleSize", "#FFFFFF", FontWeights.SemiBold);
            name.FontSize = 14;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(name);
            if (team)
            {
                var faces = BuildTeamFaces(t, e, wide ? 8 : 9);
                faces.Margin = new Thickness(0, wide ? 3 : 2, 0, 0);
                faces.HorizontalAlignment = mirrored ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                words.Children.Add(faces);
                // The faces take the line of the seed, which goes to the hover.
                words.Background = Brushes.Transparent;
                words.ToolTip = TooltipHelper.Wrap(Line(role));
            }
            else
            {
                var seed = Say(Line(role), "SetCaptionSize", "#C3D2E5", margin: new Thickness(0, wide ? 3 : 2, 0, 0));
                // "Tu equipo · semilla 1" is wider than the side on a laptop: it ended mid-word.
                seed.TextTrimming = TextTrimming.CharacterEllipsis;
                if (mirrored) seed.HorizontalAlignment = HorizontalAlignment.Right;
                words.Children.Add(seed);
                if (isRival && e?.Members?.FirstOrDefault()?.UserId is { Length: > 0 } rivalId)
                {
                    light = new Ellipse
                    {
                        Width = 11, Height = 11, Fill = Ink("#4FD68A"), Stroke = Ink("#16263B"), StrokeThickness = 2,
                        Margin = mirrored ? new Thickness(0, 0, -2, -2) : new Thickness(-2, 0, 0, -2),
                    };
                    void Paint()
                    {
                        bool online = IsOnlineNow(rivalId);
                        light.Visibility = online ? Visibility.Visible : Visibility.Collapsed;
                        seed.Text = Line(online ? Strings.Get("TpOnline") : role);
                    }
                    Paint();
                    _repaintRivalOnline = Paint;
                }
            }
            if (mirrored) name.HorizontalAlignment = HorizontalAlignment.Right;

            var badgeWidth = RankBadgeArt.WidthOn(photo);
            var badge = EntrantBadge(t, e, badgeWidth);
            double gap = wide ? 9 : 8;
            if (badge != null) gap = EntrantBadgeGap(badge, badgeWidth, gap);
            words.Margin = mirrored ? new Thickness(0, 0, gap, 0) : new Thickness(gap, 0, 0, 0);
            var face = RankedFace.Build(disc, photo, badge, badgeWidth, mirrored: mirrored, dot: light);

            var grid = new Grid();
            var order = mirrored ? new FrameworkElement[] { words, face } : new FrameworkElement[] { face, words };
            for (int i = 0; i < 2; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = ReferenceEquals(order[i], words) ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                Grid.SetColumn(order[i], i);
                grid.Children.Add(order[i]);
            }
            return grid;
        }

        if (!wide)
        {
            var line = new ShrinkRow { Gap = 13, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            var a = Side(mine, false);
            var b = Side(rival, true);
            ShrinkRow.SetShrinks(a, true);
            ShrinkRow.SetShrinks(b, true);
            line.Children.Add(a);
            line.Children.Add(Say("VS", "SetCaptionSize", "#8C9CB1", FontWeights.Bold));
            line.Children.Add(b);
            return line;
        }

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(Side(mine, false));
        var against = Say("VS", "SetControlSize", "#FFFFFF", FontWeights.Bold);
        against.HorizontalAlignment = HorizontalAlignment.Center;
        var vs = new Border
        {
            Width = 32,
            Height = 32,
            Margin = new Thickness(6, 0, 6, 0),
            CornerRadius = new CornerRadius(16),
            Background = Ink("#0F1C2E"),
            BorderBrush = Frozen(0x38, 0xFF, 0xFF, 0xFF),
            BorderThickness = new Thickness(1),
            Child = against,
        };
        Grid.SetColumn(vs, 1);
        row.Children.Add(vs);
        var other = Side(rival, true);
        Grid.SetColumn(other, 2);
        row.Children.Add(other);

        var fill = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x52, _pageAccent.R, _pageAccent.G, _pageAccent.B), 0));
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 10, 19, 33), .42));
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 10, 19, 33), .58));
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x57, 63, 106, 138), 1));
        fill.Freeze();
        return new Border
        {
            Margin = new Thickness(0, 7, 0, 0),
            Padding = new Thickness(11, 9, 11, 9),
            CornerRadius = new CornerRadius(10),
            BorderBrush = Frozen(0x1A, 0xFF, 0xFF, 0xFF),
            BorderThickness = new Thickness(1),
            Background = fill,
            Child = row,
        };
    }

    /// <summary>The players of a team in small: photo and team badge, the captain first and rimmed.</summary>
    private WrapPanel BuildTeamFaces(TournamentDetail t, TournamentEntrant? e, double gap)
    {
        var line = new WrapPanel();
        var members = TournamentPage.CaptainFirst(e);
        var width = RankBadgeArt.WidthOn(18);
        for (int i = 0; i < members.Count; i++)
        {
            var one = RankedFace.Build(BuildMemberFace(t, members[i], members[i].UserId == e!.CaptainUserId), 18, MemberBadge(t, members[i], width), width);
            one.Margin = new Thickness(0, 0, i == members.Count - 1 ? 0 : gap, 0);
            line.Children.Add(one);
        }
        return line;
    }

    private Border BuildMemberFace(TournamentDetail t, TournamentEntrantMember member, bool captain)
    {
        var tip = captain ? Strings.Format("TpMemberCaptain", member.DisplayName ?? "") : member.DisplayName ?? "";
        if (member.LadderRankTeam is > 0 && member.LadderRating is { } elo)
            tip = Strings.Format("TpMemberElo", tip, Math.Round(elo).ToString("0", Strings.Culture));
        var letter = Say(Initial(member.DisplayName), "SetTinySize", "#DCE7F5", FontWeights.Bold);
        letter.FontSize = 9;
        double rim = captain ? 1.5 : 1;
        return new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Ink("#2C4560"),
            BorderBrush = captain ? Solid(ModAccent.TextOn(_pageAccent)) : Frozen(0x2E, 0xFF, 0xFF, 0xFF),
            BorderThickness = new Thickness(rim),
            // Inside the rim: at the whole 18 the photo ran past it, and its corner was cut square.
            Child = LetterWithPhoto(letter, member.AvatarUrl, 18 - 2 * rim, 9 - rim),
            ToolTip = TooltipHelper.Wrap(tip),
        };
    }

    // ---------------------------------------------------------------- the badges

    /// <summary>
    /// A SOLO entrant's rank badge on the tournament's ladder: still, with the glow of every list's.
    /// Null for a team (its players wear theirs), for somebody still being placed (the server sends no
    /// place) and for a server that sends none.
    /// </summary>
    private FrameworkElement? EntrantBadge(TournamentDetail t, TournamentEntrant? e, double width)
        => TournamentPage.IsTeam(t) || e?.Members?.FirstOrDefault() is not { } m ? null : MemberBadge(t, m, width);

    /// <summary>One player's badge: the 1v1 one, or the double one in a team tournament. Once it is
    /// over, the server sends the rank each one ended it with, and the hover says so.</summary>
    private FrameworkElement? MemberBadge(TournamentDetail t, TournamentEntrantMember m, double width)
    {
        bool team = TournamentPage.IsTeam(t);
        int? place = team ? m.LadderRankTeam : m.LadderRank;
        if (place is not > 0) return null;
        // An older server sends the place without the ELO: the loaded table may still know it.
        var elo = m.LadderRating ?? (t.FinalBadges == true ? null : CommunityStatsView.RatingOf(_communityStats, team, m.UserId));
        var badge = team
            ? BadgeOf(TournamentLadder(t), null, null, null, place, elo)
            : BadgeOf(TournamentLadder(t), null, place, elo, null, null);
        if (badge is not { } shown) return null;
        var tip = RankBadgeTips.Text(shown, CommunityStatsView.RequiredDecided(_communityStats));
        if (t.FinalBadges == true) tip += "\n" + Strings.Get("TpBadgeFinal");
        var drawn = RankBadge.BuildFor(shown, width, "tournament-" + t.Id + "-" + m.UserId, tip,
            animated: false, halo: true);
        drawn.VerticalAlignment = VerticalAlignment.Center;
        return drawn;
    }

    /// <summary>The clearance between a badge and what stands beside it, or what its rank's
    /// ornaments need when that is more.</summary>
    private static double EntrantBadgeGap(FrameworkElement badge, double width, double gap = 8) => badge.Tag switch
    {
        RankAge age => RankBadgeArt.GapToText(age, width, gap),
        RankBadge.TeamBadgeTag team => RankBadgeArt.GapToText(team.Age, width, gap),
        _ => gap,
    };

    /// <summary>The faces with a badge in the bracket's cells: at a small zoom the badge is a speck, and
    /// the name needs its room.</summary>
    private readonly List<(Grid Face, FrameworkElement? Badge)> _cellFaces = new();

    private const double CellFaceSize = 20;
    private static readonly double CellBadgeWidth = RankBadgeArt.WidthOn(CellFaceSize);

    internal const double CellBadgesFrom = 70;

    private void ShowCellBadges()
    {
        bool drawn = _bracketZoom >= CellBadgesFrom;
        foreach (var (face, badge) in _cellFaces)
        {
            face.Width = drawn ? RankedFace.WidthOf(CellFaceSize, CellBadgeWidth) : CellFaceSize;
            if (badge != null) badge.Visibility = drawn ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>
    /// A SOLO entrant's photo with their badge on its edge. The face is as wide when that player has
    /// none yet, so the names of a list start in one line, <see cref="RankBadgeArt.GapInColumn"/> after it.
    /// </summary>
    private Grid EntrantFace(FrameworkElement photo, double size, TournamentDetail t, TournamentEntrant? e)
        => RankedFace.Build(photo, size, EntrantBadge(t, e, RankBadgeArt.WidthOn(size)), RankBadgeArt.WidthOn(size), keep: BadgeKind.Solo);

    // ---------------------------------------------------------------- the champion

    /// <summary>The champion, in gold: the cup, the photo and badge, the name, and a team's players.</summary>
    private FrameworkElement BuildChampionCallCard(TournamentDetail t, bool wide)
    {
        bool team = TournamentPage.IsTeam(t);
        var champion = EntrantById(t, t.WinnerEntrantId);
        var name = TournamentPage.NameOf(t, t.WinnerEntrantId);
        var final = t.Matches?.OrderByDescending(m => m.Round).FirstOrDefault();
        var rival = final == null ? null : final.Entrant1Id == t.WinnerEntrantId ? final.Entrant2Id : final.Entrant1Id;

        var label = Say(Strings.Get("TpChampion"), "SetCaptionSize", ToHex(StateColors.GoldText), FontWeights.Bold);
        var beat = string.IsNullOrEmpty(rival) ? null
            : Say(Strings.Format("TpBeatInFinal", TournamentPage.NameOf(t, rival)), wide ? "SetRowDescSize" : "SetControlSize", "#DCE7F5");
        if (beat != null) beat.TextTrimming = TextTrimming.CharacterEllipsis;

        double face = wide ? 30 : 26, badgeWidth = RankBadgeArt.WidthOn(face);
        var who = new ShrinkRow();
        // A team's players wear theirs under the name, so there is no badge without a photo.
        if (PhotoOf(champion, team) is { } photo || !team)
        {
            var badge = EntrantBadge(t, champion, badgeWidth);
            var disc = RankedFace.Build(BuildAvatarDisc(champion?.DisplayName ?? name, PhotoOf(champion, team), face), face, badge, badgeWidth);
            disc.Margin = new Thickness(0, 0, badge == null ? wide ? 10 : 9 : EntrantBadgeGap(badge, badgeWidth, wide ? 11 : 10), 0);
            who.Children.Add(disc);
        }
        var title = Say(name, "FontSizeHeading", "#FFFFFF", FontWeights.Bold);
        title.FontSize = wide ? 24 : 21;
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        ShrinkRow.SetShrinks(title, true);
        who.Children.Add(title);

        FrameworkElement? players = null;
        if (team && champion?.Members is { Count: > 0 })
        {
            var line = new WrapPanel();
            foreach (var member in TournamentPage.CaptainFirst(champion))
            {
                var chip = BuildMemberChip(t, champion, member, 28, 22, Tint(StateColors.Gold, .6));
                chip.Margin = new Thickness(0, 0, 5, 4);
                line.Children.Add(chip);
            }
            line.Margin = new Thickness(0, 0, 0, -4);
            players = line;
        }

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(BuildShield(Initial(name), wide ? 44 : 38, wide ? 52 : 45, wide ? 19 : 16));
        FrameworkElement words;
        if (wide)
        {
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            column.Children.Add(label);
            who.Margin = new Thickness(0, 5, 0, 0);
            column.Children.Add(who);
            if (players != null)
            {
                players.Margin = new Thickness(0, 7, 0, -3);
                column.Children.Add(players);
            }
            if (beat != null)
            {
                beat.Margin = new Thickness(0, 5, 0, 0);
                column.Children.Add(beat);
            }
            words = column;
        }
        else
        {
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            var first = new ShrinkRow { Gap = 9 };
            label.VerticalAlignment = VerticalAlignment.Bottom;
            first.Children.Add(label);
            if (beat != null)
            {
                beat.VerticalAlignment = VerticalAlignment.Bottom;
                ShrinkRow.SetShrinks(beat, true);
                first.Children.Add(beat);
            }
            column.Children.Add(first);
            who.Margin = new Thickness(0, 3, 0, 0);
            column.Children.Add(who);
            if (players == null) words = column;
            else
            {
                players.VerticalAlignment = VerticalAlignment.Center;
                var wrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                wrap.Children.Add(column);
                wrap.Children.Add(players);
                words = wrap;
            }
        }
        words.Margin = new Thickness(words.Margin.Left + (wide ? 14 : 13), words.Margin.Top, words.Margin.Right, words.Margin.Bottom);
        Grid.SetColumn(words, 1);
        row.Children.Add(words);

        return WithGlow(new Border
        {
            Padding = wide ? new Thickness(16, 14, 16, 14) : new Thickness(15, 10, 15, 10),
            CornerRadius = new CornerRadius(14),
            VerticalAlignment = VerticalAlignment.Bottom,
            BorderThickness = new Thickness(1.5),
            BorderBrush = Tint(StateColors.Gold, .85),
            Background = ChampionFill(new Point(0, 0), .4, 1.2),
            Child = row,
        }, 14, wide ? 36 : 26, wide ? .3 : .24);
    }

    /// <summary>A player of a team as a chip: the photo with the team badge and the name, "©" on the captain.</summary>
    private Border BuildMemberChip(TournamentDetail t, TournamentEntrant e, TournamentEntrantMember member, double height, double face, Brush captainRim)
    {
        bool captain = member.UserId == e.CaptainUserId;
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var width = RankBadgeArt.WidthOn(face);
        var badge = MemberBadge(t, member, width);
        line.Children.Add(RankedFace.Build(BuildAvatarDisc(member.DisplayName ?? "", member.AvatarUrl, face), face, badge, width));
        double before = badge == null ? 6 : EntrantBadgeGap(badge, width, 6);
        line.Children.Add(Say((member.DisplayName ?? "") + (captain ? " ©" : ""), "SetControlSize", "#DCE7F5", FontWeights.Medium, new Thickness(before, 0, 0, 0)));
        var plain = Frozen(0x0F, 0xFF, 0xFF, 0xFF);
        var chip = Pill(line, height, 2, 11, plain, captain ? captainRim : Frozen(0x1F, 0xFF, 0xFF, 0xFF), height / 2);
        if (!MayOpenEntrant(member.UserId)) return chip;
        AttachProfileLink(chip, member.UserId, member.DisplayName, null, member.AvatarUrl);
        chip.MouseEnter += (_, _) => chip.Background = Frozen(0x24, 0xFF, 0xFF, 0xFF);
        chip.MouseLeave += (_, _) => chip.Background = plain;
        return chip;
    }

    // ---------------------------------------------------------------- writing to the rival

    /// <summary>In the preview everybody is: there is no list of who is connected.</summary>
    private bool IsOnlineNow(string userId)
        => _demoTournaments || _globalOnlineUsers.Any(u => string.Equals(u.UserId, userId, StringComparison.Ordinal));

    /// <summary>
    /// "Write": opens Friends on the rival with the first message started, to agree when to play. In
    /// a team match it is their captain. Null without Friends (an older server) or without a rival.
    /// </summary>
    private Button? BuildWriteToRival(TournamentDetail t, string? me, TournamentMatch m, double height)
    {
        if (_social == null && !_demoTournaments) return null;
        var mine = TournamentPermissions.MyEntrant(t, me);
        var rival = EntrantById(t, m.Entrant1Id == mine?.Id ? m.Entrant2Id : m.Entrant1Id);
        if (TournamentPage.CaptainFirst(rival).FirstOrDefault() is not { UserId.Length: > 0 } who || who.UserId == me) return null;
        var name = string.IsNullOrWhiteSpace(who.DisplayName) ? rival!.DisplayName ?? "" : who.DisplayName;
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(LineIcon(WriteIcon, 15, Ink("#DCE7F5")));
        var caption = new TextBlock { Text = Strings.Get("TpWrite"), Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(caption);
        var tip = Strings.Format(TournamentPage.IsTeam(t) ? "TpWriteToCaptain" : "TpWriteTo", name);
        var button = Secondary("", () => WriteToRival(t, m, who, name), height, rim: Frozen(0x4D, 0x82, 0xAF, 0xFF));
        button.Content = line;
        button.MinWidth = 0;
        button.Padding = new Thickness(11, 0, 14, 0);
        button.ToolTip = TooltipHelper.Wrap(tip);
        Spoken(button, "TournamentWrite", tip);
        return button;
    }

    private void WriteToRival(TournamentDetail t, TournamentMatch m, TournamentEntrantMember who, string name)
    {
        var draft = Strings.Format("TpWriteDraft", t.Name, TournamentPage.RoundName(t, m.Round));
        if (_demoTournaments && _social == null) PreviewSocial();
        OpenSocial(new SocialPerson
        {
            UserId = _demoTournaments ? SampleId + name : who.UserId,
            Login = name,
            DisplayName = name,
            AvatarUrl = who.AvatarUrl,
        }, draft);
    }
}
