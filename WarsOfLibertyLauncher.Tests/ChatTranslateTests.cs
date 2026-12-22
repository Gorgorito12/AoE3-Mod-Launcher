using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Copying and translating a chat message.</summary>
[Collection("wpf-and-language")]
public class ChatTranslateTests
{
    private static string TextOf(string url) => Uri.UnescapeDataString(url[(url.IndexOf("&text=", StringComparison.Ordinal) + 6)..]);

    /// <summary>THE ONE THAT MATTERS: somebody else's message cannot change the address it is put
    /// in, and what the page receives is the message.</summary>
    [Theory]
    [InlineData("hello, ready?")]
    [InlineData("a&tl=ru#x?y=1 100% \"quoted\"")]
    [InlineData("¿Listo? 👍🏽 привет")]
    [InlineData("https://real.com@evil/")]
    public void THE_ONE_THAT_MATTERS_TheMessageTravelsWhole(string message)
    {
        var url = ChatTranslate.UrlFor(message, "es")!;
        Assert.StartsWith("https://translate.google.com/?sl=auto&tl=es&op=translate&text=", url);
        Assert.Equal(message, TextOf(url));
        Assert.DoesNotContain('#', url);
        Assert.True(SafeUrl.IsAllowed(url));
        Assert.Equal("translate.google.com", SafeUrl.HostOf(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void NothingToTranslateIsNoPage(string? message) => Assert.Null(ChatTranslate.UrlFor(message, "en"));

    [Fact]
    public void ALongMessageIsCutAtAWholeCharacter()
    {
        var url = ChatTranslate.UrlFor(string.Concat(Enumerable.Repeat("👍🏽", 500)), "en")!;
        Assert.InRange(url.Length, 1900, ChatTranslate.MaxUrlLength);
        Assert.Equal("", TextOf(url).Replace("👍🏽", ""));
    }

    /// <summary>The line can be selected and never written in; its menu offers the selection only
    /// when there is one, and no translation of the launcher's own lines.</summary>
    [Fact]
    public void AChatLineIsReadOnlyAndItsMenuFollowsTheSelection()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var box = ChatText.Build("hola a todos", 19, translate: true);
            Assert.True(box.IsReadOnly);
            Assert.False(box.IsTabStop);
            Assert.NotNull(box.ContextMenu);

            ChatText.FillMenu(box.ContextMenu!, box, translate: true);
            Assert.Equal(new[] { false, true, true }, box.ContextMenu!.Items.OfType<MenuItem>().Select(i => i.IsEnabled));
            box.Select(0, 4);
            ChatText.FillMenu(box.ContextMenu, box, translate: true);
            var items = box.ContextMenu.Items.OfType<MenuItem>().ToList();
            Assert.Equal(new[] { true, true, true }, items.Select(i => i.IsEnabled));
            Assert.Equal(Strings.Get("ChatTranslate"), items[2].Header);

            var system = ChatText.Build("Rival joined", 17.5, translate: false);
            ChatText.FillMenu(system.ContextMenu!, system, translate: false);
            Assert.Equal(2, system.ContextMenu!.Items.Count);
        });
        Assert.Null(error);
    }

    /// <summary>A selectable line takes the room the plain text took: same width for the words, same
    /// height for one line and for several.</summary>
    [Fact]
    public void ASelectableLineIsAsTallAsThePlainOne()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            foreach (var body in new[] { "hola", string.Join(" ", Enumerable.Repeat("mensaje largo", 20)) })
            {
                var plain = new TextBlock
                {
                    Text = body, FontSize = 12.5, LineHeight = 19, TextWrapping = TextWrapping.Wrap,
                    LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                };
                var box = ChatText.Build(body, 19, translate: true);
                box.FontSize = 12.5;
                double Height(FrameworkElement e)
                {
                    var host = new StackPanel { Width = 240 };
                    host.Children.Add(e);
                    host.Measure(new Size(240, double.PositiveInfinity));
                    host.Arrange(new Rect(0, 0, 240, host.DesiredSize.Height));
                    host.UpdateLayout();
                    return e.ActualHeight;
                }
                Assert.Equal(Height(plain), Height(box), 1);
            }
        });
        Assert.Null(error);
    }
}
