using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using E4GO.Core.Actions;

namespace E4GO.Core.Execution;

/// <summary>
/// Starts a program without a window or shell, streams its output line by line, and stops the whole process tree
/// on timeout or cancel. Arguments are passed as a list, so nothing is ever re-parsed by cmd.exe.
/// </summary>
public sealed class ProcessCommandRunner : ICommandRunner
{
    private static readonly TimeSpan DefaultGrace = TimeSpan.FromSeconds(5);

    // Every program started by any runner, so the app can stop them if it exits or crashes while a repair is still running.
    // Process objects (not ids) are stored: a Kill goes through the open handle, so a recycled process id can never be hit.
    private static readonly ConcurrentDictionary<Process, byte> Running = new();

    private readonly TimeSpan _grace;

    /// <param name="grace">How long to wait for output pipes to close after the program ended or was stopped. Tests shorten it.</param>
    public ProcessCommandRunner(TimeSpan? grace = null) => _grace = grace ?? DefaultGrace;

    /// <summary>Number of programs this process has started and not yet seen finish.</summary>
    public static int RunningCount => Running.Count;

    /// <summary>
    /// Stops every program (and its children) that is still running. Called when the app exits or crashes so that
    /// sfc, dism and similar tools are not left running with nobody watching them.
    /// </summary>
    public static void StopAll()
    {
        foreach (Process process in Running.Keys.ToArray())
            KillTree(process);
    }

    public async Task<CommandResult> RunAsync(CommandSpec spec, TimeSpan? timeout, IProgress<OutputLine>? output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        // A zero or negative limit would stop the program the moment it starts. That is a caller bug, not a request.
        if (timeout is { } requested && requested <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "The timeout must be longer than zero, or null for no limit.");
        var clock = Stopwatch.StartNew();

        if (cancellationToken.IsCancellationRequested)
            return new CommandResult(CommandStatus.Cancelled, -1, clock.Elapsed);

        var startInfo = new ProcessStartInfo
        {
            FileName = ExecutableResolver.Resolve(spec.FileName, OperatingSystem.IsWindows(), Environment.SystemDirectory, File.Exists),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = spec.OutputEncoding ?? Encoding.UTF8,
            StandardErrorEncoding = spec.OutputEncoding ?? Encoding.UTF8
        };
        foreach (string argument in spec.Arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
                return new CommandResult(CommandStatus.FailedToStart, -1, clock.Elapsed, "The program could not be started.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException or DirectoryNotFoundException)
        {
            return new CommandResult(CommandStatus.FailedToStart, -1, clock.Elapsed, ex.Message);
        }

        Running[process] = 0;
        try
        {
            // Nothing is ever sent to the program. Closing stdin stops tools that wait for input from hanging.
            try { process.StandardInput.Close(); }
            catch (IOException) { }

            var gate = new OutputGate(output);
            try
            {
                Task stdout = PumpAsync(process.StandardOutput, isError: false, gate);
                Task stderr = PumpAsync(process.StandardError, isError: true, gate);

                using var timeoutSource = timeout is { } limit ? new CancellationTokenSource(limit) : new CancellationTokenSource();
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

                var status = CommandStatus.Completed;
                try
                {
                    await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    status = cancellationToken.IsCancellationRequested ? CommandStatus.Cancelled : CommandStatus.TimedOut;
                    KillTree(process);
                    using var grace = new CancellationTokenSource(_grace);
                    try { await process.WaitForExitAsync(grace.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                }

                try { await Task.WhenAll(stdout, stderr).WaitAsync(_grace).ConfigureAwait(false); }
                catch (TimeoutException) { /* A background child kept the pipe open. Stop waiting for it. */ }

                int exitCode = status == CommandStatus.Completed ? process.ExitCode : -1;
                return new CommandResult(status, exitCode, clock.Elapsed);
            }
            finally
            {
                // From here on the run is over: a lingering child must not be able to write into the next action's output.
                gate.Close();
            }
        }
        finally
        {
            Running.TryRemove(process, out _);
        }
    }

    private static async Task PumpAsync(StreamReader reader, bool isError, OutputGate gate)
    {
        try
        {
            string? line;
            while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) is not null)
                gate.Report(new OutputLine(line, isError));
        }
        catch (IOException) { /* The pipe closed because the process was stopped. */ }
        catch (ObjectDisposedException) { }
    }

    /// <summary>Forwards lines to the caller until the run ends, then silently drops everything.</summary>
    private sealed class OutputGate(IProgress<OutputLine>? inner)
    {
        private volatile bool _closed;

        public void Report(OutputLine line)
        {
            if (!_closed) inner?.Report(line);
        }

        public void Close() => _closed = true;
    }

    private static void KillTree(Process process)
    {
        try { process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { /* Already exited. */ }
        catch (Win32Exception) { /* Access denied or already gone; the caller stops waiting after a grace period. */ }
    }
}
