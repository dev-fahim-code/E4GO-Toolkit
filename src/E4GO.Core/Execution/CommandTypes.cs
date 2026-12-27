namespace E4GO.Core.Execution;

/// <summary>One line of process output. <see cref="IsError"/> is true for stderr and for status text.</summary>
public sealed record OutputLine(string Text, bool IsError = false);

public enum CommandStatus { Completed, TimedOut, Cancelled, FailedToStart }

public sealed record CommandResult(CommandStatus Status, int ExitCode, TimeSpan Duration, string? Error = null);
