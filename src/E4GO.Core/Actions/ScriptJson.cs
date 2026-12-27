using System.Text.Json;

namespace E4GO.Core.Actions;

/// <summary>A parsed list plus, when something went wrong, a plain-language reason. Items is never null.</summary>
public sealed record InventoryResult<T>(IReadOnlyList<T> Items, string? Error = null)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// How a read-only list script hands structured data back to the app: it prints one line that starts with
/// <see cref="Marker"/> followed by compact JSON. The marker makes the data unambiguous next to warnings, status
/// lines and progress text, which share the same output stream.
/// </summary>
public static class ScriptJson
{
    public const string Marker = "E4GO-JSON:";

    /// <summary>PowerShell that prints <c>$rows</c> as the marker line. <c>-InputObject</c> keeps a single row an array.</summary>
    public const string EmitRows = "'" + Marker + "' + (ConvertTo-Json -InputObject @($rows) -Depth 4 -Compress)";

    /// <summary>The JSON text after the first marker, or null when the script printed none.</summary>
    public static string? Find(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        foreach (string line in lines)
        {
            string text = line.TrimStart();
            if (text.StartsWith(Marker, StringComparison.Ordinal))
                return text[Marker.Length..];
        }

        return null;
    }

    /// <summary>Reads the marker line as an array and converts each element; <paramref name="read"/> returns null to skip one.</summary>
    public static InventoryResult<T> ParseArray<T>(IEnumerable<string> lines, string what, Func<JsonElement, T?> read) where T : class
    {
        ArgumentNullException.ThrowIfNull(read);
        string? json = Find(lines);
        if (json is null)
            return new InventoryResult<T>(Array.Empty<T>(), $"No {what} list was returned. The output shows why.");

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            var items = new List<T>();
            if (document.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement element in document.RootElement.EnumerateArray())
                {
                    if (element.ValueKind == JsonValueKind.Object && read(element) is { } item)
                        items.Add(item);
                }
            }
            else if (document.RootElement.ValueKind == JsonValueKind.Object && read(document.RootElement) is { } single)
            {
                items.Add(single);
            }

            return new InventoryResult<T>(items);
        }
        catch (JsonException ex)
        {
            return new InventoryResult<T>(Array.Empty<T>(), $"The {what} list could not be read: {ex.Message}");
        }
    }

    public static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static bool GetBool(JsonElement element, string name, bool fallback = false) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : fallback;

    public static int GetInt(JsonElement element, string name, int fallback = 0) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
            ? number
            : fallback;

    /// <summary>A string array. Windows PowerShell can turn a one-item array into a bare string, so that is accepted too.</summary>
    public static IReadOnlyList<string> GetStrings(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value)) return Array.Empty<string>();

        if (value.ValueKind == JsonValueKind.String)
            return value.GetString() is { Length: > 0 } single ? new[] { single } : Array.Empty<string>();

        if (value.ValueKind != JsonValueKind.Array) return Array.Empty<string>();

        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() ?? string.Empty)
            .Where(text => text.Length > 0)
            .ToList();
    }
}
