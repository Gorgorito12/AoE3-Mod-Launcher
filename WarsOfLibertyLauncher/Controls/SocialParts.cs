using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>What a person is drawn with in the Friends window and in the invite list (design 141):
/// the photo with where they are, the badge, the drawn icons and the short buttons.</summary>
internal static class SocialParts
{
    // One open stroke each, in a 20 x 20 box, as the notices' pictograms (Styles/Toasts.xaml).
    internal const string SearchIcon = "M9 3.5a5.5 5.5 0 1 0 0 11a5.5 5.5 0 0 0 0-11M13.2 13.2l3.6 3.6";
    internal const string ClearIcon = "M5 5l10 10M15 5L5 15";
    internal const string ChevronIcon = "M5.5 8l4.5 4.5L14.5 8";
    internal const string CheckIcon = "M4.5 10.5l3.8 3.8 7.2-8.3";
    internal const string BackIcon = "M12 4.5L6.5 10l5.5 5.5";
    internal const string BellIcon = "M10 3.2a4.3 4.3 0 0 0-4.3 4.3c0 4-1.7 5.3-1.7 5.3h12s-1.7-1.3-1.7-5.3A4.3 4.3 0 0 0 10 3.2M8.5 15.3a1.6 1.6 0 0 0 3 0";
    internal const string PersonIcon = "M10 3.8a3.1 3.1 0 1 0 0 6.2a3.1 3.1 0 0 0 0-6.2M4 16.5c.6-3 3-4.4 6-4.4s5.4 1.4 6 4.4";
    internal const string MoreIcon = "M4.5 10v.01M10 10v.01M15.5 10v.01";
    internal const string AddPersonIcon = "M8 4.2a2.7 2.7 0 1 0 0 5.4a2.7 2.7 0 0 0 0-5.4M2.8 15.8c.5-2.7 2.6-3.9 5.2-3.9s4.7 1.2 5.2 3.9M15.8 6.6v4.8M13.4 9h4.8";

    /// <summary>The gear of the Library and of Settings (their own glyph).</summary>
    internal static TextBlock Gear(double size, string color) => new()
    {
        Text = "\uE713", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size, Foreground = Hex(color),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    private static readonly Dictionary<string, SolidColorBrush> Known = new();

    internal static SolidColorBrush Hex(string hex)
    {
        if (Known.TryGetValue(hex, out var known)) return known;
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return Known[hex] = brush;
    }

    /// <summary>Where somebody is, as a colour: playing and in a room as in the players panel, connected
    /// in green, away in grey.</summary>
    internal static Brush DotOf(PlayerPresence? presence, bool blocked) => Hex(blocked ? "#E5646C" : presence switch
    {
        null => "#64748B",
        { InGame: true } => "#3B82F6",
        { InRoom: true } => "#F4900C",
        _ => "#4FD68A",
    });

    internal static FrameworkElement Icon(string data, double size, string stroke, double thickness)
        => Drawn(data, size, thickness, path => path.Stroke = Hex(stroke));

    /// <summary>The same, in whatever colour the control's own states give its text.</summary>
    internal static FrameworkElement Icon(string data, double size, Control colourOf, double thickness)
        => Drawn(data, size, thickness, path => path.SetBinding(Shape.StrokeProperty, new Binding(nameof(Control.Foreground)) { Source = colourOf }));

    private static FrameworkElement Drawn(string data, double size, double thickness, Action<Path> colour)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data), StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
        colour(path);
        var canvas = new Canvas { Width = 20, Height = 20 };
        canvas.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    }

    /// <summary>
    /// A person as every list of Friends draws them: the photo, the badge on its edge and where they
    /// are (<see cref="RankedFace"/>). With no badge known there is nothing, not a hole: the name comes
    /// closer.
    /// </summary>
    /// <param name="dot">Where they are; null draws none.</param>
    /// <param name="ring">The colour behind, which cuts the dot out of the photo.</param>
    /// <param name="words">What stands at its right; it takes the gap, wider where the badge's own
    /// ornaments would touch the text.</param>
    internal static Grid Face(SocialPerson person, (double Avatar, double Dot, double Gap) size, Brush? dot, string ring,
        ShownBadge? badge, string? tip, FrameworkElement words)
    {
        var width = RankBadgeArt.WidthOn(size.Avatar);
        words.Margin = new Thickness(RankedFace.GapAfter(badge, width, size.Gap), words.Margin.Top, words.Margin.Right, words.Margin.Bottom);
        return RankedFace.Build(MultiplayerTab.BuildAvatarDisc(MessagesView.NameOf(person), person.AvatarUrl, size.Avatar), size.Avatar,
            badge is { } shown ? RankBadge.BuildFor(shown, width, person.UserId, tip, animated: false, halo: true) : null, width,
            dot: dot == null ? null : new Ellipse { Width = size.Dot, Height = size.Dot, Fill = dot, Stroke = Hex(ring), StrokeThickness = 2 });
    }

    internal static TextBlock Text(string text, string sizeKey, string colour, bool strong = false)
    {
        var t = new TextBlock { Text = text, Foreground = Hex(colour), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (strong) t.FontWeight = FontWeights.SemiBold;
        t.SetResourceReference(TextBlock.FontSizeProperty, sizeKey);
        return t;
    }

    internal static TextBlock Serif(string text, string sizeKey, string colour = "#FFFFFF")
    {
        var t = Text(text, sizeKey, colour);
        t.FontWeight = FontWeights.Bold;
        t.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        return t;
    }

    /// <summary>"Already called": a tick and the word, where the button was.</summary>
    internal static StackPanel Done(string textKey, double icon = 13, string sizeKey = "SetControlSize")
    {
        var done = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        done.Children.Add(Icon(CheckIcon, icon, "#7FE0A8", 2.2));
        var word = Text(Strings.Get(textKey), sizeKey, "#7FE0A8", strong: true);
        word.Margin = new Thickness(5, 0, 0, 0);
        done.Children.Add(word);
        return done;
    }

    /// <summary>A button of the friends: green only to enter a room, blue for the one thing asked of the
    /// player, dark for the rest, with the notices' own colours.</summary>
    internal static Button ActionButton(PersonAction action, SocialPerson person, string words, double height, double pad, string sizeKey)
    {
        var b = new Button { Content = words, Height = height, MinWidth = 0, Padding = new Thickness(pad, 0, pad, 0), VerticalAlignment = VerticalAlignment.Center };
        b.SetResourceReference(FrameworkElement.StyleProperty, StyleOf(action));
        b.SetResourceReference(Control.FontSizeProperty, sizeKey);
        AutomationProperties.SetName(b, $"{words} \u00B7 {MessagesView.NameOf(person)}");
        AutomationProperties.SetAutomationId(b, $"{action}:{person.UserId}");
        return b;
    }

    internal static string StyleOf(PersonAction action) => action switch
    {
        PersonAction.JoinRoom => "ToastButtonJoin",
        PersonAction.Accept => "ToastButtonAction",
        _ => "ToastButtonSolid",
    };
}
