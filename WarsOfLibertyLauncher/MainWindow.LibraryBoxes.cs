using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>"MULTIPLAYER" under a mod's buttons (design 168 H): its rooms, a tournament of it and the
/// player's medals. What each says is <see cref="LibraryBoxesView"/>'s.</summary>
public partial class MainWindow
{
    private string? _libraryBoxesKey, _libraryBoxesAskedFor;

    private void WireLibraryBoxes() => MultiplayerView.LibraryBoxesChanged += () =>
    {
        // Signed in with the Library in front: that is when its page can be read.
        if (_activeTopTab == TopTab.Play && _libraryBoxesAskedFor == null) AskLibraryBoxes();
        RefreshLibraryBoxes();
    };

    /// <summary>The Library was opened, or another mod chosen in it.</summary>
    private void AskLibraryBoxes()
    {
        if (!MultiplayerView.IsSignedIn) return;
        _libraryBoxesAskedFor = _updateService.Profile.Id;
        MultiplayerView.AskRoomsForLibrary();
    }

    private void RefreshLibraryBoxes()
    {
        if (LibraryBoxesHost == null || _updateService == null) return;
        var mod = _updateService.Profile;
        var boxes = MultiplayerView.LibraryBoxesOf(mod.Id);
        var key = string.Join("|", boxes.Select(b => b.ToString()).Prepend(mod.Id + Strings.Language));
        if (key == _libraryBoxesKey) return;
        _libraryBoxesKey = key;
        LibraryBoxesCaption.Text = Strings.Get("LibBoxesTitle");
        LibraryBoxesRow.Children.Clear();
        // Thirds, also with one or two: a box is as wide wherever it is read.
        for (int i = 0; i < boxes.Count; i++)
        {
            var box = BuildLibraryBox(boxes[i], mod);
            Grid.SetColumn(box, i * 2);
            LibraryBoxesRow.Children.Add(box);
        }
        LibraryBoxesHost.Visibility = boxes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Button BuildLibraryBox(LibraryBox box, Models.ModProfile mod)
    {
        var line = new Grid();
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        line.Children.Add(new Ellipse
        {
            Width = 8, Height = 8, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
            Fill = Ink(box.Kind switch { LibraryBoxKind.Rooms => "#4FD68A", LibraryBoxKind.Tournament => "#E8C46A", _ => "#8CBCF5" }),
        });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(words, 1);
        words.Children.Add(Say(box.Title, "LibBoxTitleSize", "#FFFFFF", FontWeights.SemiBold));
        words.Children.Add(Say(box.Sub, "LibBoxNoteSize", "#C3D2E5", FontWeights.Normal));
        line.Children.Add(words);
        var chevron = new Path
        {
            Width = 5, Height = 9, Stretch = Stretch.Uniform, Margin = new Thickness(12, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center,
            Data = Geometry.Parse("M0,0 L5,5 0,10"), Stroke = Ink("#A8BCD2"), StrokeThickness = 1.45,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
        Grid.SetColumn(chevron, 2);
        line.Children.Add(chevron);

        var button = new Button { Content = line };
        button.SetResourceReference(StyleProperty, "LibraryBoxButton");
        AutomationProperties.SetAutomationId(button, "Library:Box:" + box.Kind);
        AutomationProperties.SetName(button, box.Title + ". " + box.Sub);
        button.Click += (_, _) => MultiplayerView.OpenLibraryBox(box, mod);
        return button;

        static Brush Ink(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        static TextBlock Say(string text, string size, string ink, FontWeight weight)
        {
            var said = new TextBlock { Text = text, FontWeight = weight, Foreground = Ink(ink), TextTrimming = TextTrimming.CharacterEllipsis };
            said.SetResourceReference(TextBlock.FontSizeProperty, size);
            return said;
        }
    }
}
