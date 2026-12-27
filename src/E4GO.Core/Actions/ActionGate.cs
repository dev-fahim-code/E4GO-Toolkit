namespace E4GO.Core.Actions;

public sealed record SessionState(bool IsAdministrator, bool ReadOnlyMode);

public enum GateVerdict { Allowed, BlockedReadOnlyMode, BlockedNeedsAdministrator }

/// <summary>Decides whether an action may start at all. The UI also disables buttons, but this is the enforcement point.</summary>
public static class ActionGate
{
    public static GateVerdict Evaluate(ActionDefinition action, SessionState session)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(session);

        // Read-only mode comes first: elevating cannot help, so asking for it would mislead.
        if (session.ReadOnlyMode && action.Risk != RiskLevel.ReadOnly)
            return GateVerdict.BlockedReadOnlyMode;

        if (action.RequiresAdmin && !session.IsAdministrator)
            return GateVerdict.BlockedNeedsAdministrator;

        return GateVerdict.Allowed;
    }
}
