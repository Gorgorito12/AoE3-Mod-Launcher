using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A tile that is pressed whole, with the mouse, Enter or Space (design 169), and may hold a button of its
/// own, which is why it is not one. What rises under the pointer is the tile and not this box: the pointer on
/// its last two pixels would leave it, bring it down and enter it again without end.
/// </summary>
internal sealed class PressTile : Decorator
{
    private readonly Action _press;
    private readonly TranslateTransform _rise = new();
    private readonly UIElement _wash;
    private bool _down;

    /// <param name="wash">The light over the tile while the pointer is on it.</param>
    internal PressTile(FrameworkElement tile, UIElement wash, Action press)
    {
        (_press, _wash) = (press, wash);
        tile.RenderTransform = _rise;
        wash.Opacity = 0;
        Child = tile;
        Focusable = true;
        Cursor = Cursors.Hand;
        SetResourceReference(FocusVisualStyleProperty, "MedalTileFocusRing");
    }

    internal void Press() => _press();

    protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        Lift(true);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _down = false;
        Lift(false);
    }

    private void Lift(bool up)
    {
        if (RankBadge.ReducedEffects || !SystemParameters.ClientAreaAnimation)
        {
            _wash.BeginAnimation(OpacityProperty, null);
            _wash.Opacity = up ? 1 : 0;
            return;
        }
        var time = TimeSpan.FromMilliseconds(140);
        _rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(up ? -2 : 0, time));
        _wash.BeginAnimation(OpacityProperty, new DoubleAnimation(up ? 1 : 0, time));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _down = true;
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_down) return;
        _down = false;
        e.Handled = true;
        _press();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is not (Key.Enter or Key.Space) || !ReferenceEquals(e.OriginalSource, this)) return;
        e.Handled = true;
        _press();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer : FrameworkElementAutomationPeer, IInvokeProvider
    {
        internal Peer(PressTile owner) : base(owner) { }
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => nameof(PressTile);
        public override object GetPattern(PatternInterface pattern) => pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);
        public void Invoke() => Dispatcher.BeginInvoke(new Action(() => ((PressTile)Owner).Press()));
    }
}
