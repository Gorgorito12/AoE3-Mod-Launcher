using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The mark in the corner of a medal (design 169): an amber dot when its matches have to be recorded, a
/// green one crossed out when they count without it. What it means is written in the notice above the
/// medals, which uses the same two pictures.
/// </summary>
internal static class RecordingMark
{
    public const double Size = 22;

    private static readonly Dictionary<string, DrawingImage> Drawn = new();

    /// <param name="noteKey">What <see cref="Services.Multiplayer.MedalRecording.NoteKey"/> says of the medal.</param>
    /// <returns>Null for a medal about other medals, which no match gives.</returns>
    public static Image? Build(string? noteKey)
        => noteKey == null ? null : new Image
        {
            Source = Of(noteKey), Width = Size, Height = Size, VerticalAlignment = VerticalAlignment.Center,
            // The tile's own tooltip says the same in words, so the mark must not take the pointer from it.
            IsHitTestVisible = false,
            Tag = "RecordingMark:" + noteKey,
        };

    /// <summary>One drawing for every medal of the page: there are sixty of them.</summary>
    private static DrawingImage Of(string noteKey)
    {
        if (Drawn.TryGetValue(noteKey, out var ready)) return ready;
        bool needed = noteKey == "AchvRecordingNeeded";
        var ink = needed ? Color.FromRgb(0xF5, 0xBD, 0x76) : Color.FromRgb(0x7F, 0xE0, 0xA8);
        var brush = new SolidColorBrush(ink);
        var group = new DrawingGroup();
        using (var d = group.Open())
        {
            var middle = new Point(Size / 2, Size / 2);
            d.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xC7, 0x0A, 0x13, 0x21)), null, middle, Size / 2, Size / 2);
            d.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x80, ink.R, ink.G, ink.B)), 1), middle, Size / 2 - 0.5, Size / 2 - 0.5);
            // 12 px of a drawing made on a grid of 14.
            d.PushTransform(new TranslateTransform((Size - 12) / 2, (Size - 12) / 2));
            d.PushTransform(new ScaleTransform(12d / 14, 12d / 14));
            var pen = new Pen(brush, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            d.DrawEllipse(null, pen, new Point(7, 7), 5.6, 5.6);
            if (needed) d.DrawEllipse(brush, null, new Point(7, 7), 2.7, 2.7);
            else d.DrawLine(pen, new Point(3.1, 10.9), new Point(10.9, 3.1));
        }
        var image = new DrawingImage(group);
        image.Freeze();
        return Drawn[noteKey] = image;
    }
}
