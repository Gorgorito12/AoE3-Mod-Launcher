using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// What a button that holds a badge is made with. Rounding leaves its content a fraction short of room at
/// some scales, and WPF then cuts it to its box, with the crown and the laurel that a badge paints past its
/// own (<see cref="RankBadgeArt"/>).
/// </summary>
internal sealed class UnclippedPresenter : ContentPresenter
{
    protected override Geometry? GetLayoutClip(Size layoutSlotSize) => null;
}
