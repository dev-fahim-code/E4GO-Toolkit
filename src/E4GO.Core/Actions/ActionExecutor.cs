using System.Diagnostics;
using System.Globalization;
using E4GO.Core.Execution;

namespace E4GO.Core.Actions;

public interface IActionLog { void Write(string message); }

/// <summary>
/// What the user is asked to confirm. <paramref name="Context"/> is an extra sentence for questions that are not about the
/// action alone. <paramref name="CanSkip"/> marks an optional extra step (the restore-point offer): the prompt then offers
/// "yes", "skip" (answers "no") and "cancel" (answers null), and cancel stops everything.
/// </summary>
public sealed record ConfirmationRequest(ActionDefinition Action, ConfirmationMode Mode, string? Context = null, bool CanSkip = false);

public interface IConfirmationPrompt
{
    /// <summary>Returns what the user answered, or null if they closed the prompt.</summary>
    Task<string?> AskAsync(ConfirmationRequest request, CancellationToken cancellationToken);
}

public enum ExecutionOutcome
{
    Completed, CompletedWithWarnings, Failed, Declined,
    BlockedReadOnlyMode, BlockedNeedsAdministrator, TimedOut, Cancelled, FailedToStart, BlockedOtherAccount
}

public sealed record ExecutionResult(ExecutionOutcome Outcome, int? ExitCode, string Message, TimeSpan Duration);

/// <summary>
/// The single path every action takes: gate (read-only mode, administrator) -> confirm -> run -> log.
/// Everything the user should read, including the final status line, is reported through <c>output</c> so the
/// order on screen always matches the order things happened.
/// An unexpected exception from the runner, the prompt or in-process work never escapes: it becomes a failed result
/// and only the exception's type name is logged, because its text can contain file paths.
/// </summary>
public sealed class ActionExecutor
{
    private readonly ICommandRunner _runner;
    private readonly IActionLog _log;
    private readonly IConfirmationPrompt _prompt;
    private readonly ActionDefinition? _restorePointAction;

