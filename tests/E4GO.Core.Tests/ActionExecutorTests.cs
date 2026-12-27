using E4GO.Core.Actions;
using E4GO.Core.Execution;

namespace E4GO.Core.Tests;

public sealed class ActionExecutorTests
{
    private sealed class Rig
    {
        public FakeRunner Runner { get; } = new();
        public ListLog Log { get; } = new();
        public FakePrompt Prompt { get; } = new();
        public ListProgress Output { get; } = new();
        public ActionExecutor Executor { get; }

        public Rig() => Executor = new ActionExecutor(Runner, Log, Prompt);

        public Task<ExecutionResult> Run(ActionDefinition action, SessionState? session = null, CancellationToken ct = default)
            => Executor.ExecuteAsync(action, session ?? Defs.Admin, Output, ct);
    }

    [Test]
    public async Task Read_only_check_runs_without_asking_streams_output_and_logs_start_and_OK()
    {
        var rig = new Rig { Runner = { EmitLines = new[] { "line1", "line2" } } };
        var result = await rig.Run(Defs.Check());

        Assert.Equal(ExecutionOutcome.Completed, result.Outcome);
        Assert.Equal(0, rig.Prompt.Requests.Count, "read-only checks must never prompt");
        Assert.Equal(1, rig.Runner.Calls);
        Assert.Equal<TimeSpan?>(TimeSpan.FromSeconds(60), rig.Runner.LastTimeout, "the action's own timeout must reach the runner");
        Assert.SequenceEqual(new[] { "Network Tools > Show IP configuration", "OK: Show IP configuration (0.0s)" }, rig.Log.Messages);
        Assert.Equal("line1", rig.Output.Texts[0]);
        Assert.Equal("line2", rig.Output.Texts[1]);
        Assert.Contains("[OK]", rig.Output.Texts[^1], "the status footer must come after all process output");
    }

    [Test]
    public async Task Read_only_check_with_a_non_zero_exit_code_is_a_warning_not_a_failure()
    {
        var rig = new Rig { Runner = { Result = new CommandResult(CommandStatus.Completed, 1, TimeSpan.Zero) } };
        var result = await rig.Run(Defs.Check());

        Assert.Equal(ExecutionOutcome.CompletedWithWarnings, result.Outcome);
        Assert.Equal<int?>(1, result.ExitCode);
        Assert.Equal("Warnings (1): Show IP configuration (0.0s)", rig.Log.Messages[^1]);
        Assert.Contains("exit code 1", rig.Output.Texts[^1]);
    }

    [Test]
    public async Task Changing_action_asks_once_in_YesNo_mode_then_runs_when_confirmed()
    {
        var rig = new Rig { Prompt = { Answer = "y" } };
        var result = await rig.Run(Defs.Change());

        Assert.Equal(ExecutionOutcome.Completed, result.Outcome);
        Assert.Equal(1, rig.Prompt.Requests.Count);
        Assert.Equal(ConfirmationMode.YesNo, rig.Prompt.Requests[0].Mode);
        Assert.Equal("Flush DNS cache", rig.Prompt.Requests[0].Action.Title);
        Assert.Equal(1, rig.Runner.Calls);
        Assert.SequenceEqual(
            new[] { "Network Tools > Flush DNS cache", "Confirmed: Flush DNS cache", "OK: Flush DNS cache (0.0s)" },
            rig.Log.Messages);
    }

    [Test]
    public async Task Closing_the_prompt_declines_and_nothing_runs()
    {
        var rig = new Rig { Prompt = { Answer = null } };
        var result = await rig.Run(Defs.Change());

        Assert.Equal(ExecutionOutcome.Declined, result.Outcome);
        Assert.Equal(0, rig.Runner.Calls, "a declined action must never reach the runner");
        Assert.Equal("Declined: Flush DNS cache", rig.Log.Messages[^1]);
        Assert.Contains("Nothing was changed", rig.Output.Texts[^1]);
    }

    [Test]
    public async Task Answering_no_declines()
    {
        var rig = new Rig { Prompt = { Answer = "n" } };
        var result = await rig.Run(Defs.Change());

        Assert.Equal(ExecutionOutcome.Declined, result.Outcome);
        Assert.Equal(0, rig.Runner.Calls);
    }

    [Test]
    public async Task Destructive_action_needs_the_whole_word_YES_even_if_the_prompt_returns_y()
    {
        var weak = new Rig { Prompt = { Answer = "y" } };
        var weakResult = await weak.Run(Defs.Destructive());
        Assert.Equal(ExecutionOutcome.Declined, weakResult.Outcome);
        Assert.Equal(0, weak.Runner.Calls);
        Assert.Equal(ConfirmationMode.TypeYes, weak.Prompt.Requests[0].Mode);

        var strong = new Rig { Prompt = { Answer = "YES" } };
        var strongResult = await strong.Run(Defs.Destructive());
        Assert.Equal(ExecutionOutcome.Completed, strongResult.Outcome);
        Assert.Equal(1, strong.Runner.Calls);
    }

