using E4GO.Core.Actions;
using E4GO.Core.Execution;

namespace E4GO.Core.Tests;

/// <summary>
/// Actions that run inside the app (the file cleaners) take the same gate -> confirm -> run -> log path as programs, and the
/// executor offers a restore point before risky repairs.
/// </summary>
public sealed class InProcessAndRestorePointTests
{
    private sealed class Rig
    {
        public FakeRunner Runner { get; } = new();
        public ListLog Log { get; } = new();
        public FakePrompt Prompt { get; } = new();
        public ListProgress Output { get; } = new();
        public ActionExecutor Executor { get; }

        public Rig(ActionDefinition? restorePointOffer = null) => Executor = new ActionExecutor(Runner, Log, Prompt, restorePointOffer);

        public Task<ExecutionResult> Run(ActionDefinition action, SessionState? session = null, CancellationToken ct = default)
            => Executor.ExecuteAsync(action, session ?? Defs.Admin, Output, ct);
    }

    // In-process work is timed with a real clock, so its log lines end in a measured "(0.0s)".
    private static string NoDuration(string line) => System.Text.RegularExpressions.Regex.Replace(line, @" \(\d+\.\ds\)$", "");

    private static ActionDefinition Work(InProcessWork work, bool destructive = false, bool requiresAdmin = false, TimeSpan? timeout = null) =>
        ActionDefinition.ChangeWork("Cleanup & Optimization", "Clean cache", "Cleans.", "Deletes cache files.", work, requiresAdmin, destructive) with { Timeout = timeout };

    private static ActionDefinition Risky() =>
        Defs.Change(requiresAdmin: true) with { SuggestsRestorePoint = true };

    private static ActionDefinition Offer() =>
        ActionDefinition.Change("System Repair", "Create a restore point", "Creates one.", "Creates a restore point.",
            new CommandSpec("powershell.exe", new[] { "-Command", "restore" }), requiresAdmin: true);

    private static readonly CommandResult Ok = new(CommandStatus.Completed, 0, TimeSpan.Zero);
    private static readonly CommandResult Bad = new(CommandStatus.Completed, 1, TimeSpan.Zero);

    // ---- in-process work -------------------------------------------------------------------------------------------

    [Test]
    public async Task In_process_work_runs_without_starting_a_program_and_reports_output_and_the_exit_code()
    {
        var rig = new Rig { Prompt = { Answer = "y" } };
        var result = await rig.Run(Work(ctx => { ctx.Say("cleaned 3 files"); return Task.FromResult(0); }));

        Assert.Equal(ExecutionOutcome.Completed, result.Outcome);
        Assert.Equal(0, rig.Runner.Calls, "no program may be started for in-process work");
        Assert.Equal("cleaned 3 files", rig.Output.Texts[0]);
        Assert.Contains("[OK]", rig.Output.Texts[^1]);
        Assert.Equal("OK: Clean cache", NoDuration(rig.Log.Messages[^1]));
    }

    [Test]
    public async Task A_non_zero_exit_code_from_in_process_work_is_a_failure()
    {
        var rig = new Rig { Prompt = { Answer = "y" } };
        var result = await rig.Run(Work(_ => Task.FromResult(2)));

        Assert.Equal(ExecutionOutcome.Failed, result.Outcome);
        Assert.Equal<int?>(2, result.ExitCode);
        Assert.Equal("FAILED (2): Clean cache", NoDuration(rig.Log.Messages[^1]));
    }

    [Test]
    public async Task An_exception_inside_in_process_work_becomes_a_failed_result_and_is_logged_by_type_only()
    {
        var rig = new Rig { Prompt = { Answer = "y" } };
        var result = await rig.Run(Work(_ => throw new InvalidOperationException("secret path C:\\Users\\bob")));

        Assert.Equal(ExecutionOutcome.Failed, result.Outcome);
        Assert.Contains("unexpected error", rig.Output.Texts[^1]);
        Assert.Equal("ERROR: Clean cache: InvalidOperationException", rig.Log.Messages[^1]);
        Assert.False(rig.Log.Messages.Any(m => m.Contains("bob")), "exception text can hold paths and must stay out of the log");
    }

    [Test]
    public async Task Cancelling_in_process_work_returns_cancelled_and_stops_the_work()
    {
        using var cts = new CancellationTokenSource();
        var rig = new Rig { Prompt = { Answer = "y" } };
        Task<ExecutionResult> run = rig.Run(Work(async ctx =>
        {
            ctx.Say("started");
            await Task.Delay(TimeSpan.FromSeconds(30), ctx.CancellationToken);
            return 0;
        }), ct: cts.Token);

        await Task.Delay(100);
        cts.Cancel();
        var result = await run;

        Assert.Equal(ExecutionOutcome.Cancelled, result.Outcome);
        Assert.Equal("Cancelled: Clean cache", NoDuration(rig.Log.Messages[^1]));
    }