    /// <param name="restorePointAction">
    /// The action that creates a restore point. When given, actions that set
    /// <see cref="ActionDefinition.SuggestsRestorePoint"/> offer to run it first.
    /// </param>
    public ActionExecutor(ICommandRunner runner, IActionLog log, IConfirmationPrompt prompt, ActionDefinition? restorePointAction = null)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
        _restorePointAction = restorePointAction;
    }

    public async Task<ExecutionResult> ExecuteAsync(ActionDefinition action, SessionState session,
        IProgress<OutputLine>? output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(session);
        var clock = Stopwatch.StartNew();

        try
        {
            return await RunAsync(action, session, output, clock, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The user pressed Cancel while a prompt or a step was in flight.
            _log.Write($"Cancelled: {action.Title}");
            return Finish(output, clock, ExecutionOutcome.Cancelled, null, isError: false, $"[CANCELLED] {action.Title} was stopped.");
        }
        catch (Exception ex)
        {
            string type = ex.GetType().Name;
            _log.Write($"ERROR: {action.Title}: {type}");
            return Finish(output, clock, ExecutionOutcome.Failed, null, isError: true,
                $"[FAILED] {action.Title} stopped because of an unexpected error ({type}).");
        }
    }

    private async Task<ExecutionResult> RunAsync(ActionDefinition action, SessionState session,
        IProgress<OutputLine>? output, Stopwatch clock, CancellationToken cancellationToken)
    {
        _log.Write($"{action.Page} > {action.Title}");

        switch (ActionGate.Evaluate(action, session))
        {
            case GateVerdict.BlockedReadOnlyMode:
                _log.Write($"Blocked (read-only mode): {action.Title}");
                return Finish(output, clock, ExecutionOutcome.BlockedReadOnlyMode, null, isError: false,
                    "Blocked: read-only mode is on, so this action is disabled. Turn read-only mode off in Settings to run actions that change your PC.");
            case GateVerdict.BlockedNeedsAdministrator:
                _log.Write($"Blocked (needs administrator): {action.Title}");
                return Finish(output, clock, ExecutionOutcome.BlockedNeedsAdministrator, null, isError: false,
                    "Blocked: this action needs administrator rights. Use \"Restart as administrator\" and try again.");
            case GateVerdict.BlockedOtherAccount:
                _log.Write($"Blocked (different account): {action.Title}");
                return Finish(output, clock, ExecutionOutcome.BlockedOtherAccount, null, isError: false,
                    "Blocked: E4GO is running as a different account from the one signed in to Windows, so this would change that other account's files. " +
                    "Close E4GO, start it normally (without \"Restart as administrator\") and run this again.");
        }

        if (action.Confirmation != ConfirmationMode.None)
        {
            string? answer = await _prompt.AskAsync(new ConfirmationRequest(action, action.Confirmation), cancellationToken).ConfigureAwait(false);
            if (!ConfirmationRules.IsAccepted(action.Confirmation, answer))
            {
                _log.Write($"Declined: {action.Title}");
                return Finish(output, clock, ExecutionOutcome.Declined, null, isError: false, "Cancelled. Nothing was changed.");
            }

            _log.Write($"Confirmed: {action.Title}");

            if (action.SuggestsRestorePoint && _restorePointAction is not null
                && ActionGate.Evaluate(_restorePointAction, session) == GateVerdict.Allowed)
            {
                ExecutionResult? stopped = await OfferRestorePointAsync(action, output, clock, cancellationToken).ConfigureAwait(false);
                if (stopped is not null) return stopped;
            }

            // The time spent reading the dialogs (and making a restore point) is not the action's own:
            // "Completed in 41.2s" for a DNS flush that really took a second would be misleading.
            clock.Restart();
        }

        // An ordinary action has one step. A sequence stops at the first step that does not succeed,
        // so a later repair never runs on top of an earlier one that failed.
        IReadOnlyList<ActionStep> steps = action.AllSteps;
        bool isSequence = steps.Count > 1;
        CommandResult run = new(CommandStatus.Completed, 0, TimeSpan.Zero);
        TimeSpan ran = TimeSpan.Zero;
        int stepNumber = 0;
        foreach (ActionStep step in steps)
        {
            stepNumber++;
            if (isSequence)
                output?.Report(new OutputLine($"=== Step {stepNumber} of {steps.Count}: {step.Label} ==="));

            run = await RunStepAsync(action, step, output, cancellationToken).ConfigureAwait(false);
            ran += run.Duration;

            if (isSequence && run.Status == CommandStatus.Completed)
                _log.Write($"Step {stepNumber} of {steps.Count} ({step.Label}) exit code {run.ExitCode}");

            if (run.Status != CommandStatus.Completed || run.ExitCode != 0)
                break;
        }

        string at = isSequence ? $" at step {stepNumber} of {steps.Count}" : string.Empty;
        string skipped = isSequence && stepNumber < steps.Count ? " The remaining steps were not run." : string.Empty;
        string took = $" ({FormatDuration(ran)})";

        switch (run.Status)
        {
            case CommandStatus.FailedToStart:
                string why = OneLine(run.Error, 200);
                _log.Write($"FAILED to start{at}: {action.Title}{(why.Length > 0 ? " - " + why : string.Empty)}{took}");
                return Finish(output, clock, ExecutionOutcome.FailedToStart, null, isError: true,
                    $"[FAILED] {action.Title} could not be started{at}: {run.Error}{skipped}");
            case CommandStatus.TimedOut:
                _log.Write($"Timed out{at}: {action.Title}{took}");
                int seconds = (int)Math.Round((action.Timeout ?? run.Duration).TotalSeconds);
                return Finish(output, clock, ExecutionOutcome.TimedOut, null, isError: true,
                    $"[TIMED OUT] {action.Title} was stopped after {seconds} seconds{at}.{skipped}");
            case CommandStatus.Cancelled:
                _log.Write($"Cancelled{at}: {action.Title}{took}");
                return Finish(output, clock, ExecutionOutcome.Cancelled, null, isError: false,
                    $"[CANCELLED] {action.Title} was stopped{at}.{skipped}");
        }

        if (run.ExitCode == 0)
        {
            _log.Write($"OK: {action.Title}{took}");
            return Finish(output, clock, ExecutionOutcome.Completed, 0, isError: false, $"[OK] {action.Title}");
        }

        if (action.Risk == RiskLevel.ReadOnly)
        {
            // Diagnostics often exit non-zero when one sub-query is unavailable. The output above is still useful.
            _log.Write($"Warnings ({run.ExitCode}): {action.Title}{took}");
            return Finish(output, clock, ExecutionOutcome.CompletedWithWarnings, run.ExitCode, isError: false,
                $"[WARNING] {action.Title} finished with exit code {run.ExitCode}. Some details may be unavailable.");
        }

        _log.Write($"FAILED ({run.ExitCode}){at}: {action.Title}{took}");
        return Finish(output, clock, ExecutionOutcome.Failed, run.ExitCode, isError: true,
            $"[FAILED] {action.Title} (exit code {run.ExitCode}){at}.{skipped}");
    }

    /// <summary>
    /// Asks whether to create a restore point before <paramref name="action"/> and, if yes, creates it.
    /// Returns null to carry on with the action, or the result to return when the action must not run.
    /// </summary>
    private async Task<ExecutionResult?> OfferRestorePointAsync(ActionDefinition action,
        IProgress<OutputLine>? output, Stopwatch clock, CancellationToken cancellationToken)
    {
        ActionDefinition restore = _restorePointAction!;
        string? answer = await _prompt.AskAsync(new ConfirmationRequest(restore, ConfirmationMode.YesNo,
            $"\"{action.Title}\" changes Windows itself. A restore point lets you roll Windows back if something goes wrong.",
            CanSkip: true), cancellationToken).ConfigureAwait(false);

        // Closing the question is not the same as "skip": someone backing out must not start the repair.
        if (answer is null)
        {
            _log.Write($"Declined: {action.Title}");
            return Finish(output, clock, ExecutionOutcome.Declined, null, isError: false, "Cancelled. Nothing was changed.");
        }

        if (!ConfirmationRules.IsAccepted(ConfirmationMode.YesNo, answer))
        {
            _log.Write($"Restore point declined before: {action.Title}");
            return null;
        }

        output?.Report(new OutputLine($"=== Restore point (before {action.Title}) ==="));
        CommandResult run = new(CommandStatus.Completed, 0, TimeSpan.Zero);
        foreach (ActionStep step in restore.AllSteps)
        {
            run = await RunStepAsync(restore, step, output, cancellationToken).ConfigureAwait(false);
            if (run.Status != CommandStatus.Completed || run.ExitCode != 0) break;
        }

        if (run.Status == CommandStatus.Completed && run.ExitCode == 0)
        {
            _log.Write($"Restore point created before: {action.Title}");
            output?.Report(new OutputLine("[OK] Restore point created."));
            return null;
        }

        if (run.Status == CommandStatus.Cancelled)
        {
            _log.Write($"Cancelled: {action.Title}");
            return Finish(output, clock, ExecutionOutcome.Cancelled, null, isError: false,
                $"[CANCELLED] The restore point was stopped. {action.Title} was not run.");
        }

        _log.Write($"Restore point FAILED before: {action.Title}");
        output?.Report(new OutputLine("[FAILED] The restore point could not be created.", IsError: true));

        // Default answer is No: a repair that cannot be rolled back only goes ahead on a clear yes.
        string? carryOn = await _prompt.AskAsync(new ConfirmationRequest(action, ConfirmationMode.YesNo,
            "A restore point could not be created (Windows allows only one every 24 hours by default, and System Protection must be on). Continue without one?"),
            cancellationToken).ConfigureAwait(false);

        if (ConfirmationRules.IsAccepted(ConfirmationMode.YesNo, carryOn))
        {
            _log.Write($"Continued without a restore point: {action.Title}");
            return null;
        }

        _log.Write($"Declined (no restore point): {action.Title}");
        return Finish(output, clock, ExecutionOutcome.Declined, null, isError: false,
            "Cancelled. No restore point was created and nothing was changed.");
    }

    /// <summary>Runs one step: a program through the runner, or in-process work with the action's timeout and the user's cancel.</summary>
    private async Task<CommandResult> RunStepAsync(ActionDefinition owner, ActionStep step,
        IProgress<OutputLine>? output, CancellationToken cancellationToken)
    {
        if (step.Work is null)
            return await _runner.RunAsync(step.Command, owner.Timeout, output, cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (owner.Timeout is { } limit) linked.CancelAfter(limit);
        try
        {
            int code = await step.Work(new WorkContext(output, _log, linked.Token)).ConfigureAwait(false);
            return new CommandResult(CommandStatus.Completed, code, watch.Elapsed);
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            // Told apart by who pulled the plug: the caller's token means Cancel, the timer means timeout.
            return new CommandResult(cancellationToken.IsCancellationRequested ? CommandStatus.Cancelled : CommandStatus.TimedOut,
                -1, watch.Elapsed);
        }
    }

    private static ExecutionResult Finish(IProgress<OutputLine>? output, Stopwatch clock,
        ExecutionOutcome outcome, int? exitCode, bool isError, string message)
    {
        output?.Report(new OutputLine(message, isError));
        return new ExecutionResult(outcome, exitCode, message, clock.Elapsed);
    }

    // Invariant culture: "1,2s" in a German log would read as a different format from the same line on another PC.
    private static string FormatDuration(TimeSpan span) => span.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s";

    /// <summary>Error text from a failed start, flattened to one line so it cannot forge extra log lines.</summary>
    private static string OneLine(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        string flat = string.Join(' ', text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        return flat.Length <= maxLength ? flat : flat[..maxLength] + "...";
    }
}
