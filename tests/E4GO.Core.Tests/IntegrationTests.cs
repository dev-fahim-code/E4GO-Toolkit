using E4GO.Core.Actions;

namespace E4GO.Core.Tests;

/// <summary>Rules that only matter once the separately built feature areas share one catalog and one executor.</summary>
public sealed class IntegrationTests
{
    private static List<ActionDefinition> All() => ActionCatalog.Create().SelectMany(p => p.Value).ToList();

    // A later merge that drops one factory from the registration loop would otherwise go unnoticed.
    [Test]
    public void Every_feature_area_is_registered()
    {
        var pages = ActionCatalog.Create();
        foreach (var (page, title) in new[]
        {
            ("System Repair", "Create a restore point"),
            ("Cleanup & Optimization", "Empty the Recycle Bin"),
            ("Network Tools", "Ping and latency test"),
            ("Gaming & Crash Fix", "GPU detection"),
            ("Security & Defender", "Defender quick scan"),
            ("Hardware Monitor", "Temperatures")
        })
            Assert.True(pages.TryGetValue(page, out var actions) && actions.Any(a => a.Title == title), $"{page} > {title} is missing");
    }

    [Test]
    public void Titles_and_ids_are_unique_across_the_merged_catalog()
    {
        var all = All();
        Assert.Equal(all.Count, all.Select(a => a.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count(), "duplicate title");
        Assert.Equal(all.Count, all.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count(), "duplicate id");
    }

    [Test]
    public async Task No_changing_action_from_any_area_runs_in_read_only_mode()
    {
        var runner = new FakeRunner();
        var executor = new ActionExecutor(runner, new ListLog(), new FakePrompt { Answer = "YES" }, ActionCatalog.RestorePointAction);

        foreach (ActionDefinition action in All().Where(a => a.Risk != RiskLevel.ReadOnly))
        {
            ExecutionResult result = await executor.ExecuteAsync(action, Defs.ReadOnlyAdmin, null, CancellationToken.None);
            Assert.Equal(ExecutionOutcome.BlockedReadOnlyMode, result.Outcome, action.Title);
        }
    }
}
