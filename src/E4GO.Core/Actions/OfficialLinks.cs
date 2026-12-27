namespace E4GO.Core.Actions;

/// <summary>
/// Every web address the app shows as a place to get drivers or runtimes. They are plain text in the output:
/// the app never downloads, opens or installs anything from them. A test checks that each one is https and
/// belongs to the vendor, so a typo or a look-alike domain cannot slip in.
/// </summary>
public static class OfficialLinks
{
    /// <summary>The only domains (and their sub-domains) a link may point to.</summary>
    public static readonly IReadOnlyList<string> AllowedDomains =
        new[] { "nvidia.com", "amd.com", "intel.com", "microsoft.com", "wagnardsoft.com" };

    public const string NvidiaDrivers = "https://www.nvidia.com/Download/index.aspx";
    public const string NvidiaApp = "https://www.nvidia.com/en-us/software/nvidia-app/";
    public const string AmdDrivers = "https://www.amd.com/en/support/download/drivers.html";
    public const string AmdCleanupUtility = "https://www.amd.com/en/resources/support-articles/faqs/GPU-601.html";
    public const string IntelAutoDetect = "https://www.intel.com/content/www/us/en/support/detect.html";
    public const string IntelGraphicsDrivers = "https://www.intel.com/content/www/us/en/support/articles/000090440.html";
    public const string VisualCppRedistributable = "https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist";
    public const string LegacyDirectXRuntime = "https://www.microsoft.com/en-us/download/details.aspx?id=8109";

    // DDU is a third-party tool by Wagnardsoft, not by a GPU vendor. This is the developer's own site.
    public const string DisplayDriverUninstaller = "https://www.wagnardsoft.com/display-driver-uninstaller-ddu";

    private static readonly IReadOnlyDictionary<string, string> Tokens = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["@@NVIDIA_DRIVERS@@"] = NvidiaDrivers,
        ["@@NVIDIA_APP@@"] = NvidiaApp,
        ["@@AMD_DRIVERS@@"] = AmdDrivers,
        ["@@AMD_CLEANUP@@"] = AmdCleanupUtility,
        ["@@INTEL_AUTODETECT@@"] = IntelAutoDetect,
        ["@@INTEL_GRAPHICS@@"] = IntelGraphicsDrivers,
        ["@@VC_REDIST@@"] = VisualCppRedistributable,
        ["@@DIRECTX_LEGACY@@"] = LegacyDirectXRuntime,
        ["@@DDU@@"] = DisplayDriverUninstaller
    };

    /// <summary>
    /// Replaces the @@TOKEN@@ placeholders in a script with the links above. Scripts use tokens instead of
    /// string interpolation so PowerShell braces never need escaping. An unknown token is a programming error.
    /// </summary>
    public static string Apply(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        foreach (var (token, url) in Tokens)
            script = script.Replace(token, url, StringComparison.Ordinal);

        int open = script.IndexOf("@@", StringComparison.Ordinal);
        if (open >= 0)
            throw new InvalidOperationException("Unknown link placeholder near: " + script[open..Math.Min(script.Length, open + 24)]);
        return script;
    }

    public static IEnumerable<string> All => Tokens.Values;

    /// <summary>True for an https address whose host is one of <see cref="AllowedDomains"/> or a sub-domain of one.</summary>
    public static bool IsOfficial(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps)
            return false;

        string host = uri.Host.ToLowerInvariant();
        return AllowedDomains.Any(d => host == d || host.EndsWith("." + d, StringComparison.Ordinal));
    }
}
