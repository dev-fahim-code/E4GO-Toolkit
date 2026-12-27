using E4GO.Core.Actions;
using E4GO.Core.Execution;

namespace E4GO.Core.Tests;

public sealed class SequenceTests
{
    /// <summary>Returns the queued results one per call (the last one repeats) and records what it was asked to run.</summary>
    private sealed class ScriptedRunner : ICommandRunner
    {
        private readonly Queue<CommandResult> _results;
        private CommandResult _last = new(CommandStatus.Completed, 0, TimeSpan.Zero);
        public List<CommandSpec> Specs { get; } = new();
        public List<TimeSpan?> Timeouts { get; } = new();

        public ScriptedRunner(params CommandResult[] results) => _results = new Queue<CommandResult>(results);

        public Task<CommandResult> RunAsync(CommandSpec spec, TimeSpan? timeout, IProgress<OutputLine>? output, CancellationToken cancellationToken)
        {
            Specs.Add(spec);
            Timeouts.Add(timeout);
            if (_results.Count > 0) _last = _results.Dequeue();
            return Task.FromResult(_last);
        }
    }

    private static CommandResult Exit(int code) => new(CommandStatus.Completed, code, TimeSpan.Zero);

    private static ActionDefinition TwoSteps(bool destructive = false, bool requiresAdmin = true, TimeSpan? timeout = null) =>
        ActionDefinition.Sequence("System Repair", "Guided repair", "Runs two repairs.", "Runs repair A, then repair B.",
            new[]
            {
                new ActionStep("Repair A", new CommandSpec("a.exe", new[] { "/first" })),
                new ActionStep("Repair B", new CommandSpec("b.exe", new[] { "/second" }))
            },
            requiresAdmin, destructive) with { Timeout = timeout };

    private sealed class Rig
    {
        public ScriptedRunner Runner { get; }
        public ListLog Log { get; } = new();
        public FakePrompt Prompt { get; } = new() { Answer = "y" };
        public ListProgress Output { get; } = new();
        public ActionExecutor Executor { get; }

        public Rig(params CommandResult[] results)
        {
            Runner = new ScriptedRunner(results);
            Executor = new ActionExecutor(Runner, Log, Prompt);
        }

        public Task<ExecutionResult> Run(ActionDefinition action, SessionState? session = null, CancellationToken ct = default)
            => Executor.ExecuteAsync(action, session ?? Defs.Admin, Output, ct);
    }

    [Test]
    public async Task A_sequence_asks_once_then_runs_every_step_in_order_with_step_headers()
    {
        var rig = new Rig(Exit(0), Exit(0));
        var result = await rig.Run(TwoSteps());

        Assert.Equal(ExecutionOutcome.Completed, result.Outcome);
        Assert.Equal(1, rig.Prompt.Requests.Count, "one confirmation covers the whole sequence");
        Assert.SequenceEqual(new[] { "a.exe", "b.exe" }, rig.Runner.Specs.Select(s => s.FileName));
        Assert.SequenceEqual(new[] { "/first" }, rig.Runner.Specs[0].Arguments);
        Assert.SequenceEqual(
            new[] { "=== Step 1 of 2: Repair A ===", "=== Step 2 of 2: Repair B ===", "[OK] Guided repair" },
            rig.Output.Texts);
        Assert.SequenceEqual(
            new[]
            {
                "System Repair > Guided repair", "Confirmed: Guided repair",
                "Step 1 of 2 (Repair A) exit code 0", "Step 2 of 2 (Repair B) exit code 0",
                "OK: Guided repair (0.0s)"
            },
            rig.Log.Messages);
    }

    [Test]
    public async Task A_failing_step_stops_the_sequence_and_later_steps_never_run()
    {
        var rig = new Rig(Exit(5), Exit(0));
        var result = await rig.Run(TwoSteps());

        Assert.Equal(ExecutionOutcome.Failed, result.Outcome);
        Assert.Equal<int?>(5, result.ExitCode);
        Assert.Equal(1, rig.Runner.Specs.Count, "step 2 must not run on top of a failed step 1");
        Assert.Equal("FAILED (5) at step 1 of 2: Guided repair (0.0s)", rig.Log.Messages[^1]);
        Assert.Contains("step 1 of 2", rig.Output.Texts[^1]);
        Assert.Contains("remaining steps were not run", rig.Output.Texts[^1]);
    }

    [Test]
    public async Task A_failure_in_the_last_step_does_not_claim_steps_were_skipped()
    {
        var rig = new Rig(Exit(0), Exit(1));
        var result = await rig.Run(TwoSteps());

        Assert.Equal(ExecutionOutcome.Failed, result.Outcome);
        Assert.Equal(2, rig.Runner.Specs.Count);
        Assert.Equal("FAILED (1) at step 2 of 2: Guided repair (0.0s)", rig.Log.Messages[^1]);
        Assert.False(rig.Output.Texts[^1].Contains("not run"), "nothing was skipped after the last step");
    }

