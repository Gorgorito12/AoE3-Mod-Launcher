using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The agent setup (<c>CLAUDE.md</c>, <c>REVIEW.md</c>, <c>.claude/</c>) still points at things that
/// exist, and its permission rules cover both shells.
///
/// <para><b>Why a test.</b> A rule file loads only when one of its <c>paths:</c> matches the file
/// being edited, so a path that matches nothing switches the rule off without a word: nobody sees
/// an error, the rule is just not there. <c>ui-layout.md</c> asked for
/// <c>WarsOfLibertyLauncher/docs/design_*</c> while the design folders were in <c>docs/</c>, so the
/// design rules did not load for them. A cited test that was renamed or removed is the same thing
/// one step later: the rule says "pinned by" something that pins nothing.</para>
/// </summary>
public class AgentRulesTests
{
    [Fact]
    public void EveryPathOfARuleMatchesAFile()
    {
        var root = RepoRoot();
        var files = RepoFiles(root);
        var rules = RuleFiles(root);
        Assert.Contains(rules, r => r.EndsWith("ui-layout.md", StringComparison.Ordinal));

        var dead = new List<string>();
        foreach (var rule in rules)
        {
            var globs = PathsOf(File.ReadAllText(rule));
            // Not vacuous: a header this test cannot read would otherwise pass as "nothing dead".
            Assert.True(globs.Count > 0, $"{Path.GetFileName(rule)} has no paths: it would load for every file.");
            dead.AddRange(globs
                .Where(g => !files.Any(GlobRegex(g).IsMatch))
                .Select(g => $"{Path.GetFileName(rule)}: {g}"));
        }

        Assert.True(dead.Count == 0,
            "These paths match no file, so their rule never loads for them: " + string.Join(", ", dead));
    }

    [Fact]
    public void EveryTestARuleCitesExists()
    {
        var root = RepoRoot();
        var sources = Directory.EnumerateFiles(Path.Combine(root, "WarsOfLibertyLauncher.Tests"), "*.cs")
            .Select(File.ReadAllText)
            .ToList();

        var cited = 0;
        var missing = new List<string>();
        foreach (var doc in RuleFiles(root).Concat(SkillFiles(root))
                     .Append(Path.Combine(root, "CLAUDE.md")).Append(Path.Combine(root, "REVIEW.md")))
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(doc), @"\b([A-Z]\w+Tests)\b(?:\.(?!cs\b)([A-Za-z_]\w+))?"))
            {
                cited++;
                var owners = sources.Where(s => Regex.IsMatch(s, $@"\bclass {m.Groups[1].Value}\b")).ToList();
                var method = m.Groups[2].Value;
                if (owners.Count == 0 || (method.Length > 0 && !owners.Any(s => Regex.IsMatch(s, $@"\b{method}\("))))
                    missing.Add($"{Path.GetFileName(doc)}: {m.Value}");
            }
        }

        Assert.True(cited > 20, $"Only {cited} cited tests were found: the pattern no longer reads the rules.");
        Assert.True(missing.Count == 0,
            "These rules cite a test that does not exist: " + string.Join(", ", missing.Distinct()));
    }

    /// <summary>
    /// A <c>Bash(...)</c> rule does not restrict the PowerShell tool, and an agent on Windows has both:
    /// a rule written for one shell only leaves the other one open, and nothing says so.
    /// </summary>
    [Theory]
    [InlineData("deny", "git reset --hard*")]
    [InlineData("ask", "git push *")]
    public void EveryCommandRuleCoversBothShells(string list, string expected)
    {
        using var settings = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(RepoRoot(), ".claude", "settings.json")));
        var rules = settings.RootElement.GetProperty("permissions").GetProperty(list).EnumerateArray()
            .Select(r => Regex.Match(r.GetString()!, @"^(Bash|PowerShell)\((.+)\)$"))
            .Where(m => m.Success)
            .ToLookup(m => m.Groups[1].Value, m => m.Groups[2].Value);

        Assert.Contains(expected, rules["Bash"]);
        Assert.Equal(rules["Bash"].OrderBy(c => c, StringComparer.Ordinal),
            rules["PowerShell"].OrderBy(c => c, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("a/Room*.cs", "a/RoomRow.cs", true)]
    [InlineData("a/Room*.cs", "a/b/RoomRow.cs", false)]
    [InlineData("a/**", "a/b/c.cs", true)]
    [InlineData("a/design_*/**", "a/design_sala/README.md", true)]
    [InlineData("a/**/c.cs", "a/c.cs", true)]
    [InlineData("a/B.*", "a/B.xaml.cs", true)]
    [InlineData("a/B.cs", "a/BXcs", false)]
    public void AGlobIsReadAsTheRulesMeanIt(string glob, string path, bool matches)
        => Assert.Equal(matches, GlobRegex(glob).IsMatch(path));

    private static List<string> RuleFiles(string root)
        => Directory.EnumerateFiles(Path.Combine(root, ".claude", "rules"), "*.md").OrderBy(p => p).ToList();

    private static List<string> SkillFiles(string root)
        => Directory.EnumerateFiles(Path.Combine(root, ".claude", "skills"), "SKILL.md", SearchOption.AllDirectories).ToList();

    /// <summary>The entries of <c>paths:</c> in the header between the first two <c>---</c> lines.</summary>
    private static List<string> PathsOf(string text)
    {
        var header = Regex.Match(text, @"\A\uFEFF?---\r?\n(.*?)\r?\n---", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Matches(header, @"^\s+-\s+(.+?)\s*$", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value.Trim('"', '\''))
            .ToList();
    }

    private static Regex GlobRegex(string glob)
    {
        var pattern = Regex.Escape(glob)
            .Replace(@"\*\*/", "(?:.*/)?")
            .Replace(@"\*\*", ".*")
            .Replace(@"\*", "[^/]*");
        // The replacements above put a '*' of their own after '.' and ']', never after a backslash.
        return new Regex("^" + pattern + "$", RegexOptions.CultureInvariant);
    }

    /// <summary>Every file of the repository, '/'-separated, without entering what a build or a run writes.</summary>
    private static List<string> RepoFiles(string root)
    {
        var found = new List<string>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            found.AddRange(Directory.EnumerateFiles(dir).Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')));
            foreach (var sub in Directory.EnumerateDirectories(dir))
                if (Path.GetFileName(sub) is not ("bin" or "obj" or "out" or "publish" or ".git" or ".vs" or "node_modules"))
                    pending.Push(sub);
        }
        return found;
    }

    /// <summary>The folder holding WarsOfLibertyLauncher/App.xaml, as PowerShellScriptsTests finds it.</summary>
    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WarsOfLibertyLauncher", "App.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            "Could not find the repository root above " + AppContext.BaseDirectory);
    }
}