    [Test]
    public async Task In_process_work_obeys_the_action_timeout()
    {
        var rig = new Rig { Prompt = { Answer = "y" } };
        var result = await rig.Run(Work(async ctx => { await Task.Delay(TimeSpan.FromSeconds(30), ctx.CancellationToken); return 0; },
            timeout: TimeSpan.FromMilliseconds(150)));

        Assert.Equal(ExecutionOutcome.TimedOut, result.Outcome);
    }

    [Test]
    public async Task In_process_work_is_blocked_by_read_only_mode_and_by_a_missing_administrator_and_never_runs()
    {
        bool ran = false;
        var rig = new Rig { Prompt = { Answer = "y" } };

        var readOnly = await rig.Run(Work(_ => { ran = true; return Task.FromResult(0); }), Defs.ReadOnlyAdmin);
        var needsAdmin = await rig.Run(Work(_ => { ran = true; return Task.FromResult(0); }, requiresAdmin: true), Defs.StandardUser);

        Assert.Equal(ExecutionOutcome.BlockedReadOnlyMode, readOnly.Outcome);
        Assert.Equal(ExecutionOutcome.BlockedNeedsAdministrator, needsAdmin.Outcome);
        Assert.False(ran, "blocked work must never start");
        Assert.Equal(0, rig.Prompt.Requests.Count, "blocked actions must not ask for confirmation first");
    }

    [Test]
    public async Task Destructive_in_process_work_needs_the_whole_word_YES_and_a_refusal_runs_nothing()
    {
        bool ran = false;
        var rig = new Rig { Prompt = { Answer = "y" } };
        var result = await rig.Run(Work(_ => { ran = true; return Task.FromResult(0); }, destructive: true));

        Assert.Equal(ExecutionOutcome.Declined, result.Outcome);
        Assert.False(ran, "'y' is not enough for a destructive action");
        Assert.Equal(ConfirmationMode.TypeYes, rig.Prompt.Requests.Single().Mode);
    }

    [Test]
    public async Task In_process_work_can_write_to_the_action_log()
    {
        var rig = new Rig { Prompt = { Answer = "y" } };
        await rig.Run(Work(ctx => { ctx.Log.Write("Cleanup: 3 files"); return Task.FromResult(0); }));

        Assert.True(rig.Log.Messages.Contains("Cleanup: 3 files"), "the work must be able to log its numbers");
    }

    [Test]
    public async Task A_runner_that_throws_gives_a_failed_result_instead_of_escaping()
    {
        var rig = new Rig { Runner = { Throw = new InvalidOperationException("boom") } };
        var result = await rig.Run(Defs.Check());

        Assert.Equal(ExecutionOutcome.Failed, result.Outcome);
        Assert.Equal("ERROR: Show IP configuration: InvalidOperationException", rig.Log.Messages[^1]);
    }

    [Test]
    public void ChangeWork_validates_its_input_and_carries_the_work_in_its_only_step()
    {
        InProcessWork work = _ => Task.FromResult(0);
        var action = ActionDefinition.ChangeWork("Cleanup & Optimization", "Clean cache", "d", "impact", work, requiresAdmin: false, destructive: true);

        Assert.Equal(RiskLevel.Destructive, action.Risk);
        Assert.True(ReferenceEquals(work, action.AllSteps.Single().Work), "the step must carry the work");
        Assert.Throws<ArgumentException>(() => ActionDefinition.ChangeWork("p", "t", "d", " ", work, false));
        Assert.Throws<ArgumentNullException>(() => ActionDefinition.ChangeWork("p", "t", "d", "impact", null!, false));
        Assert.False(action.SuggestsRestorePoint, "only system repairs suggest a restore point");
    }

    // ---- restore point offer ---------------------------------------------------------------------------------------

    [Test]
    public async Task A_risky_action_offers_a_restore_point_and_runs_it_first_when_accepted()
    {
        var rig = new Rig(Offer());
        rig.Prompt.Script.Enqueue("y"); // the action itself
        rig.Prompt.Script.Enqueue("y"); // the restore point offer
        var result = await rig.Run(Risky());

        Assert.Equal(ExecutionOutcome.Completed, result.Outcome);
        Assert.Equal(2, rig.Runner.Calls);
        Assert.Equal("powershell.exe", rig.Runner.Specs[0].FileName, "the restore point must be created before the repair");
        Assert.Equal("ipconfig.exe", rig.Runner.Specs[1].FileName);
        Assert.Equal(2, rig.Prompt.Requests.Count);
        Assert.Equal("Create a restore point", rig.Prompt.Requests[1].Action.Title);
        Assert.Equal(ConfirmationMode.YesNo, rig.Prompt.Requests[1].Mode);
        Assert.True(rig.Prompt.Requests[1].CanSkip, "the offer must be shown with a separate Skip button");
        Assert.Contains("Flush DNS cache", rig.Prompt.Requests[1].Context ?? "", "the offer must say which action it is for");
        Assert.True(rig.Output.Texts.Any(t => t.Contains("Restore point")), "the output must show the restore point stage");
    }

