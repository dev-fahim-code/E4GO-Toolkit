using System.Diagnostics;
using System.Text;
using E4GO.Core.Actions;
using E4GO.Core.Execution;

namespace E4GO.Core.Tests;

/// <summary>These tests start real processes (cmd.exe on Windows, /bin/sh elsewhere).</summary>
public sealed class ProcessCommandRunnerTests
{
    private static Task<CommandResult> Run(CommandSpec spec, ListProgress? progress = null, TimeSpan? timeout = null, CancellationToken ct = default)
        => new ProcessCommandRunner().RunAsync(spec, timeout, progress, ct);

    [Test]
    public async Task Output_that_arrives_after_the_run_has_returned_is_dropped()
    {
        // A background child keeps the output pipe open after the main program has exited. The runner stops waiting after its
        // grace period, and whatever the child prints later must not reach the screen (it would land after [CANCELLED] or
        // inside the next action's output box).
        if (OperatingSystem.IsWindows()) return; // needs a detached background child; /bin/sh syntax

        var progress = new ListProgress();
        var runner = new ProcessCommandRunner(grace: TimeSpan.FromMilliseconds(300));
        var result = await runner.RunAsync(Shell.Run("(sleep 2; echo late) & echo early"), null, progress, CancellationToken.None);
        Assert.Equal(CommandStatus.Completed, result.Status);

        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.SequenceEqual(new[] { "early" }, progress.Texts, "a line printed after RunAsync returned must be dropped");
    }

    [Test]
    public async Task StopAll_stops_every_running_process_so_a_crash_or_exit_leaves_no_orphans()
    {
        int baseline = ProcessCommandRunner.RunningCount;
        Task<CommandResult> run = Run(Shell.Run(Shell.Sleep(30)));

        DateTime giveUp = DateTime.UtcNow.AddSeconds(5);
        while (ProcessCommandRunner.RunningCount <= baseline && DateTime.UtcNow < giveUp)
            await Task.Delay(20);
        Assert.True(ProcessCommandRunner.RunningCount > baseline, "the started process must be tracked while it runs");

        ProcessCommandRunner.StopAll();

        Task finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.True(ReferenceEquals(finished, run), "StopAll must end the run well before the 30 second sleep");
        Assert.Equal(baseline, ProcessCommandRunner.RunningCount, "finished runs must be forgotten");
    }

    [Test]
    public async Task A_finished_run_is_not_tracked_any_more()
    {
        int baseline = ProcessCommandRunner.RunningCount;
        await Run(Shell.Run("exit 0"));
        Assert.Equal(baseline, ProcessCommandRunner.RunningCount);
    }

    [Test]
    public async Task A_timeout_that_is_zero_or_negative_is_rejected_instead_of_killing_the_program_at_once()
    {
        foreach (TimeSpan bad in new[] { TimeSpan.Zero, TimeSpan.FromSeconds(-1) })
        {
            try { await Run(Shell.Run("exit 0"), timeout: bad); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new AssertionException($"A timeout of {bad} must be rejected.");
        }
    }

    [Test]
    public async Task Streams_stdout_lines_in_order_and_reports_exit_code_zero()
    {
        var progress = new ListProgress();
        var result = await Run(Shell.Run(Shell.Then("echo one", "echo two")), progress);

        Assert.Equal(CommandStatus.Completed, result.Status);
        Assert.Equal(0, result.ExitCode);
        Assert.SequenceEqual(new[] { "one", "two" }, progress.Texts);
        Assert.False(progress.Lines.Any(l => l.IsError), "stdout must not be flagged as an error");
    }

    [Test]
    public async Task Propagates_a_non_zero_exit_code()
    {
        var result = await Run(Shell.Run("exit 3"));
        Assert.Equal(CommandStatus.Completed, result.Status);
        Assert.Equal(3, result.ExitCode);
    }

    [Test]
    public async Task Flags_stderr_lines_as_errors()
    {
        var progress = new ListProgress();
        await Run(Shell.Run("echo oops>&2"), progress);

        var line = progress.Lines.Single();
        Assert.Equal("oops", line.Text.Trim());
        Assert.True(line.IsError, "stderr lines must be flagged");
    }

    [Test]
    public async Task Delivers_output_while_the_process_is_still_running()
    {
        var progress = new ListProgress();
        var result = await Run(Shell.Run(Shell.Then("echo first", Shell.Sleep(2), "echo second")), progress);
        DateTime finished = DateTime.UtcNow;

        Assert.Equal(CommandStatus.Completed, result.Status);
        Assert.SequenceEqual(new[] { "first", "second" }, progress.Texts);
        Assert.True(progress.FirstAt!.Value <= finished - TimeSpan.FromMilliseconds(1000),
            "the first line must arrive well before the process ends (live output for SFC/DISM)");
    }

    [Test]
    public async Task Stops_the_process_when_the_timeout_expires()
    {
        var sw = Stopwatch.StartNew();
        var result = await Run(Shell.Run(Shell.Sleep(30)), timeout: TimeSpan.FromMilliseconds(500));

        Assert.Equal(CommandStatus.TimedOut, result.Status);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"timeout must kill the process promptly, took {sw.Elapsed}");
    }

