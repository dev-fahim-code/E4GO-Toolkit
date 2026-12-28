using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace E4GO.Core;

/// <summary>
/// Tells whether the app runs as somebody other than the person signed in to Windows. That happens when a standard
/// user answers the UAC prompt with an administrator's password: AppData, Temp, the Recycle Bin and HKCU then belong
/// to the administrator, so per-user changes would hit the wrong person's files.
/// </summary>
public static class SignedInUser
{
    /// <summary>Both values name an account the same way (two SIDs, or two DOMAIN\user names). Null means unknown.</summary>
    public static bool IsOtherAccount(string? processAccount, string? signedInAccount, bool isElevated) =>
        processAccount is null || signedInAccount is null
            ? isElevated // cannot tell: assume the worst for an elevated copy, the only kind UAC can start as someone else
            : !processAccount.Equals(signedInAccount, StringComparison.OrdinalIgnoreCase);

    public static bool IsOtherAccount(bool isElevated)
    {
        if (!OperatingSystem.IsWindows()) return false;

        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        string? session = SessionAccount();
        string? sessionSid = session is null ? null : SidOf(session);

        // SIDs are exact. Names are the fallback for accounts Windows cannot translate back (some cloud accounts).
        return sessionSid is not null
            ? IsOtherAccount(identity.User?.Value, sessionSid, isElevated)
            : IsOtherAccount(identity.Name, session, isElevated);
    }

    [SupportedOSPlatform("windows")]
    private static string? SidOf(string account)
    {
        try { return new NTAccount(account).Translate(typeof(SecurityIdentifier)).Value; }
        catch (SystemException) { return null; } // includes IdentityNotMappedException
    }

    // Who signed in to the Windows session this process runs in. UAC keeps the elevated copy in that same session.
    private static string? SessionAccount()
    {
        const int userName = 5, domainName = 7;
        string? user = Query(userName);
        string? domain = Query(domainName);
        return string.IsNullOrEmpty(user) || string.IsNullOrEmpty(domain) ? null : domain + "\\" + user;
    }

    private static string? Query(int infoClass)
    {
        const int currentSession = -1;
        if (!WTSQuerySessionInformation(IntPtr.Zero, currentSession, infoClass, out IntPtr buffer, out _)) return null;
        try { return Marshal.PtrToStringUni(buffer); }
        finally { WTSFreeMemory(buffer); }
    }

    // System32 only: a look-alike DLL beside the app must never be loaded, least of all when elevated.
    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void WTSFreeMemory(IntPtr memory);
}
