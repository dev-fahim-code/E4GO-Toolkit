namespace E4GO.Core.Actions;

/// <summary>
/// The confirmation policy. The default answer is always "No": anything that is not a clear yes is a refusal.
/// </summary>
public static class ConfirmationRules
{
    public static ConfirmationMode For(RiskLevel risk) => risk switch
    {
        RiskLevel.ReadOnly => ConfirmationMode.None,
        RiskLevel.Changes => ConfirmationMode.YesNo,
        RiskLevel.Destructive => ConfirmationMode.TypeYes,
        _ => throw new ArgumentOutOfRangeException(nameof(risk), risk, "Unknown risk level.")
    };

    public static bool IsAccepted(ConfirmationMode mode, string? answer)
    {
        string text = answer?.Trim() ?? string.Empty;
        return mode switch
        {
            ConfirmationMode.None => true,
            ConfirmationMode.YesNo => text.Equals("y", StringComparison.OrdinalIgnoreCase)
                                      || text.Equals("yes", StringComparison.OrdinalIgnoreCase),
            ConfirmationMode.TypeYes => text.Equals("yes", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}
