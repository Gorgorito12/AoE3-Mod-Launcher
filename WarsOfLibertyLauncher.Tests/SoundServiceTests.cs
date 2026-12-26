using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

[Collection("wpf-and-language")]
public class SoundServiceTests
{
    /// <summary>A sound left out of the project file, or saved in a format the player does not take, says
    /// nothing: the launcher writes a line in its log and stays silent.</summary>
    [Fact]
    public void EveryKindHasASoundOfItsOwnThatCanBePlayed()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var sounds = Enum.GetValues<SoundService.SoundKind>().Select(kind =>
            {
                var uri = new Uri($"/Aoe3ModLauncher;component/{SoundService.ResourceOf(kind)}", UriKind.Relative);
                using var stream = Application.GetResourceStream(uri)!.Stream;
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                copy.Position = 0;
                new SoundPlayer(copy).Load();
                var bytes = copy.ToArray();
                Assert.Equal((1, 1, 44100, 16), (BitConverter.ToInt16(bytes, 20), BitConverter.ToInt16(bytes, 22),
                    BitConverter.ToInt32(bytes, 24), BitConverter.ToInt16(bytes, 34)));
                // They were at 0.9 of all there is, twice as loud as Windows' own notices.
                var peak = Enumerable.Range(22, (bytes.Length - 44) / 2).Max(i => Math.Abs((int)BitConverter.ToInt16(bytes, i * 2))) / 32768.0;
                Assert.InRange(peak, .2, kind == SoundService.SoundKind.MatchFound ? .55 : .5);
                return Convert.ToBase64String(bytes);
            }).ToList();
            Assert.Equal(sounds.Count, sounds.Distinct().Count());
        });
        Assert.Null(error);
    }
}
