using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A window comes up already painted, with a short fade.
///
/// <para>Windows shows a window the moment it is asked to, and WPF paints it some milliseconds later:
/// filmed, every first opening was a full white rectangle for 8 to 41 ms. So the window is shown
/// cloaked, which hides it from the screen and from nothing else (it is laid out, painted, activated
/// and takes the keyboard), and uncloaked once its first frame is out.</para>
///
/// <para>The fade is of the window, by Windows, and never an <c>Opacity</c> on its content, which
/// would take ClearType away from every text in it.</para>
/// </summary>
internal static class WindowEntrance
{
    internal const int FadeMs = 110;

    /// <summary>How long a window may wait for its first frame. Counted off the UI thread, so that a
    /// busy one cannot leave somebody with a window that never appears.</summary>
    internal const int LongestWaitMs = 450;

    /// <summary>Frames after the first one is drawn. WPF asks for the next frame only when the one
    /// before was taken, so the second says that the first got there.</summary>
    private const int FramesToWait = 2;

    /// <summary>Whether a window fades in or is simply there. The tests put their own answer.</summary>
    internal static Func<bool> Fades = () => !RankBadge.ReducedEffects && SystemParameters.ClientAreaAnimation;

    /// <summary>The main window is out because its tray start depends on the order of its own show
    /// (<see cref="Services.TrayStartParking"/>), and a transparent one because it draws its own shape
    /// over whatever is behind and has no white to hide.</summary>
    internal static bool Applies(bool isMainWindow, bool allowsTransparency, WindowState state)
        => !isMainWindow && !allowsTransparency && state != WindowState.Minimized;

    /// <summary>From the window's title bar when it joins the window, which is before Windows shows it.</summary>
    internal static void Attach(Window window)
    {
        if (!Applies(window is WarsOfLibertyLauncher.MainWindow, window.AllowsTransparency, window.WindowState)) return;
        var handle = new WindowInteropHelper(window).Handle;
        // Already on screen: it has nothing left to hide, and cloaking it now would be the blink.
        if (handle == IntPtr.Zero || IsWindowVisible(handle) || !Cloak(handle, true)) return;
        new Entrance(window, handle, Fades()).Start();
    }

    private sealed class Entrance(Window window, IntPtr handle, bool fade)
    {
        private readonly Stopwatch _clock = new();
        private Timer? _limit;
        private SubclassProc? _keep; // held here: Windows keeps no reference to it
        private int _frames;
        private bool _layered;
        private volatile bool _gaveUp;

        public void Start()
        {
            _limit = new Timer(_ => GiveUp(), null, LongestWaitMs, Timeout.Infinite);
            window.ContentRendered += OnContentRendered;
            window.Closed += OnClosed;
        }

        private void OnContentRendered(object? sender, EventArgs e)
        {
            window.ContentRendered -= OnContentRendered;
            if (_gaveUp) { Finish(); return; }
            if (fade) MakeSeeThrough();
            CompositionTarget.Rendering += OnFrame;
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            if (_gaveUp) { Finish(); return; }
            if (!_clock.IsRunning)
            {
                if (++_frames < FramesToWait) return;
                Cloak(handle, false);
                if (!_layered) { Finish(); return; }
                _limit?.Change(LongestWaitMs, Timeout.Infinite); // the fade gets its own
                _clock.Start();
                return;
            }

            var done = Math.Min(1, _clock.Elapsed.TotalMilliseconds / FadeMs);
            // Fast at first and slow at the end, so that it reads as quick and not as late.
            SetLayeredWindowAttributes(handle, 0, (byte)Math.Round(255 * (1 - (1 - done) * (1 - done))), LwaAlpha);
            if (done >= 1) Finish();
        }

        /// <summary>On the timer's thread: the window comes out as it is, painted or not.</summary>
        private void GiveUp()
        {
            _gaveUp = true;
            Cloak(handle, false);
            SetLayeredWindowAttributes(handle, 0, 255, LwaAlpha); // does nothing to one that is not see-through
            Services.DiagnosticLog.Write($"WindowEntrance: a window had no finished frame after {LongestWaitMs} ms and was shown as it was.");
        }

        private void MakeSeeThrough()
        {
            _keep = KeepLayered;
            if (!SetWindowSubclass(handle, _keep, SubclassId, IntPtr.Zero)) return;
            _layered = true;
            SetWindowLongPtr(handle, GwlExStyle, (IntPtr)((long)GetWindowLongPtr(handle, GwlExStyle) | ExLayered));
            if (!SetLayeredWindowAttributes(handle, 0, 0, LwaAlpha)) MakeSolid();
        }

        private void MakeSolid()
        {
            if (!_layered) return;
            _layered = false;
            RemoveWindowSubclass(handle, _keep!, SubclassId);
            SetWindowLongPtr(handle, GwlExStyle, (IntPtr)((long)GetWindowLongPtr(handle, GwlExStyle) & ~ExLayered));
        }

        /// <summary>WPF takes this style off any window that did not ask for transparency, so it is put
        /// back under it, for as long as the fade lasts.</summary>
        private IntPtr KeepLayered(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, IntPtr data)
        {
            var result = DefSubclassProc(hwnd, message, wParam, lParam);
            if (message == WmStyleChanging && (int)wParam == GwlExStyle)
                Marshal.WriteInt32(lParam, 4, Marshal.ReadInt32(lParam, 4) | (int)ExLayered);
            else if (message == WmNcDestroy)
                RemoveWindowSubclass(hwnd, _keep!, id);
            return result;
        }

        private void Finish()
        {
            CompositionTarget.Rendering -= OnFrame;
            window.ContentRendered -= OnContentRendered;
            window.Closed -= OnClosed;
            _limit?.Dispose();
            MakeSolid();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            _layered = false; // the window is gone: there is no style to put back
            Finish();
        }
    }

    private static bool Cloak(IntPtr handle, bool on)
    {
        var value = on ? 1 : 0;
        return DwmSetWindowAttribute(handle, DwmwaCloak, ref value, sizeof(int)) == 0;
    }

    private const int DwmwaCloak = 13, GwlExStyle = -20, WmStyleChanging = 0x007C, WmNcDestroy = 0x0082;
    private static readonly UIntPtr SubclassId = (UIntPtr)1;
    private const long ExLayered = 0x80000;
    private const uint LwaAlpha = 0x2;

    private delegate IntPtr SubclassProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, IntPtr data);

    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, IntPtr data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id);
    [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
