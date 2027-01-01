using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The notice at the foot of the Achievements card (design 159): medals are only won in multiplayer, from
/// a room of the launcher, and most of them need the recording. "What counts" opens the detail. Only on
/// the player's own profile.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>"What counts" is open. Closed again each time the profile opens.</summary>
    private bool _medalNoticeOpen;

    private FrameworkElement BuildMedalNotice(AchievementsResponse r)
    {
        // Filled in place: drawing the page again would build every medal for one press.
        var slot = new Grid { Tag = "MedalNotice" };
        void Fill()
        {
            slot.Children.Clear();
            var read = _config?.MedalNoticeRead == true;
            slot.Children.Add(MedalNoticeCard(r, read, () =>
            {
                _medalNoticeOpen = !_medalNoticeOpen;
                if (_config is { MedalNoticeRead: false })
                {
                    _config.MedalNoticeRead = true;
                    try { _config.Save(); }
                    catch (Exception ex) { DiagnosticLog.Write($"Achievements: saving the notice: {ex.Message}"); }
                }
                Fill();
            }));
            // Off for good once it was opened: whoever read it is not called again.
            if (!read && RankBadge.AnimationsEnabled) slot.Children.Add(new BorderLights(10.5));
        }
        Fill();
        return slot;
    }

    private Border MedalNoticeCard(AchievementsResponse r, bool read, Action press)
    {
        var words = new StackPanel { Margin = new Thickness(13, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center };
        var title = Amber(Strings.Get("MedalNoticeTitle"), "MpRoomNameSize", "#FFE3BC", FontWeights.SemiBold);
        words.Children.Add(title);
        words.Children.Add(MedalMarks(r));

        var top = new Grid();
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        top.Children.Add(new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = Solid("#F5BD76"), VerticalAlignment = VerticalAlignment.Center,
            Child = new Viewbox
            {
                Width = 22, Height = 22,
                Child = new Canvas { Width = 18, Height = 18, Children = { new Path
                {
                    Data = Geometry.Parse("M4.1,6 a2.6,2.6 0 1 0 5.2,0 a2.6,2.6 0 1 0 -5.2,0 M2,14.6 c.5,-2.7 2.3,-4.1 4.7,-4.1 s4.2,1.4 4.7,4.1 M11.6,3.6 a2.5,2.5 0 0 1 0,4.8 M13.4,10.9 c1.5,.5 2.4,1.8 2.7,3.7"),
                    Stroke = Solid("#2A1B08"), StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                } } },
            },
        });
        top.Children.Add(WithColumn(words, 1));

        var caption = new StackPanel { Orientation = Orientation.Horizontal };
        caption.Children.Add(new TextBlock { Text = Strings.Get(_medalNoticeOpen ? "MedalNoticeHide" : "MedalNoticeOpen"), VerticalAlignment = VerticalAlignment.Center });
        caption.Children.Add(new Path
        {
            Data = Geometry.Parse("M1,1 L4.5,4.5 L8,1"), Stroke = Solid("#FFE3BC"), StrokeThickness = 1.6, Width = 9, Height = 6, Margin = new Thickness(8, 1, 0, 0),
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _medalNoticeOpen ? new RotateTransform(180) : Transform.Identity,
        });
        var button = new Button { Content = caption, Tag = "MedalNoticeButton", VerticalAlignment = VerticalAlignment.Center, Foreground = Solid("#FFE3BC"), BorderBrush = Solid("#99F5BD76") };
        button.SetResourceReference(Control.BackgroundProperty, "ProfileRowFill");
        button.SetResourceReference(StyleProperty, "RoomSmallButton");
        button.SetResourceReference(FontSizeProperty, "StatsBodySize");
        System.Windows.Automation.AutomationProperties.SetName(button, Strings.Get(_medalNoticeOpen ? "MedalNoticeHide" : "MedalNoticeOpen"));
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, "MedalNoticeButton");
        button.Click += (_, _) => press();
        top.Children.Add(WithColumn(button, 2));

        var all = new StackPanel();
        all.Children.Add(top);
        if (_medalNoticeOpen) all.Children.Add(MedalNoticeDetail(r));

        var ground = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        ground.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#3DF5BD76"), 0));
        ground.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#17F5BD76"), 0.7));
        return new Border
        {
            Child = all, Padding = new Thickness(13, 11, 13, 11), CornerRadius = new CornerRadius(11), Background = ground, BorderThickness = new Thickness(1),
            // With Windows' animations off nothing runs along it, so it is a little lighter instead.
            BorderBrush = Solid(read || RankBadge.AnimationsEnabled ? "#8CF5BD76" : "#D9FFCD8C"),
        };
    }

    /// <summary>The two marks of the medals under it, each with how many there are.</summary>
    private static FrameworkElement MedalMarks(AchievementsResponse r)
    {
        var (needed, free) = MedalRecording.Count(r);
        // What is between them is the margin of each, taken back at the end of the line and of the block.
        var row = new WrapPanel { Margin = new Thickness(0, 4, -20, -6), Tag = "MedalMarks" };
        foreach (var (key, words, count) in new[] { ("AchvRecordingNeeded", "MedalNeed", needed), ("AchvNoRecordingNeeded", "MedalFree", free) })
        {
            if (count == 0) continue;
            var entry = new Grid { Margin = new Thickness(0, 0, 20, 6) };
            entry.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            entry.ColumnDefinitions.Add(new ColumnDefinition());
            entry.Children.Add(RecordingMark.Build(key)!);
            var text = Amber(Strings.Format(words + (count == 1 ? "One" : "Count"), count), "StatsBodySize", "#E4EBF5", FontWeights.Normal);
            text.Margin = new Thickness(7, 0, 0, 0);
            text.VerticalAlignment = VerticalAlignment.Center;
            entry.Children.Add(WithColumn(text, 1));
            row.Children.Add(entry);
        }
        return row;
    }

    /// <summary>What counts, what does not, the recording, and which medals do without it: four side by
    /// side in a big window, two and two in the usual one, one under another in the narrow one.</summary>
    private FrameworkElement MedalNoticeDetail(AchievementsResponse r)
    {
        var parts = new System.Collections.Generic.List<(string Title, string Body)>
        {
            (Strings.Get("MedalCountsTitle"), Strings.Get("MedalCountsBody")),
            (Strings.Get("MedalNotTitle"), Strings.Get("MedalNotBody")),
            (Strings.Get("MedalRecordingTitle"), Strings.Get("MedalRecordingBody")),
        };
        var names = MedalRecording.NamesWithout(r);
        if (names.Count > 0)
            parts.Add((Strings.Format("MedalWithoutTitle", names.Count, r.Total),
                (names.Count == 1 ? names[0] : Strings.Format("MedalListLast", string.Join(", ", names.SkipLast(1)), names[^1])) + "."));

        var shape = ShapeOfProfile();
        int columns = shape.OneColumn ? 1 : shape.Wide ? parts.Count : 2;
        // 49 in, under the words and not under the circle.
        var grid = new Grid { Margin = new Thickness(49, 14, 0, 3), Tag = "MedalNoticeDetail" };
        for (int i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < parts.Count; i++)
        {
            int row = i / columns, column = i % columns;
            if (column == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var part = new StackPanel { Margin = new Thickness(0, row == 0 ? 0 : 14, column == columns - 1 ? 0 : 32, 0) };
            part.Children.Add(Amber(parts[i].Title, "StatsBodySize", "#F0F5FB", FontWeights.SemiBold));
            var body = Amber(parts[i].Body, "StatsBodySize", "#C3D2E5", FontWeights.Normal);
            body.Margin = new Thickness(0, 3, 0, 0);
            part.Children.Add(body);
            Grid.SetRow(part, row);
            Grid.SetColumn(part, column);
            grid.Children.Add(part);
        }
        return grid;
    }

    private static TextBlock Amber(string text, string size, string ink, FontWeight weight)
    {
        var block = StatsText(text, size, "StatsStrong", weight);
        block.Foreground = Solid(ink);
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }
}
