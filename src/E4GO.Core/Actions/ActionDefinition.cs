using System.Text.RegularExpressions;

namespace E4GO.Core.Actions;

/// <summary>One thing the app can run, with everything needed to gate, confirm, run and log it.</summary>
public sealed record ActionDefinition
{
    public static readonly TimeSpan DefaultCheckTimeout = TimeSpan.FromSeconds(60);

    public required string Id { get; init; }
    public required string Page { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required RiskLevel Risk { get; init; }
    public required CommandSpec Command { get; init; }

    /// <summary>True when the command fails or is unsafe to try without administrator rights.</summary>
    public bool RequiresAdmin { get; init; }

    /// <summary>
    /// True when it changes the current account's own files or settings (AppData, Temp, Recycle Bin, HKCU). Such an action
    /// is blocked when the app runs as a different account from the one signed in to Windows.
    /// </summary>
    public bool ActsOnUserProfile { get; init; }

    /// <summary>Plain-language "what will happen", shown before the user confirms. Required for anything that changes the PC.</summary>
    public string? Impact { get; init; }

    /// <summary>Null means no limit; the user stops long repairs with Cancel. For a multi-step action it applies to each step.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// Set only for multi-step actions: every step in order (the first is also <see cref="Command"/>).
    /// The steps run after one confirmation and stop at the first step that does not succeed.
    /// </summary>
    public IReadOnlyList<ActionStep>? Steps { get; init; }

    /// <summary>The steps the executor runs: <see cref="Steps"/>, or <see cref="Command"/> alone for an ordinary action.</summary>
    public IReadOnlyList<ActionStep> AllSteps =>
        Steps is { Count: > 0 } ? Steps : new[] { new ActionStep(Title, Command) };

    /// <summary>
    /// True for repairs that change Windows itself. When the executor has a restore-point action it offers to create a
    /// restore point first (the user can decline), so a repair that goes wrong can be rolled back.
    /// </summary>
    public bool SuggestsRestorePoint { get; init; }

    public ConfirmationMode Confirmation => ConfirmationRules.For(Risk);

    public static ActionDefinition ReadOnlyCheck(string page, string title, string description, string script, TimeSpan? timeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        return new ActionDefinition
        {
            Id = MakeId(page, title),
            Page = page,
            Title = title,
            Description = description,
            Risk = RiskLevel.ReadOnly,
            Command = CommandSpec.PowerShell(script),
            Timeout = timeout ?? DefaultCheckTimeout
        };
    }

    /// <summary>A read-only check that runs inside the app. It never asks for confirmation, so the work must not change anything.</summary>
    public static ActionDefinition CheckWork(string page, string title, string description, InProcessWork work, TimeSpan? timeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(work);
        return new ActionDefinition
        {
            Id = MakeId(page, title),
            Page = page,
            Title = title,
            Description = description,
            Risk = RiskLevel.ReadOnly,
            Command = InProcessPlaceholder,
            Steps = new[] { new ActionStep(title, InProcessPlaceholder, work) },
            Timeout = timeout ?? DefaultCheckTimeout
        };
    }

    public static ActionDefinition Change(string page, string title, string description, string impact,
        CommandSpec command, bool requiresAdmin, bool destructive = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(impact);
        ArgumentNullException.ThrowIfNull(command);
        return new ActionDefinition
        {
            Id = MakeId(page, title),
            Page = page,
            Title = title,
            Description = description,
            Risk = destructive ? RiskLevel.Destructive : RiskLevel.Changes,
            Command = command,
            RequiresAdmin = requiresAdmin,
            Impact = impact
        };
    }

    /// <summary>
    /// An action that runs inside the app (the file cleaners) instead of in a child program. It takes the same gate, confirmation,
    /// timeout, cancel and log path as a command. The <paramref name="impact"/> text must name the folders it touches.
    /// </summary>
    public static ActionDefinition ChangeWork(string page, string title, string description, string impact,
        InProcessWork work, bool requiresAdmin, bool destructive = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(impact);
        ArgumentNullException.ThrowIfNull(work);
        return new ActionDefinition
        {
            Id = MakeId(page, title),
            Page = page,
            Title = title,
            Description = description,
            Risk = destructive ? RiskLevel.Destructive : RiskLevel.Changes,
            Command = InProcessPlaceholder,
            Steps = new[] { new ActionStep(title, InProcessPlaceholder, work) },
            RequiresAdmin = requiresAdmin,
            Impact = impact
        };
    }

    /// <summary>
    /// An action made of several commands that run in order after a single confirmation and stop at the first
    /// failure. The <paramref name="impact"/> text must name every step, because it is all the user sees before confirming.
    /// </summary>
    public static ActionDefinition Sequence(string page, string title, string description, string impact,
        IReadOnlyList<ActionStep> steps, bool requiresAdmin, bool destructive = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(impact);
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count < 2)
            throw new ArgumentException("A sequence needs at least two steps; use Change for a single command.", nameof(steps));
        foreach (ActionStep step in steps)
        {
            ArgumentNullException.ThrowIfNull(step);
            ArgumentException.ThrowIfNullOrWhiteSpace(step.Label);
            ArgumentNullException.ThrowIfNull(step.Command);
        }

        return new ActionDefinition
        {
            Id = MakeId(page, title),
            Page = page,
            Title = title,
            Description = description,
            Risk = destructive ? RiskLevel.Destructive : RiskLevel.Changes,
            Command = steps[0].Command,
            Steps = steps.ToList(),
            RequiresAdmin = requiresAdmin,
            Impact = impact
        };
    }

    // Never started: in-process steps carry their own work. A real command here would be a trap if someone ran it by mistake.
    private static readonly CommandSpec InProcessPlaceholder = new("(runs inside the app)", Array.Empty<string>());

    private static string MakeId(string page, string title) => $"{Slug(page)}.{Slug(title)}";

    private static string Slug(string text) => Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
}