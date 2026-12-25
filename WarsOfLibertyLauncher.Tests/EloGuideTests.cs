using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// <c>docs/ELO.md</c>, the guide the launcher links to, still says what the launcher does.
///
/// <para><b>Why a test.</b> The guide is one file with an English half and a Spanish half, and it
/// went out of date without anybody noticing: the badges became fixed ranges of ELO and one half kept
/// the old text, an age was missing from both, and it quoted sentences the launcher no longer
/// showed. A player who reads the rules there and sees another thing on screen stops trusting both.</para>
/// </summary>
[Collection("wpf-and-language")]
public class EloGuideTests
{
    private static readonly string[] Languages = { "en", "es" };

    [Fact]
    public void TheBadgeTableHasTheLaunchersAgesAndCuts()
    {
        foreach (var lang in Languages)
        {
            var half = Half(lang);
            foreach (RankAge age in Enum.GetValues<RankAge>())
            {
                var name = Strings.GetIn(lang, RankAges.NameKey(age));
                var row = half.Split('\n').SingleOrDefault(l => l.StartsWith($"| **{name}** |", StringComparison.Ordinal));
                Assert.True(row is not null, $"{lang}: the badge table has no row for {name}.");

                // The numbers of the last cell: "1600–1799", "1800 or more", "below 1200".
                var cuts = Regex.Matches(row!.Split('|')[3], @"\d+").Select(m => int.Parse(m.Value)).ToArray();
                Assert.True(ExpectedCuts(age).SequenceEqual(cuts),
                    $"{lang}: {name} says {string.Join("–", cuts)}, the launcher {string.Join("–", ExpectedCuts(age))}.");
            }
        }
    }

    private static int[] ExpectedCuts(RankAge age) => age switch
    {
        RankAge.Nomad or RankAge.Discovery => Array.Empty<int>(),
        RankAge.Sovereign => new[] { RankAges.FloorOf(age)!.Value },
        RankAge.Colonial => new[] { RankAges.FloorOf(RankAge.Fortress)!.Value },
        _ => new[] { RankAges.FloorOf(age)!.Value, RankAges.FloorOf(age + 1)!.Value - 1 },
    };

    /// <summary>A section added to one half only is how the two came apart.</summary>
    [Fact]
    public void BothHalvesHaveTheSameSections()
    {
        var en = Sections(Half("en"));
        var es = Sections(Half("es"));

        Assert.True(en.Count > 30, $"Only {en.Count} sections were found: the pattern no longer reads the guide.");
        Assert.Equal(en.Select(s => s.Level), es.Select(s => s.Level));

        // Same place, same tables: a row missing in one language is a rule that half does not tell.
        for (var i = 0; i < en.Count; i++)
            Assert.True(en[i].Rows == es[i].Rows,
                $"\"{en[i].Title}\" has {en[i].Rows} table rows and \"{es[i].Title}\" has {es[i].Rows}.");
    }

    [Fact]
    public void EveryLinkInsideTheGuideGoesSomewhere()
    {
        var guide = Guide();
        var anchors = Sections(guide).Select(s => Anchor(s.Title)).ToList();
        Assert.Equal(anchors.Count, anchors.Distinct().Count());

        var links = Regex.Matches(guide, @"\]\(#([^)]+)\)").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(links);
        Assert.Empty(links.Except(anchors));
    }

    /// <summary>
    /// The reasons a match did not count are quoted so a player can look up the sentence on screen.
    /// </summary>
    [Fact]
    public void TheReasonsItQuotesAreTheOnesOnScreen()
    {
        foreach (var lang in Languages)
        {
            var quoted = Regex.Matches(Half(lang), @"^\| [""«](.+?)[""»] \|", RegexOptions.Multiline)
                .Select(m => m.Groups[1].Value).ToList();
            Assert.True(quoted.Count > 15, $"{lang}: only {quoted.Count} reasons were found.");

            var shown = string.Join("\n", AllKeys().Select(k => Plain(Strings.GetIn(lang, k))));
            foreach (var reason in quoted)
                foreach (var part in reason.Split('…'))
                    Assert.True(shown.Contains(Plain(part).Trim(' ', '.'), StringComparison.Ordinal),
                        $"{lang}: the launcher never says \"{part}\".");
        }
    }

    private static IEnumerable<string> AllKeys() =>
        ((Dictionary<string, Dictionary<string, string>>)typeof(Strings)
            .GetField("Table", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!).Keys;

    private static string Plain(string text) => Regex.Replace(text, "[“”\"«»]", "").ToLowerInvariant();

    private static string Guide() =>
        File.ReadAllText(Path.Combine(AgentRulesTests.RepoRoot(), "docs", "ELO.md")).Replace("\r\n", "\n");

    private static string Half(string lang)
    {
        var guide = Guide();
        var spanish = guide.IndexOf("\n## Español\n", StringComparison.Ordinal);
        Assert.True(spanish > 0, "The guide has no Spanish half.");
        return lang == "es" ? guide[spanish..] : guide[..spanish];
    }

    /// <summary>The headings outside code blocks, each with how many table rows it holds.</summary>
    private static List<(int Level, string Title, int Rows)> Sections(string text)
    {
        var sections = new List<(int Level, string Title, int Rows)>();
        var code = false;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal)) code = !code;
            if (code) continue;
            var heading = Regex.Match(line, "^(#{2,4}) (.+)$");
            if (heading.Success)
                sections.Add((heading.Groups[1].Length, heading.Groups[2].Value, 0));
            else if (line.StartsWith('|') && sections.Count > 0)
                sections[^1] = sections[^1] with { Rows = sections[^1].Rows + 1 };
        }
        return sections;
    }

    /// <summary>The anchor GitHub gives a heading: lower case, no punctuation, spaces to hyphens.</summary>
    private static string Anchor(string title) =>
        Regex.Replace(title.ToLowerInvariant(), @"[^\w\- ]", "").Replace(' ', '-');
}
