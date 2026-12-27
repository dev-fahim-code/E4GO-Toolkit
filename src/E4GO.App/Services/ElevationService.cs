using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using E4GO.Core;

namespace E4GO.Services;

public enum ElevationRestartResult
{
    /// <summary>The elevated copy was started; this copy should close.</summary>
    Started,
    /// <summary>The user said No in the Windows UAC prompt.</summary>
    Declined,
    Failed
}

/// <summary>
/// Checks elevation and, only when the user asks for it, restarts this app through UAC. The app itself runs asInvoker.
/// </summary>
public sealed class ElevationService
{
    private const int ErrorCancelled = 1223; // ERROR_CANCELLED: the user declined the UAC prompt

    public bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>Starts this app again with administrator rights. The caller closes the current window on Started.</summary>
    public ElevationRestartResult RestartAsAdministrator()
    {
        string? processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath))
            return ElevationRestartResult.Failed;

        // ElevationRelaunch only needs this path for the "dotnet run" dev case (relaunching via dotnet.exe), where
        // the entry DLL sits next to the app in AppContext.BaseDirectory. Assembly.Location would give the same
        // path there, but it always returns "" in the single-file published exe, so build it from the name instead.
        string? entryAssemblyName = Assembly.GetEntryAssembly()?.GetName().Name;
        string? entryAssemblyPath = entryAssemblyName is null
            ? null
            : Path.Combine(AppContext.BaseDirectory, entryAssemblyName + ".dll");

        (string fileName, string arguments) = ElevationRelaunch.Build(processPath, entryAssemblyPath);

        try
        {
            using Process? started = Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory
            });

            return started is null ? ElevationRestartResult.Failed : ElevationRestartResult.Started;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return ElevationRestartResult.Declined;
        }
        catch (Win32Exception)
        {
            return ElevationRestartResult.Failed;
        }
    }
}