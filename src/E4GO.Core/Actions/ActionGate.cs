namespace E4GO.Core.Actions;

/// <param name="IsOtherAccount">The app runs as a different account from the one signed in (see <see cref="SignedInUser"/>).</param>
public sealed record SessionState(bool IsAdministrator, bool ReadOnlyMode, bool IsOtherAccount = false);

public enum GateVerdict { Allowed, BlockedReadOnlyMode, BlockedNeedsAdministrator, BlockedOtherAccount }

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

        if (session.IsOtherAccount && action.ActsOnUserProfile && action.Risk != RiskLevel.ReadOnly)
            return GateVerdict.BlockedOtherAccount;

        if (action.RequiresAdmin && !session.IsAdministrator)
            return GateVerdict.BlockedNeedsAdministrator;

        return GateVerdict.Allowed;
    }
}
