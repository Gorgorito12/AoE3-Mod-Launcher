using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// Keeps a test launcher out of the way of whoever is working on this PC: every window it opens is
/// born on the test monitor behind all the others, is never activated, has no taskbar button and
/// does not hear the real mouse. The testbed is not affected: it presses through UI Automation and
/// photographs with PrintWindow, and both work on a covered window that has no focus.
///
/// <para>Harness only (<see cref="HarnessMode"/>), and only when the testbed names the monitor in
/// <see cref="Variable"/>: a published launcher ignores it.</para>
///
/// <para>Windows' own hooks and not WPF's events, because a menu, a list or a tooltip is a top-level
/// window too and WPF announces none of them; and before the window exists, because moving it
/// afterwards leaves the blink in the middle of the other person's work that this is here to end.</para>
/// </summary>
internal static class HarnessHandsOff
{
    /// <summary>"left,top,right,bottom" of the test monitor's work area, in its own pixels.</summary>
    public const string Variable = "AOE3ML_HANDS_OFF";

    /// <summary>"1": in sight, over the other windows of that monitor, for what only a screen shows (how a
    /// window comes up). Everything else stays: no focus, no mouse, no other monitor.</summary>
    public const string InSightVariable = "AOE3ML_IN_SIGHT";

    internal readonly record struct Area(int Left, int Top, int Right, int Bottom);

    /// <summary>Null means the windows behave as a player's do.</summary>
    internal static Area? Parse(bool active, string? value)
    {
        if (!active || string.IsNullOrWhiteSpace(value)) return null;
        var parts = value.Split(',');
        if (parts.Length != 4) return null;
        var n = new int[4];
        for (var i = 0; i < 4; i++)
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return null;
        return n[2] > n[0] && n[3] > n[1] ? new Area(n[0], n[1], n[2], n[3]) : null;
    }

    /// <summary>A window parked off every monitor (the tray start) or minimized is where it should be.</summary>
    private const int Parked = -4000;

    /// <summary>Where a window that asks for this spot goes: inside the area, by its top left corner
    /// when it is larger than the area.</summary>
    internal static (int X, int Y) Keep(int x, int y, int width, int height, Area area)
    {
        if (x != UseDefault && (x <= Parked || y <= Parked)) return (x, y);
        if (x == UseDefault) return (area.Left, area.Top);
        return (Math.Max(area.Left, Math.Min(x, area.Right - width)), Math.Max(area.Top, Math.Min(y, area.Bottom - height)));
    }

    /// <summary>The extended style a window ends up with: no taskbar button, no Alt+Tab, not on top.</summary>
    internal static int StyleOf(int asked, bool inSight = false)
        => inSight ? asked | ExTopmost : (asked & ~(ExAppWindow | ExTopmost)) | ExNoActivate;

    private const int UseDefault = unchecked((int)0x80000000);
    private const int ExAppWindow = 0x40000, ExTopmost = 0x8, ExNoActivate = 0x08000000;
    private const int GwlExStyle = -20, GwlWndProc = -4;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoZOrder = 0x4, SwpNoActivate = 0x10;

    private static Area s_area;
    private static IntPtr s_creating;
    private static bool s_lowering, s_inSight;
    private static readonly HookProc s_cbt = OnCbt, s_mouse = OnMouse, s_sent = OnSent;
    private static readonly WndProc s_proc = OnMessage;
    private static readonly Dictionary<IntPtr, IntPtr> s_before = new();

    /// <summary>A preview that waits for the window to come to the front would wait for ever: in this mode it
    /// never does.</summary>
    internal static bool On { get; private set; }

    /// <summary>On the thread that makes the windows, before the first one.</summary>
    public static void StartIfAsked()
    {
        if (Parse(HarnessMode.Active, Environment.GetEnvironmentVariable(Variable)) is not { } area) return;
        s_area = area;
        s_inSight = Environment.GetEnvironmentVariable(InSightVariable) == "1";
        On = true;
        var thread = GetCurrentThreadId();
        var ok = SetWindowsHookEx(5, s_cbt, IntPtr.Zero, thread) != IntPtr.Zero      // WH_CBT
              && SetWindowsHookEx(7, s_mouse, IntPtr.Zero, thread) != IntPtr.Zero;   // WH_MOUSE
        DiagnosticLog.Write(ok
            ? $"HARNESS hands off: windows stay behind, inside {area.Left},{area.Top} - {area.Right},{area.Bottom}."
            : $"HARNESS hands off FAILED: error {Marshal.GetLastWin32Error()}.");
    }