    [Test]
    public async Task Declining_the_restore_point_still_runs_the_action_and_logs_the_choice()
    {
        var rig = new Rig(Offer());
        rig.Prompt.Script.Enqueue("y");
        rig.Prompt.Script.Enqueue("n");
        var result = await rig.Run(Risky());

        Assert.Equal(ExecutionOutcome.Completed, result.Outcome);
        Assert.Equal(1, rig.Runner.Calls);
        Assert.Equal("ipconfig.exe", rig.Runner.LastSpec!.FileName);
        Assert.True(rig.Log.Messages.Contains("Restore point declined before: Flush DNS cache"));
    }

    [Test]
    public async Task Closing_the_restore_point_question_runs_nothing()
    {
        var rig = new Rig(Offer());
        rig.Prompt.Script.Enqueue("y");  // the action itself
        rig.Prompt.Script.Enqueue(null); // the offer was closed with Esc or the close button
        var result = await rig.Run(Risky());

        Assert.Equal(ExecutionOutcome.Declined, result.Outcome);
        Assert.Equal(0, rig.Runner.Calls, "backing out of the offer must not start the repair");
    }

    [Test]
    public async Task A_failed_restore_point_asks_whether_to_continue_and_stops_when_the_user_says_no()
    {
        var rig = new Rig(Offer());
        rig.Prompt.Script.Enqueue("y"); // action
        rig.Prompt.Script.Enqueue("y"); // offer
        rig.Prompt.Script.Enqueue("n"); // continue anyway?
        rig.Runner.Results.Enqueue(Bad);
        var result = await rig.Run(Risky());

        Assert.Equal(ExecutionOutcome.Declined, result.Outcome);
        Assert.Equal(1, rig.Runner.Calls, "the repair must not run after a failed restore point the user did not accept");
        Assert.Contains("restore point", result.Message);
        Assert.Equal("Flush DNS cache", rig.Prompt.Requests[2].Action.Title, "the follow-up question is about the repair itself");
        Assert.Contains("could not be created", rig.Prompt.Requests[2].Context ?? "");
        Assert.Equal(ConfirmationMode.YesNo, rig.Prompt.Requests[2].Mode);
    }

    [Test]
    public async Task A_failed_restore_point_does_not_block_the_action_when_the_user_chooses_to_continue()
    {
        var rig = new Rig(Offer());
        rig.Prompt.Script.Enqueue("y");
        rig.Prompt.Script.Enqueue("y");
        rig.Prompt.Script.Enqueue("y");
        rig.Runner.Results.Enqueue(Bad);
        var result = await rig.Run(Risky());

        Assert.Equal(ExecutionOutcome.Completed, result.Outcome);
        Assert.Equal(2, rig.Runner.Calls);
        Assert.True(rig.Log.Messages.Contains("Continued without a restore point: Flush DNS cache"));
    }

    [Test]
    public async Task Cancelling_during_the_restore_point_stops_everything()
    {
        var rig = new Rig(Offer());
        rig.Prompt.Script.Enqueue("y");
        rig.Prompt.Script.Enqueue("y");
        rig.Runner.Results.Enqueue(new CommandResult(CommandStatus.Cancelled, -1, TimeSpan.Zero));
        var result = await rig.Run(Risky());

        Assert.Equal(ExecutionOutcome.Cancelled, result.Outcome);
        Assert.Equal(1, rig.Runner.Calls);
        Assert.Equal(2, rig.Prompt.Requests.Count, "no 'continue anyway' question after the user pressed Cancel");
    }

    [Test]
    public async Task Actions_that_do_not_ask_for_it_and_executors_without_an_offer_never_prompt_for_a_restore_point()
    {
        var plain = new Rig(Offer()) { Prompt = { Answer = "y" } };
        await plain.Run(Defs.Change(requiresAdmin: true));
        Assert.Equal(1, plain.Prompt.Requests.Count, "an action that does not suggest a restore point asks only its own question");

        var noOffer = new Rig { Prompt = { Answer = "y" } };
        await noOffer.Run(Risky());
        Assert.Equal(1, noOffer.Prompt.Requests.Count, "without a configured offer there is nothing to ask");
    }

    [Test]
    public async Task The_restore_point_question_comes_after_the_gate_so_a_blocked_action_asks_nothing()
    {
        var rig = new Rig(Offer()) { Prompt = { Answer = "y" } };
        var result = await rig.Run(Risky(), Defs.StandardUser);

        Assert.Equal(ExecutionOutcome.BlockedNeedsAdministrator, result.Outcome);
        Assert.Equal(0, rig.Prompt.Requests.Count);
    }

    [Test]
    public async Task Declining_the_action_itself_never_offers_a_restore_point()
    {
        var rig = new Rig(Offer()) { Prompt = { Answer = "n" } };
        var result = await rig.Run(Risky());

        Assert.Equal(ExecutionOutcome.Declined, result.Outcome);
        Assert.Equal(1, rig.Prompt.Requests.Count);
    }
}
