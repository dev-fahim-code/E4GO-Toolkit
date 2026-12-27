using E4GO.Core.Execution;

namespace E4GO.Core.Actions;

/// <summary>Work that runs inside the app instead of in a child program. Returns an exit code: 0 is success.</summary>
public delegate Task<int> InProcessWork(WorkContext context);

/// <summary>What in-process work may use: the output pane, the action log and the cancel/timeout signal.</summary>
public sealed class WorkContext
{
    private readonly IProgress<OutputLine>? _output;

    public WorkContext(IProgress<OutputLine>? output, IActionLog log, CancellationToken cancellationToken)
    {
        _output = output;
        Log = log ?? throw new ArgumentNullException(nameof(log));
        CancellationToken = cancellationToken;
    }

    public IActionLog Log { get; }

    /// <summary>Cancelled when the user presses Cancel or the action's timeout runs out. Work must check it between files.</summary>
    public CancellationToken CancellationToken { get; }

    public void Say(string text, bool isError = false) => _output?.Report(new OutputLine(text, isError));
}
