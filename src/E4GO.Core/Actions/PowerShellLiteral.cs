using System.Text;

namespace E4GO.Core.Actions;

/// <summary>
/// Turns text into a single-quoted PowerShell string literal, which is never evaluated. Used only for values that
/// were already validated (a service name, a startup entry, a file path chosen in a dialog). It follows the same
/// rules as the clean-uninstall script (CleanUninstall.Quote), which is deliberately left untouched.
/// </summary>
public static class PowerShellLiteral
{
    public static string Quote(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var literal = new StringBuilder(text.Length + 2).Append('\'');
        foreach (char c in text)
        {
            // A control character (a line break, a NUL) never belongs in a name or a path, so refuse instead of embedding it.
            if (char.IsControl(c))
                throw new ArgumentException("Control characters cannot be put in a script.", nameof(text));

            literal.Append(c);
            // PowerShell also treats the typographic single quotes as quote characters, so each of them is doubled too.
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B') literal.Append(c);
        }

        return literal.Append('\'').ToString();
    }

    /// <summary>A PowerShell array of quoted literals: <c>@('a', 'b')</c>.</summary>
    public static string Array(IEnumerable<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return "@(" + string.Join(", ", items.Select(Quote)) + ")";
    }
}
