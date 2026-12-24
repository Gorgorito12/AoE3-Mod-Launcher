using System.Windows;
using System.Windows.Controls;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A button that is its content on a rounded face, with a light wash under the pointer. The corner is a
/// property because the Statistics page (design 144) has the same button at five roundings: a tile, a
/// card, a flag, a row, a capsule. Its look is the style <c>StatsSoft</c>.
/// </summary>
public sealed class SoftButton : Button
{
    public static readonly DependencyProperty CornerProperty = DependencyProperty.Register(
        nameof(Corner), typeof(CornerRadius), typeof(SoftButton), new FrameworkPropertyMetadata(new CornerRadius(7)));

    public CornerRadius Corner
    {
        get => (CornerRadius)GetValue(CornerProperty);
        set => SetValue(CornerProperty, value);
    }
}
