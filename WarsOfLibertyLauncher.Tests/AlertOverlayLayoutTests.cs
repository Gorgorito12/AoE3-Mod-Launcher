using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

[Collection("wpf-and-language")]
public class AlertOverlayLayoutTests
{
    /// <summary>
    /// The card's buttons are the last thing in it, so a height that is not a whole number of pixels
    /// comes out of their bottom line: "Stay" had three sides at 125 %.
    /// </summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void ItsButtonsKeepTheirFourSidesOnAnyScale(double scale)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            foreach (var sentences in new[] { 1, 2, 3, 5 })
            foreach (var kind in new[] { "confirm", "check", "notice" })
            {
                var host = new Grid { UseLayoutRounding = true };
                var body = string.Concat(Enumerable.Repeat("You are the host and leaving closes the game. ", sentences));
                _ = kind switch
                {
                    "confirm" => MpAlertOverlay.ConfirmAsync(host, "There's a match in progress", body, "Leave", "Stay"),
                    "check" => MpAlertOverlay.ConfirmWithCheckAsync(host, "There's a match in progress", body, "Leave", "Stay", "Don't ask again"),
                    _ => (System.Threading.Tasks.Task)MpAlertOverlay.NoticeAsync(host, "There's a match in progress", body, "OK"),
                };
                ScaledLayout.Lay(host, scale, 1100, 700);
                Assert.Empty(WarsOfLibertyLauncher.Services.LayoutAudit.Audit(host, "alert").Where(f => f.Kind == "EDGE").Select(f => $"{kind} {sentences}: {f.Where} {f.Text} {f.Detail}"));
            }
        });
        Assert.Null(error);
    }
}
