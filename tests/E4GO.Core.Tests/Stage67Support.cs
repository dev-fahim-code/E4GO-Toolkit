using System.Text.RegularExpressions;
using E4GO.Core.Actions;

namespace E4GO.Core.Tests;

/// <summary>Lookups shared by the gaming, security and hardware tests.</summary>
internal static class Stage67Support
{
    public static IReadOnlyList<ActionDefinition> Page(string page) => ActionCatalog.Create()[page];

    public static ActionDefinition Get(string page, string title) =>
        Page(page).SingleOrDefault(a => a.Title == title) ?? throw new AssertionException($"'{title}' is missing from page '{page}'.");

    /// <summary>The PowerShell text the app really runs (the last argument; the first part is the UTF-8 preamble).</summary>
    public static string Script(ActionDefinition action) => action.Command.Arguments[^1];

    public static IEnumerable<ActionDefinition> New(string page, params string[] titles) => titles.Select(t => Get(page, t));

    public static Dictionary<string, string> ScriptsByTitle(IEnumerable<ActionDefinition> actions) =>
        actions.ToDictionary(a => a.Title, Script);

    public static void AssertNoMatch(IEnumerable<ActionDefinition> actions, Regex forbidden, string what)
    {
        foreach (var action in actions)
        {
            var match = forbidden.Match(Script(action));
            Assert.False(match.Success, $"'{action.Title}' {what}: found '{match.Value}'.");
        }
    }

    /// <summary>"[OK]", "[WARNING]", "[INFO]" and "[UNKNOWN]" lines in a report.</summary>
    public static int CountLevel(string output, string level) =>
        output.Split('\n').Count(l => l.TrimStart().StartsWith($"[{level}] ", StringComparison.Ordinal));
}
