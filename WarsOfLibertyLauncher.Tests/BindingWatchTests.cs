using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Data;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

[Collection("wpf-and-language")]
public class BindingWatchTests
{
    /// <summary>A silent watch reads the same as an app with nothing wrong: it has to hear a broken one.</summary>
    [Fact]
    public void ABindingThatFindsNothingIsSaidOnce()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var said = new List<string>();
            var stop = BindingWatch.Listen(said.Add);
            try
            {
                for (var row = 0; row < 3; row++)
                {
                    var text = new TextBlock { DataContext = "a name" };
                    text.SetBinding(TextBlock.TextProperty, new Binding("NoSuchProperty"));
                    text.GetBindingExpression(TextBlock.TextProperty)!.UpdateTarget();
                }
            }
            finally { stop(); }
            Assert.Single(said.Where(m => m.Contains("NoSuchProperty")));
        });
        Assert.Null(error);
    }
}
