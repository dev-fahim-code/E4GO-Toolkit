namespace E4GO.Core.Actions;

/// <summary>
/// What you get when the user's choice (an adapter, a service, a package...) is turned into an action:
/// either a ready <see cref="ActionDefinition"/> to hand to <see cref="ActionExecutor"/>, or a plain-language reason
/// why it was refused. Nothing is run when <see cref="IsValid"/> is false.
/// </summary>
public sealed class ActionRequest
{
    private ActionRequest(ActionDefinition? action, string? error)
    {
        Action = action;
        Error = error;
    }

    public ActionDefinition? Action { get; }

    public string? Error { get; }

    public bool IsValid => Action is not null;

    public static ActionRequest Ok(ActionDefinition action) =>
        new(action ?? throw new ArgumentNullException(nameof(action)), null);

    public static ActionRequest Fail(string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        return new ActionRequest(null, error);
    }
}
