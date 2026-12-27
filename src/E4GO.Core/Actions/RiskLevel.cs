namespace E4GO.Core.Actions;

/// <summary>How much an action can affect the PC. Drives confirmation and read-only mode.</summary>
public enum RiskLevel
{
    /// <summary>Only reads information. Never changes the PC.</summary>
    ReadOnly,
    /// <summary>Changes settings or state, but the change is limited and recoverable.</summary>
    Changes,
    /// <summary>Hard to undo or affects a lot (deletes files, resets components).</summary>
    Destructive
}

/// <summary>How the user must confirm before an action runs.</summary>
public enum ConfirmationMode
{
    None,
    /// <summary>Yes/No, default No.</summary>
    YesNo,
    /// <summary>The user must type the whole word YES.</summary>
    TypeYes
}
