using System.Windows;
using System.Windows.Input;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>The two ways back that every browser has: Alt + ← and the mouse's back button.</summary>
internal static class ReturnKeys
{
    /// <param name="back">Goes back, and says whether there was anywhere to go: if not, the press is left
    /// to whoever else wants it.</param>
    internal static void Attach(Window window, Func<bool> back)
    {
        window.PreviewKeyDown += (_, e) =>
        {
            // With Alt down Windows sends the key as one of its own.
            if (e.Key == Key.System && e.SystemKey == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt && back()) e.Handled = true;
        };
        window.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.XButton1 && back()) e.Handled = true;
        };
    }
}
