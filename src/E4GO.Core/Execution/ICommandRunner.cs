using E4GO.Core.Actions;

namespace E4GO.Core.Execution;

public interface ICommandRunner
{
    Task<CommandResult> RunAsync(CommandSpec spec, TimeSpan? timeout, IProgress<OutputLine>? output, CancellationToken cancellationToken);
}
