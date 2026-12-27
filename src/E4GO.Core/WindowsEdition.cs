namespace E4GO.Core;

/// <summary>
/// Windows 11 still stores "Windows 10 ..." in the registry's ProductName value, so reading it as-is makes every
/// Windows 11 PC look like Windows 10. The build number is what tells them apart: Windows 11 starts at build 22000.
/// </summary>
public static class WindowsEdition
{
    private const int FirstWindows11Build = 22000;
    private const string Windows10Prefix = "Windows 10";

    /// <summary>
    /// Returns the product name with a leading "Windows 10" changed to "Windows 11" when the build number says this is
    /// Windows 11. Anything unreadable or already correct is returned unchanged.
    /// </summary>
    public static string? CorrectProductName(string? productName, string? buildNumber)
    {
        if (string.IsNullOrWhiteSpace(productName)) return productName;
        if (!productName.StartsWith(Windows10Prefix, StringComparison.OrdinalIgnoreCase)) return productName;
        if (!int.TryParse(buildNumber?.Trim(), out int build) || build < FirstWindows11Build) return productName;

        return "Windows 11" + productName[Windows10Prefix.Length..];
    }
}
