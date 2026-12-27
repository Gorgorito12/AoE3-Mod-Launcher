using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// No window may be on the screen before it is painted: until then Windows shows it white.
/// </summary>
[Collection("wpf-and-language")]
public class WindowEntranceTests
{
    [Theory]
    [InlineData(false, false, WindowState.Normal, true)]
    [InlineData(false, false, WindowState.Maximized, true)]
    [InlineData(true, false, WindowState.Normal, false)]      // its tray start depends on its own show
    [InlineData(false, true, WindowState.Normal, false)]      // the notices draw their own shape
    [InlineData(false, false, WindowState.Minimized, false)]  // nothing to see, and no frame to wait for
    public void WhoComesInThisWay(bool main, bool transparent, WindowState state, bool expected)
        => Assert.Equal(expected, WindowEntrance.Applies(main, transparent, state));

    [Theory]
    [InlineData(SizeToContent.Manual)]           // on screen before Loaded: the case that kept its white
    [InlineData(SizeToContent.WidthAndHeight)]
    public void AWindowIsHiddenUntilItIsPainted(SizeToContent size) => OnSta(() =>
    {
        var window = Make(size);
        bool? hiddenAtLoaded = null, hiddenAtFirstFrame = null;
        window.Loaded += (_, _) => hiddenAtLoaded = Cloaked(window);
        window.ContentRendered += (_, _) => hiddenAtFirstFrame = Cloaked(window);
        window.Show();
        Assert.True(Cloaked(window), "on screen as soon as it was shown");
        PumpUntil(() => !Cloaked(window) && !Layered(window));
        Assert.True(hiddenAtLoaded);
        Assert.True(hiddenAtFirstFrame);
        window.Close();
    });

    [Fact]
    public void ItFadesInAndIsAnOrdinaryWindowAfterwards() => OnSta(() =>
    {
        var window = Make(SizeToContent.Manual);
        var alphas = new System.Collections.Generic.List<byte>();
        CompositionTarget.Rendering += Look;
        window.Show();
        PumpUntil(() => alphas.Count > 0 && !Layered(window));
        CompositionTarget.Rendering -= Look;
        Assert.Equal(alphas.Order(), alphas);
        Assert.False(Cloaked(window));
        window.Close();

        void Look(object? sender, EventArgs e)
        {
            if (Layered(window) && GetLayeredWindowAttributes(Handle(window), out _, out var alpha, out _)) alphas.Add(alpha);
        }
    }, fade: true);

    [Fact]
    public void WithReducedEffectsThereIsNoFade() => OnSta(() =>
    {
        var window = Make(SizeToContent.Manual);
        var faded = false;
        CompositionTarget.Rendering += Look;
        window.Show();
        PumpUntil(() => !Cloaked(window));
        CompositionTarget.Rendering -= Look;
        Assert.False(faded);
        window.Close();

        void Look(object? sender, EventArgs e) => faded |= Layered(window);
    }, fade: false);

    [Fact]
    public void AWindowWhoseFirstFrameNeverComesIsShownAllTheSame() => OnSta(() =>
    {
        var window = Make(SizeToContent.Manual);
        window.Show();
        var handle = Handle(window);
        Assert.True(Cloaked(handle));
        // The UI thread is busy and draws nothing: only the timer can bring it out.
        var watch = Stopwatch.StartNew();
        while (Cloaked(handle) && watch.ElapsedMilliseconds < 5000) Thread.Sleep(20);
        Assert.False(Cloaked(handle));
        PumpUntil(() => window.IsLoaded && !Layered(window));
        window.Close();
    });

    [Fact]
    public void ClosingItHalfwayIsHarmless() => OnSta(() =>
    {
        var early = Make(SizeToContent.Manual);
        early.Show();
        early.Close();

        var halfway = Make(SizeToContent.Manual);
        halfway.Show();
        PumpUntil(() => Layered(halfway));
        halfway.Close();
        PumpFor(200);
    }, fade: true);

    /// <summary>The bar is what brings a window in this way, so a window without one would show its white.</summary>
    [Fact]
    public void EveryWindowHasTheTitleBar()
    {
        var root = Source();
        var bare = Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\"))
            .Select(f => (Name: Path.GetFileName(f), Text: File.ReadAllText(f)))
            .Where(f => Regex.IsMatch(f.Text, @"\A\s*(<\?xml.*?\?>\s*)?(<!--.*?-->\s*)*<Window\b", RegexOptions.Singleline))
            .ToList();
        Assert.True(bare.Count > 15, "the windows were not found");
        Assert.Empty(bare.Where(f => !Regex.IsMatch(f.Text, @"<\w+:TitleBar\b")).Select(f => f.Name));

        // Those made in code: the base of the small dialogs, which makes its own bar, and the notices.
        var inCode = typeof(App).Assembly.GetTypes()
            .Where(t => t.BaseType == typeof(Window) && !File.Exists(Path.Combine(root, t.Name + ".xaml")))
            .Select(t => t.Name).Order();
        Assert.Equal(new[] { nameof(BaseDialog), nameof(DesktopToastWindow) }, inCode);
    }

    private static Window Make(SizeToContent size) => new()
    {
        WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, SizeToContent = size,
        WindowStartupLocation = WindowStartupLocation.Manual, Left = -3000, Top = -3000, Width = 320, Height = 200,
        Content = new DockPanel { Children = { new TitleBar { Title = "x" }, new TextBlock { Text = "y", Width = 300, Height = 100 } } },
    };

    private static void OnSta(Action body, bool? fade = null)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var before = WindowEntrance.Fades;
            if (fade is { } on) WindowEntrance.Fades = () => on;
            try { body(); }
            finally
            {
                WindowEntrance.Fades = before;
                // Unloaded comes later, and a bar that never hears it goes on listening for a change of language.
                foreach (var source in PresentationSource.CurrentSources.Cast<PresentationSource>().ToList())
                    if (source.Dispatcher == Dispatcher.CurrentDispatcher && source.RootVisual is Window left) left.Close();
                PumpFor(50);
            }
        });
        Assert.Null(error);
    }

    private static void PumpUntil(Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(watch.ElapsedMilliseconds < 10_000, "it never happened");
            PumpFor(5);
        }
    }

    private static void PumpFor(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(ms), DispatcherPriority.Background, (_, _) => frame.Continue = false,
            Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static string Source([System.Runtime.CompilerServices.CallerFilePath] string file = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "WarsOfLibertyLauncher"));

    private static IntPtr Handle(Window window) => new WindowInteropHelper(window).Handle;
    private static bool Layered(Window window) => ((long)GetWindowLongPtr(Handle(window), -20) & 0x80000) != 0;
    private static bool Cloaked(Window window) => Cloaked(Handle(window));
    private static bool Cloaked(IntPtr handle) => DwmGetWindowAttribute(handle, 14, out var value, 4) == 0 && value != 0;

    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint key, out byte alpha, out uint flags);
}