    private static IntPtr OnCbt(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code == 5) return (IntPtr)1; // HCBT_ACTIVATE, refused
        if (code == 3)                   // HCBT_CREATEWND
        {
            var create = Marshal.PtrToStructure<CbtCreate>(lParam);
            var asked = Marshal.PtrToStructure<CreateStruct>(create.Create);
            if ((asked.Style & 0x40000000) == 0 && asked.Parent != (IntPtr)(-3) && !IsInputMethod(wParam)) // WS_CHILD, HWND_MESSAGE
            {
                (asked.X, asked.Y) = Keep(asked.X, asked.Y, asked.Width == UseDefault ? 0 : asked.Width,
                    asked.Height == UseDefault ? 0 : asked.Height, s_area);
                Marshal.StructureToPtr(asked, create.Create, false);
                create.InsertAfter = (IntPtr)(s_inSight ? 0 : 1); // HWND_TOP, HWND_BOTTOM
                Marshal.StructureToPtr(create, lParam, false);
                // WPF puts its own procedure in with the window's first message and drops whatever was
                // there, so ours goes in at WM_CREATE, once WPF's is in place.
                s_creating = SetWindowsHookEx(4, s_sent, IntPtr.Zero, GetCurrentThreadId()); // WH_CALLWNDPROC
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    private static IntPtr OnSent(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var sent = Marshal.PtrToStructure<Sent>(lParam);
            if (sent.Message == 0x0001 && s_creating != IntPtr.Zero) // WM_CREATE
            {
                UnhookWindowsHookEx(s_creating);
                s_creating = IntPtr.Zero;
                Lower(sent.Window);
                s_before[sent.Window] = SetWindowLongPtr(sent.Window, GwlWndProc, Marshal.GetFunctionPointerForDelegate(s_proc));
                SetWindowLongPtr(sent.Window, GwlExStyle, (IntPtr)StyleOf((int)GetWindowLongPtr(sent.Window, GwlExStyle), s_inSight));
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    private static IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        => code >= 0 ? (IntPtr)1 : CallNextHookEx(IntPtr.Zero, code, wParam, lParam);

    private static IntPtr OnMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (!s_before.TryGetValue(window, out var before)) return DefWindowProc(window, message, wParam, lParam);
        switch (message)
        {
            case 0x0018 when wParam != IntPtr.Zero: // WM_SHOWWINDOW
                Lower(window);
                break;
            case 0x0021: // WM_MOUSEACTIVATE
                return (IntPtr)4; // MA_NOACTIVATEANDEAT
            case 0x007C when (int)wParam == GwlExStyle: // WM_STYLECHANGING: WPF writes its own idea of them again
                Marshal.WriteInt32(lParam, 4, StyleOf(Marshal.ReadInt32(lParam, 4), s_inSight));
                break;
            case 0x0046: // WM_WINDOWPOSCHANGING
                var pos = Marshal.PtrToStructure<WindowPos>(lParam);
                pos.Flags |= s_lowering || s_inSight ? SwpNoActivate : SwpNoZOrder | SwpNoActivate;
                if ((pos.Flags & SwpNoMove) == 0)
                {
                    int w = pos.Width, h = pos.Height;
                    if ((pos.Flags & SwpNoSize) != 0 && GetWindowRect(window, out var now))
                        (w, h) = (now.Right - now.Left, now.Bottom - now.Top);
                    // A maximized window hangs over the edges on purpose.
                    if (!IsZoomed(window)) (pos.X, pos.Y) = Keep(pos.X, pos.Y, w, h, s_area);
                }
                Marshal.StructureToPtr(pos, lParam, false);
                break;
            case 0x0082: // WM_NCDESTROY
                s_before.Remove(window);
                SetWindowLongPtr(window, GwlWndProc, before);
                break;
        }
        return CallWindowProc(before, window, message, wParam, lParam);
    }

    /// <summary>A notice and the rival-found window ask to be over everything, and no change of style
    /// takes that back: only a place among the ordinary windows does.</summary>
    private static void Lower(IntPtr window)
    {
        if (s_inSight)
        {
            SetWindowPos(window, (IntPtr)(-1), 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate); // HWND_TOPMOST
            return;
        }
        if (((int)GetWindowLongPtr(window, GwlExStyle) & ExTopmost) == 0) return;
        s_lowering = true;
        SetWindowPos(window, (IntPtr)(-2), 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate); // HWND_NOTOPMOST
        SetWindowPos(window, (IntPtr)1, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate);    // HWND_BOTTOM
        s_lowering = false;
    }

    private static bool IsInputMethod(IntPtr window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return new[] { "IME", "MSCTFIME UI" }.Contains(name.ToString());
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    private delegate IntPtr WndProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct CbtCreate { public IntPtr Create; public IntPtr InsertAfter; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CreateStruct
    {
        public IntPtr Params, Instance, Menu, Parent;
        public int Height, Width, Y, X, Style;
        public IntPtr Name, Class;
        public int ExStyle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Sent { public IntPtr LParam, WParam; public uint Message; public IntPtr Window; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos { public IntPtr Window, InsertAfter; public int X, Y, Width, Height; public uint Flags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Box { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int kind, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")] private static extern IntPtr CallWindowProc(IntPtr before, IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}