    [Test]
    public async Task Read_only_mode_blocks_changes_without_asking_or_running()
    {
        var rig = new Rig { Prompt = { Answer = "yes" } };
        var result = await rig.Run(Defs.Change(), Defs.ReadOnlyAdmin);

        Assert.Equal(ExecutionOutcome.BlockedReadOnlyMode, result.Outcome);
        Assert.Equal(0, rig.Prompt.Requests.Count, "do not ask the user to confirm something that cannot run");
        Assert.Equal(0, rig.Runner.Calls);
        Assert.SequenceEqual(new[] { "Network Tools > Flush DNS cache", "Blocked (read-only mode): Flush DNS cache" }, rig.Log.Messages);
        Assert.Contains("read-only", rig.Output.Texts[^1]);
    }

    [Test]
    public async Task Read_only_mode_still_runs_read_only_checks()
    {
        var rig = new Rig();
        var result = await rig.Run(Defs.Check(), Defs.ReadOnlyStandard);

        Assert.Equal(ExecutionOutcome.Completed, result.Outcome);
        Assert.Equal(1, rig.Runner.Calls);
    }

    [Test]
    public async Task Action_needing_admin_is_blocked_for_a_standard_user_without_asking()
    {
        var rig = new Rig { Prompt = { Answer = "yes" } };
        var result = await rig.Run(Defs.Change(requiresAdmin: true), Defs.StandardUser);

        Assert.Equal(ExecutionOutcome.BlockedNeedsAdministrator, result.Outcome);
        Assert.Equal(0, rig.Prompt.Requests.Count);
        Assert.Equal(0, rig.Runner.Calls);
        Assert.Equal("Blocked (needs administrator): Flush DNS cache", rig.Log.Messages[^1]);
        Assert.Contains("administrator", rig.Output.Texts[^1]);
    }

    [Test]
    public async Task Non_zero_exit_of_a_changing_action_is_a_failure_with_the_exit_code()
    {
        var rig = new Rig
        {
            Prompt = { Answer = "y" },
            Runner = { Result = new CommandResult(CommandStatus.Completed, 5, TimeSpan.Zero) }
        };
        var result = await rig.Run(Defs.Change());

        Assert.Equal(ExecutionOutcome.Failed, result.Outcome);
        Assert.Equal<int?>(5, result.ExitCode);
        Assert.Equal("FAILED (5): Flush DNS cache (0.0s)", rig.Log.Messages[^1]);
        Assert.Contains("[FAILED]", rig.Output.Texts[^1]);
    }

    [Test]
    public async Task Timeouts_cancellations_and_start_failures_are_reported_distinctly()
    {
        var timedOut = new Rig { Runner = { Result = new CommandResult(CommandStatus.TimedOut, -1, TimeSpan.FromSeconds(60)) } };
        Assert.Equal(ExecutionOutcome.TimedOut, (await timedOut.Run(Defs.Check())).Outcome);
        Assert.Equal("Timed out: Show IP configuration (60.0s)", timedOut.Log.Messages[^1]);

        var cancelled = new Rig { Runner = { Result = new CommandResult(CommandStatus.Cancelled, -1, TimeSpan.Zero) } };
        Assert.Equal(ExecutionOutcome.Cancelled, (await cancelled.Run(Defs.Check())).Outcome);
        Assert.Equal("Cancelled: Show IP configuration (0.0s)", cancelled.Log.Messages[^1]);

        var failedToStart = new Rig { Runner = { Result = new CommandResult(CommandStatus.FailedToStart, -1, TimeSpan.Zero, "The system cannot find the file specified") } };
        var started = await failedToStart.Run(Defs.Check());
        Assert.Equal(ExecutionOutcome.FailedToStart, started.Outcome);
        Assert.Contains("cannot find the file", started.Message, "the reason must be visible to the user");
        Assert.Equal("FAILED to start: Show IP configuration - The system cannot find the file specified (0.0s)", failedToStart.Log.Messages[^1], "the log must say why, not only that it failed");
    }

    [Test]
    public async Task The_cancel_token_reaches_the_runner_so_the_Cancel_button_can_stop_the_process()
    {
        using var cts = new CancellationTokenSource();
        var rig = new Rig();
        await rig.Run(Defs.Check(), ct: cts.Token);

        Assert.True(rig.Runner.LastToken == cts.Token, "the executor must pass the caller's token to the runner unchanged");
    }

    [Test]
    public async Task Changing_actions_have_no_timeout_unless_the_action_defines_one()
    {
        var rig = new Rig { Prompt = { Answer = "y" } };
        await rig.Run(Defs.Change());

        Assert.Equal<TimeSpan?>(null, rig.Runner.LastTimeout);
    }
}