    [Test]
    public async Task Cancelling_stops_the_running_step_and_skips_the_rest()
    {
        var rig = new Rig(new CommandResult(CommandStatus.Cancelled, -1, TimeSpan.Zero));
        var result = await rig.Run(TwoSteps());

        Assert.Equal(ExecutionOutcome.Cancelled, result.Outcome);
        Assert.Equal(1, rig.Runner.Specs.Count);
        Assert.Equal("Cancelled at step 1 of 2: Guided repair (0.0s)", rig.Log.Messages[^1]);
        Assert.Contains("remaining steps were not run", rig.Output.Texts[^1]);
    }

    [Test]
    public async Task A_step_that_cannot_start_ends_the_sequence_with_the_reason()
    {
        var rig = new Rig(Exit(0), new CommandResult(CommandStatus.FailedToStart, -1, TimeSpan.Zero, "file not found"));
        var result = await rig.Run(TwoSteps());

        Assert.Equal(ExecutionOutcome.FailedToStart, result.Outcome);
        Assert.Contains("file not found", result.Message);
        Assert.Contains("step 2 of 2", result.Message);
    }

    [Test]
    public async Task Declining_a_sequence_runs_nothing()
    {
        var rig = new Rig();
        rig.Prompt.Answer = "n";
        var result = await rig.Run(TwoSteps());

        Assert.Equal(ExecutionOutcome.Declined, result.Outcome);
        Assert.Equal(0, rig.Runner.Specs.Count);
    }

    [Test]
    public async Task Read_only_mode_and_a_missing_administrator_block_a_sequence_before_asking()
    {
        var readOnly = new Rig();
        Assert.Equal(ExecutionOutcome.BlockedReadOnlyMode, (await readOnly.Run(TwoSteps(), Defs.ReadOnlyAdmin)).Outcome);
        Assert.Equal(0, readOnly.Prompt.Requests.Count);
        Assert.Equal(0, readOnly.Runner.Specs.Count);

        var standard = new Rig();
        Assert.Equal(ExecutionOutcome.BlockedNeedsAdministrator, (await standard.Run(TwoSteps(), Defs.StandardUser)).Outcome);
        Assert.Equal(0, standard.Prompt.Requests.Count);
        Assert.Equal(0, standard.Runner.Specs.Count);
    }

    [Test]
    public async Task A_destructive_sequence_still_needs_the_whole_word_YES()
    {
        var rig = new Rig();
        var result = await rig.Run(TwoSteps(destructive: true));

        Assert.Equal(ExecutionOutcome.Declined, result.Outcome, "the default answer 'y' is not enough");
        Assert.Equal(ConfirmationMode.TypeYes, rig.Prompt.Requests[0].Mode);
        Assert.Equal(0, rig.Runner.Specs.Count);
    }

    [Test]
    public async Task The_action_timeout_applies_to_every_step_and_is_off_by_default()
    {
        var limited = new Rig();
        await limited.Run(TwoSteps(timeout: TimeSpan.FromMinutes(5)));
        Assert.SequenceEqual(new TimeSpan?[] { TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5) }, limited.Runner.Timeouts);

        var unlimited = new Rig();
        await unlimited.Run(TwoSteps());
        Assert.SequenceEqual(new TimeSpan?[] { null, null }, unlimited.Runner.Timeouts);
    }

    [Test]
    public async Task An_ordinary_single_command_action_prints_no_step_header_and_logs_no_step_lines()
    {
        var rig = new Rig(Exit(0));
        await rig.Run(Defs.Change());

        Assert.SequenceEqual(new[] { "[OK] Flush DNS cache" }, rig.Output.Texts);
        Assert.SequenceEqual(
            new[] { "Network Tools > Flush DNS cache", "Confirmed: Flush DNS cache", "OK: Flush DNS cache (0.0s)" },
            rig.Log.Messages);
    }

    [Test]
    public void Sequence_factory_validates_its_input_and_exposes_the_steps()
    {
        var action = TwoSteps();
        Assert.Equal(2, action.AllSteps.Count);
        Assert.Equal("a.exe", action.Command.FileName, "Command is the first step");
        Assert.Equal(RiskLevel.Changes, action.Risk);
        Assert.Equal(RiskLevel.Destructive, TwoSteps(destructive: true).Risk);

        var single = Defs.Change();
        Assert.Equal(1, single.AllSteps.Count);
        Assert.Equal("Flush DNS cache", single.AllSteps[0].Label, "an ordinary action is one step labelled with its title");

        var one = new[] { new ActionStep("Only", new CommandSpec("a.exe", Array.Empty<string>())) };
        Assert.Throws<ArgumentException>(() => ActionDefinition.Sequence("P", "T", "D", "Impact", one, requiresAdmin: false));

        var blankLabel = new[]
        {
            new ActionStep("", new CommandSpec("a.exe", Array.Empty<string>())),
            new ActionStep("B", new CommandSpec("b.exe", Array.Empty<string>()))
        };
        Assert.Throws<ArgumentException>(() => ActionDefinition.Sequence("P", "T", "D", "Impact", blankLabel, requiresAdmin: false));
        Assert.Throws<ArgumentException>(() => ActionDefinition.Sequence("P", "T", "D", " ", blankLabel, requiresAdmin: false));
    }
}
