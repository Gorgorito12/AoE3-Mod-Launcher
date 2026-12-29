using System;
using System.Windows;
using System.Windows.Controls;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The other thing a chat's panel decides: whether it follows what is being said (design 164). At its
/// end it does; whoever went up to read is not moved, and is told how many messages came meanwhile
/// (<see cref="ChatNewest"/>).
///
/// <para>Only a move of the player's changes it. Everything else that changes the height of the chat (a
/// message, a photo, a longer text, the window) puts a chat that was following back at its end, so it
/// opens there whatever happened while it was hidden.</para>
/// </summary>
internal sealed partial class ChatSelection
{
    /// <summary>This near the end the chat is at its end.</summary>
    internal const double NearTheEnd = 12;

    /// <summary>A new message came while the chat was held still.</summary>
    private bool _owesTheEnd;

    /// <summary>Where the chat is going once rows left its top: several can go before it is measured again.</summary>
    private double? _going;

    private ChatNewest? _newest;

    internal bool Following { get; private set; } = true;

    /// <summary>The messages that came while somebody was reading further up.</summary>
    internal int Unseen { get; private set; }

    private bool Held => Dragging || HasSelection;

    /// <summary>To the end of the chat, unless somebody is selecting: the text would leave from under
    /// the mouse. It goes there when the selection does.</summary>
    internal void ScrollToEnd()
    {
        Following = true;
        _owesTheEnd = Held;
        if (!_owesTheEnd)
        {
            Unseen = 0;
            _scroller.ScrollToEnd();
        }
        Tell();
    }

    /// <summary>A scroller sent to its end stays at it by itself, however much the chat grows. This is
    /// where it is now, and no further.</summary>
    private void HoldStill() => _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset);

    /// <summary>Somebody else said something. It is seen by whoever was at the end, and counted for
    /// whoever was not.</summary>
    /// <param name="counts">False for a line that is no message: who came in, who left.</param>
    internal void Arrived(bool counts = true)
    {
        if (Following && !Held)
        {
            ScrollToEnd();
            return;
        }
        if (Following) _owesTheEnd = true;
        if (counts) Unseen++;
        Tell();
    }

    /// <summary>Another conversation in the same panel: nothing of the one before stays.</summary>
    internal void StartOver()
    {
        Forget();
        Following = true;
        Unseen = 0;
        _owesTheEnd = false;
        Tell();
    }

    /// <summary>From the notice and the arrow. What was selected is let go, or it would hold the chat.</summary>
    internal void GoToNewest()
    {
        Forget();
        ScrollToEnd();
        // The button goes, and the keyboard would be left nowhere.
        if (_newest?.IsKeyboardFocusWithin == true) _panel.Focus();
    }

    /// <summary>The oldest rows go past <paramref name="keep"/>. What is being read further down stays
    /// where it is.</summary>
    internal void DropOldest(int keep)
    {
        var gone = 0.0;
        while (_panel.Children.Count > keep)
        {
            gone += _panel.Children[0].DesiredSize.Height;
            _panel.Children.RemoveAt(0);
        }
        if (gone <= 0 || (Following && !Held)) return;
        _going = Math.Max(0, (_going ?? _scroller.VerticalOffset) - gone);
        _scroller.ScrollToVerticalOffset(_going.Value);
    }

    private void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        // Every line is a text box, and each has one of these inside.
        if (e.OriginalSource != _scroller) return;
        _going = null;
        var fromEnd = _scroller.ScrollableHeight - _scroller.VerticalOffset;
        var resized = e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0;
        // Growing never takes the chat up by itself: somebody moved it as a message came.
        var moved = e.VerticalChange != 0 && (!resized || (e.VerticalChange < 0 && e.ExtentHeightChange >= 0 && e.ViewportHeightChange <= 0));
        if (moved || _scroller.ScrollableHeight <= 0) Following = fromEnd <= NearTheEnd;
        else if (resized && Following && fromEnd > .5)
        {
            if (Held) _owesTheEnd = true;
            else _scroller.ScrollToEnd();
        }
        if (Following && !_owesTheEnd) Unseen = 0;
        Tell();
    }

    private void Tell() => _newest?.Show(Unseen, up: !Following);

    /// <summary>The notice goes over the end of the list, in its own cell: it moves nothing.</summary>
    private void AddNotice()
    {
        if (_scroller.Parent is not Grid host) return;
        _newest = new ChatNewest(GoToNewest);
        Grid.SetRow(_newest, Grid.GetRow(_scroller));
        Grid.SetColumn(_newest, Grid.GetColumn(_scroller));
        Grid.SetRowSpan(_newest, Grid.GetRowSpan(_scroller));
        Grid.SetColumnSpan(_newest, Grid.GetColumnSpan(_scroller));
        host.Children.Insert(host.Children.IndexOf(_scroller) + 1, _newest);
    }
}
