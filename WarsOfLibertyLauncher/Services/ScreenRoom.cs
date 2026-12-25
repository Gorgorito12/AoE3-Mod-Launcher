using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// How much room a window that is about to open really has, in WPF units.
///
/// <para><c>SystemParameters.WorkArea</c> is the PRIMARY monitor's, and a dialog opens over the
/// launcher, which may be on another: a 768-line laptop beside a big primary screen was told it had
/// room for a window taller than itself, with its buttons under the taskbar. It also throws on some
/// RDP displays, and most of the windows asking had no guard.</para>
/// </summary>
internal static class ScreenRoom
{
    /// <summary>Harness only: <c>1366x728</c> makes every window believe that is the screen, so the
    /// testbed can open a laptop's layout on a 4K monitor.</summary>
    public const string Variable = "AOE3ML_WORKAREA";

    /// <summary>What a dialog leaves free above and below itself on a screen it fills.</summary>
    public const double DialogMargin = 16;

    /// <summary>The work area of the monitor the launcher is on.</summary>
    public static Size WorkArea()
    {
        if (HarnessMode.Active && Parse(Environment.GetEnvironmentVariable(Variable)) is { } pretend) return pretend;
        try
        {
            if (Application.Current?.MainWindow is { } main
                && new WindowInteropHelper(main).Handle is var handle && handle != IntPtr.Zero)
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                var scale = VisualTreeHelper.GetDpi(main).DpiScaleY;
                if (scale > 0 && GetMonitorInfo(MonitorFromWindow(handle, NearestMonitor), ref info))
                {
                    var room = new Size((info.Work.Right - info.Work.Left) / scale, (info.Work.Bottom - info.Work.Top) / scale);
                    if (room.Width > 200 && room.Height > 200) return room;
                }
            }
            return SystemParameters.WorkArea.Size;
        }
        catch
        {
            // No screen to ask: a size every supported one has, rather than a window that does not open.
            return new Size(1366, 728);
        }
    }

    /// <summary>The tallest a dialog may be: past this its form scrolls and its buttons stay put.</summary>
    public static double DialogHeight() => DialogHeight(WorkArea());

    internal static double DialogHeight(Size workArea) => Math.Max(320, workArea.Height - 2 * DialogMargin);

    internal static Size? Parse(string? value)
    {
        var parts = value?.Split('x', 'X');
        return parts is { Length: 2 }
               && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
               && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var height)
               && width > 200 && height > 200
            ? new Size(width, height)
            : null;
    }

    private const uint NearestMonitor = 2;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Edges Monitor; public Edges Work; public int Flags; }
}
