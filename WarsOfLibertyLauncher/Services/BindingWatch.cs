using System.Diagnostics;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// Writes every XAML binding that finds nothing to the log, in the testbed. WPF only tells a debugger:
/// the player sees an empty text or a colour that never comes, and nobody else sees anything.
/// </summary>
internal sealed class BindingWatch(Action<string> say) : TraceListener
{
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);

    internal static void StartIfHarness()
    {
        if (HarnessMode.Active) Listen(m => DiagnosticLog.Write("BINDING " + m));
    }

    /// <returns>What to call to stop listening.</returns>
    internal static Action Listen(Action<string> say)
    {
        PresentationTraceSources.Refresh();
        var source = PresentationTraceSources.DataBindingSource;
        source.Switch.Level = SourceLevels.Warning;
        var watch = new BindingWatch(say);
        source.Listeners.Add(watch);
        return () => source.Listeners.Remove(watch);
    }

    public override void Write(string? message) { }

    public override void WriteLine(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        // The same row of a list says it once, not once per row: the hash code of the target tells them apart.
        var kind = System.Text.RegularExpressions.Regex.Replace(message, @"HashCode=\d+", "");
        if (_said.Add(kind)) say(message.Trim());
    }
}
