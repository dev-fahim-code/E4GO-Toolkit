namespace E4GO.Core.Maintenance;

/// <summary>Says why a folder must not be cleaned, judged by where it really is after following every link on the way.</summary>
public sealed record CleanupPathGuard(string UserProfile, IReadOnlyList<string> SystemFolders)
{
    public static CleanupPathGuard Current() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        new[]
        {
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData
        }.Select(Environment.GetFolderPath).Where(path => path.Length > 0).ToList());

    /// <returns>Null when the folder may be cleaned, otherwise the reason in plain words.</returns>
    public string? Refusal(string folder)
    {
        if (!Path.IsPathFullyQualified(folder)) return "it is not a full path";

        string real;
        try { real = ResolveLinks(folder, depth: 0); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "its links could not be checked"; }

        if (real.Length <= (Path.GetPathRoot(real) ?? string.Empty).Length) return "it is a whole drive";

        string? profile = UserProfile.Length > 0 ? ResolveLinks(UserProfile, depth: 0) : null;
        if (profile is not null && Contains(real, profile)) return "it holds your whole user profile";

        foreach (string system in SystemFolders)
        {
            if (Contains(ResolveLinks(system, depth: 0), real)) return $"it leads into {system}";
        }

        // Everything beside the profile (C:\Users\somebody-else) belongs to another account.
        string? profiles = profile is null ? null : Path.GetDirectoryName(profile);
        if (profiles is not null && profiles != Path.GetPathRoot(profiles) && Contains(profiles, real) && !Contains(profile!, real))
            return "it belongs to another user account";

        return null;
    }

    private static bool Contains(string parent, string child)
    {
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string prefix = Path.TrimEndingDirectorySeparator(parent);
        return child.Equals(prefix, comparison) || child.StartsWith(prefix + Path.DirectorySeparatorChar, comparison);
    }

    private static string ResolveLinks(string path, int depth)
    {
        if (depth > 8) throw new IOException("Too many links.");

        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string current = Path.GetPathRoot(full) ?? string.Empty;
        string[] parts = full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            current = Path.Combine(current, parts[i]);
            var info = new DirectoryInfo(current);
            if (info.LinkTarget is null || info.ResolveLinkTarget(returnFinalTarget: true) is not { } target) continue;

            // The target can itself pass through links, so start again with the rest of the path on top of it.
            return ResolveLinks(Path.Combine(parts.Skip(i + 1).Prepend(target.FullName).ToArray()), depth + 1);
        }

        return current;
    }
}
