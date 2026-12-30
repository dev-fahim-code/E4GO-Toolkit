using E4GO.Core.Actions;
using E4GO.Core.Execution;

namespace E4GO.Core.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute { }

public sealed class AssertionException(string message) : Exception(message);

public static class Assert
{
    public static void True(bool condition, string message = "Expected true.")
    {
        if (!condition) throw new AssertionException(message);
    }

    public static void False(bool condition, string message = "Expected false.")
    {
        if (condition) throw new AssertionException(message);
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new AssertionException($"{message ?? "Values differ."} Expected: <{expected}> Actual: <{actual}>");
    }

    public static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string? message = null)
    {
        var e = expected.ToList();
        var a = actual.ToList();
        if (!e.SequenceEqual(a))
            throw new AssertionException($"{message ?? "Sequences differ."}\n  Expected: [{string.Join(" | ", e)}]\n  Actual:   [{string.Join(" | ", a)}]");
    }

    public static void Contains(string expectedSubstring, string actual, string? message = null)
    {
        if (!actual.Contains(expectedSubstring, StringComparison.OrdinalIgnoreCase))
            throw new AssertionException($"{message ?? "Text does not contain the expected part."} Expected part: <{expectedSubstring}> Actual: <{actual}>");
    }

    public static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T ex) { return ex; }
        throw new AssertionException($"Expected {typeof(T).Name} but nothing was thrown.");
    }
}

/// <summary>Thread-safe progress sink. Unlike Progress&lt;T&gt; it delivers synchronously, so tests are deterministic.</summary>
public sealed class ListProgress : IProgress<OutputLine>
{
    private readonly object _gate = new();
    private readonly List<OutputLine> _lines = new();

    public DateTime? FirstAt { get; private set; }

    public void Report(OutputLine value)
    {
        lock (_gate)
        {
            FirstAt ??= DateTime.UtcNow;
            _lines.Add(value);
        }
    }

    public IReadOnlyList<OutputLine> Lines { get { lock (_gate) return _lines.ToList(); } }

    public string[] Texts => Lines.Select(l => l.Text.Trim()).ToArray();
}

public sealed class ListLog : IActionLog
{
    public List<string> Messages { get; } = new();
    public void Write(string message) => Messages.Add(message);
}

public sealed class FakeRunner : ICommandRunner
{
    public CommandResult Result { get; set; } = new(CommandStatus.Completed, 0, TimeSpan.FromMilliseconds(5));
    /// <summary>When not empty, each call takes the next result from here before falling back to <see cref="Result"/>.</summary>
    public Queue<CommandResult> Results { get; } = new();
    public string[] EmitLines { get; set; } = Array.Empty<string>();
    public Exception? Throw { get; set; }
    public int Calls { get; private set; }
    public CommandSpec? LastSpec { get; private set; }
    public List<CommandSpec> Specs { get; } = new();
    public TimeSpan? LastTimeout { get; private set; }
    public CancellationToken LastToken { get; private set; }

    public Task<CommandResult> RunAsync(CommandSpec spec, TimeSpan? timeout, IProgress<OutputLine>? output, CancellationToken cancellationToken)
    {
        Calls++;
        LastSpec = spec;
        Specs.Add(spec);
        LastTimeout = timeout;
        LastToken = cancellationToken;
        if (Throw is not null) throw Throw;
        foreach (string line in EmitLines) output?.Report(new OutputLine(line));
        return Task.FromResult(Results.Count > 0 ? Results.Dequeue() : Result);
    }
}

public sealed class FakePrompt : IConfirmationPrompt
{
    public string? Answer { get; set; }
    /// <summary>When not empty, each question takes the next answer from here before falling back to <see cref="Answer"/>.</summary>
    public Queue<string?> Script { get; } = new();
    public List<ConfirmationRequest> Requests { get; } = new();

    public Task<string?> AskAsync(ConfirmationRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Script.Count > 0 ? Script.Dequeue() : Answer);
    }
}

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "e4go-tests-" + Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            RemoveLinks(new DirectoryInfo(Path));
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // On Windows a recursive delete needs administrator rights to get past a junction, so unlink those first.
    // Deleting a link without "recursive" removes only the link, never what it points at.
    private static void RemoveLinks(DirectoryInfo folder)
    {
        foreach (DirectoryInfo child in folder.GetDirectories())
        {
            if ((child.Attributes & FileAttributes.ReparsePoint) != 0) child.Delete();
            else RemoveLinks(child);
        }
    }
}

/// <summary>Cross-platform helpers so runner tests exercise real processes on Windows and Linux.</summary>
public static class Shell
{
    public static CommandSpec Run(string script) => OperatingSystem.IsWindows()
        ? new CommandSpec("cmd.exe", new[] { "/d", "/c", script })
        : new CommandSpec("/bin/sh", new[] { "-c", script });

    public static string Sleep(int seconds) => OperatingSystem.IsWindows()
        ? $"ping -n {seconds + 1} 127.0.0.1 >nul"
        : $"sleep {seconds}";

    public static string Then(params string[] commands) => string.Join(OperatingSystem.IsWindows() ? "&" : ";", commands);
}

/// <summary>Ready-made actions and sessions for tests.</summary>
public static class Defs
{
    public static readonly SessionState Admin = new(IsAdministrator: true, ReadOnlyMode: false);
    public static readonly SessionState StandardUser = new(IsAdministrator: false, ReadOnlyMode: false);
    public static readonly SessionState ReadOnlyAdmin = new(IsAdministrator: true, ReadOnlyMode: true);
    public static readonly SessionState ReadOnlyStandard = new(IsAdministrator: false, ReadOnlyMode: true);

    public static ActionDefinition Check() =>
        ActionDefinition.ReadOnlyCheck("Network Tools", "Show IP configuration", "Shows adapters.", "Get-NetIPConfiguration");

    public static ActionDefinition Change(bool requiresAdmin = false) =>
        ActionDefinition.Change("Network Tools", "Flush DNS cache", "Clears the cache.", "Clears the DNS cache.",
            new CommandSpec("ipconfig.exe", new[] { "/flushdns" }), requiresAdmin);

    public static ActionDefinition Destructive() =>
        ActionDefinition.Change("Cleanup & Optimization", "Delete temp files", "Deletes temp files.", "Deletes files from the temp folder.",
            new CommandSpec("cleanup.exe", Array.Empty<string>()), requiresAdmin: false, destructive: true);
}