    [Test]
    public async Task Stops_the_process_when_the_user_cancels()
    {
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromMilliseconds(400));
        var sw = Stopwatch.StartNew();
        var result = await Run(Shell.Run(Shell.Sleep(30)), ct: cts.Token);

        Assert.Equal(CommandStatus.Cancelled, result.Status);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"cancel must kill the process promptly, took {sw.Elapsed}");
    }

    [Test]
    public async Task An_already_cancelled_token_never_starts_the_process()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var progress = new ListProgress();
        var result = await Run(Shell.Run("echo should-not-run"), progress, ct: cts.Token);

        Assert.Equal(CommandStatus.Cancelled, result.Status);
        Assert.Equal(0, progress.Lines.Count, "no output expected because nothing should have started");
    }

    [Test]
    public async Task Reports_FailedToStart_with_a_reason_when_the_program_does_not_exist()
    {
        var result = await Run(new CommandSpec("definitely-not-a-real-program-xyz", Array.Empty<string>()));

        Assert.Equal(CommandStatus.FailedToStart, result.Status);
        Assert.True(!string.IsNullOrWhiteSpace(result.Error), "an error message is required so the user sees why");
    }

    [Test]
    public async Task A_program_waiting_for_input_does_not_hang_because_stdin_is_closed()
    {
        var result = await Run(new CommandSpec("sort", Array.Empty<string>()), timeout: TimeSpan.FromSeconds(10));

        Assert.Equal(CommandStatus.Completed, result.Status);
        Assert.Equal(0, result.ExitCode);
    }

    [Test]
    public async Task Decodes_output_using_the_encoding_the_command_declares()
    {
        // sfc.exe prints UTF-16 even when redirected; decoded as UTF-8, every character would be followed by a NUL.
        using var dir = new TempDir();
        string file = dir.File("utf16.txt");
        File.WriteAllBytes(file, Encoding.Unicode.GetBytes("Beginning system scan.\r\nVerification 5% complete.\r\n"));
        // The path is its own argument: quotes inside a cmd.exe /c script get escaped as \" by ArgumentList, which cmd.exe rejects.
        var spec = OperatingSystem.IsWindows()
            ? new CommandSpec("cmd.exe", new[] { "/d", "/c", "type", file }, Encoding.Unicode)
            : new CommandSpec("/bin/sh", new[] { "-c", "cat \"$1\"", "sh", file }, Encoding.Unicode);

        var progress = new ListProgress();
        var result = await Run(spec, progress);

        Assert.Equal(CommandStatus.Completed, result.Status);
        Assert.SequenceEqual(new[] { "Beginning system scan.", "Verification 5% complete." }, progress.Texts);
        Assert.False(progress.Lines.Any(l => l.Text.Contains('\0')), "no NUL characters may reach the output");
    }
}
