using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Controls;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The mouse itself over a chat in a window: presses, moves and releases go in where Windows' own do,
/// so what is hit, who gets the event first and the capture are the real ones. ChatSelectionTests
/// calls the selection directly and would pass with the panel deaf.
/// </summary>
[Collection("wpf-and-language")]
public class ChatDragTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>WPF has no public way in for a mouse that is not there.</summary>
    private static void Mouse(HwndSource source, string actions, Point at)
    {
        var core = typeof(InputManager).Assembly;
        var kinds = core.GetType("System.Windows.Input.RawMouseActions", true)!;
        var report = Activator.CreateInstance(core.GetType("System.Windows.Input.RawMouseInputReport", true)!, Any, null, new object[]
        {
            InputMode.Foreground, Environment.TickCount, source, Enum.Parse(kinds, actions + ", AbsoluteMove"), (int)at.X, (int)at.Y, 0, IntPtr.Zero,
        }, null)!;
        var args = (InputEventArgs)Activator.CreateInstance(core.GetType("System.Windows.Input.InputReportEventArgs", true)!, Any, null,
            new[] { System.Windows.Input.Mouse.PrimaryDevice, report }, null)!;
        args.RoutedEvent = (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", Any)!.GetValue(null)!;
        InputManager.Current.ProcessInput(args);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Input);
    }

    [Fact]
    public void TheMouseSelectsOverSeveralMessages()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var panel = new StackPanel();
            var scroller = new ScrollViewer { Content = panel };
            var picked = ChatSelection.Attach(panel, scroller);
            var lines = new[] { ("gorgorito_12", "@nathanr06 done"), ("gorgorito_12", "you can play now"), ("nathanr06", "ok") }.Select(m =>
            {
                var line = ChatText.Build(m.Item2, 19, translate: true, m.Item1);
                var row = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
                row.Children.Add(new TextBlock { Text = m.Item1 });
                row.Children.Add(line);
                panel.Children.Add(row);
                return line;
            }).ToArray();
            var entry = new TextBox { Height = 30 };
            DockPanel.SetDock(entry, Dock.Bottom);
            var page = new DockPanel();
            page.Children.Add(entry);
            page.Children.Add(scroller);
            var window = new Window { Content = page, Width = 340, Height = 300, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
            window.Show();
            try
            {
                var source = (HwndSource)PresentationSource.FromVisual(window)!;
                Point At(TextBox line, int index)
                {
                    var r = line.GetRectFromCharacterIndex(index);
                    var on = line.TranslatePoint(new Point(r.X + 1, r.Y + r.Height / 2), window);
                    return source.CompositionTarget!.TransformToDevice.Transform(on);
                }
                void Drag(Point from, Point to)
                {
                    Mouse(source, "Activate", from);
                    Mouse(source, "Button1Press", from);
                    Mouse(source, "None", new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
                    Mouse(source, "None", to);
                    Mouse(source, "Button1Release", to);
                }

                Drag(At(lines[0], 11), At(lines[1], 7));
                Assert.Equal($"done{Environment.NewLine}you can", picked.CopyText);
                Assert.False(picked.Dragging);
                Assert.Null(System.Windows.Input.Mouse.Captured);
                // The chat has the keys, so Ctrl+C is about all of it.
                Assert.True(ApplicationCommands.Copy.CanExecute(null, panel));
                Assert.Same(panel, FocusManager.GetFocusedElement(window));

                Drag(At(lines[2], 1), At(lines[0], 0));
                Assert.StartsWith("gorgorito_12: @nathanr06 done", picked.CopyText);
                // A press outside the chat lets it go.
                Drag(new Point(20, source.CompositionTarget!.TransformToDevice.Transform(new Point(0, page.ActualHeight - 10)).Y), new Point(21, 1000));
                Assert.False(picked.HasSelection);
            }
            finally { window.Close(); }
        });
        Assert.Null(error);
    }
}
