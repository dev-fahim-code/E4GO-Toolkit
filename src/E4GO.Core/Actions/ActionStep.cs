namespace E4GO.Core.Actions;

/// <summary>
/// One step inside an action. <paramref name="Label"/> is shown in the output and the log.
/// A step is either a program (<paramref name="Command"/>) or, when <paramref name="Work"/> is set, code that runs inside the app
/// (the file cleaners); in that case <paramref name="Command"/> is only a placeholder and is never started.
/// </summary>
public sealed record ActionStep(string Label, CommandSpec Command, InProcessWork? Work = null);
