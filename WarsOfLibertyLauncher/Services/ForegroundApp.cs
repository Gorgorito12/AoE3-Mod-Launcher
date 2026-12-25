using System.Runtime.InteropServices;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// Whether the player is in the launcher: the window Windows has in front is one of its own.
///
/// <para>Not <c>Window.IsActive</c>. That one is about the launcher's own thread: a window that opened
/// behind another program (Windows refuses to bring it forward) says it is active and goes on saying it
/// until somebody clicks it and leaves.</para>
/// </summary>
internal static class ForegroundApp
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    internal static bool IsThisLauncher()
    {
        IntPtr front = GetForegroundWindow();
        if (front == IntPtr.Zero) return false;
        GetWindowThreadProcessId(front, out uint owner);
        return owner == (uint)Environment.ProcessId;
    }
}
