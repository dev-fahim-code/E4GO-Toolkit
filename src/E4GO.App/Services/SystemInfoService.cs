using Microsoft.Win32;
using System.Runtime.InteropServices;
using E4GO.Core;

namespace E4GO.Services;

public sealed record SystemSummary(
    string ComputerName,
    string OperatingSystem,
    string Processor,
    string InstalledMemory,
    string Architecture);

public sealed class SystemInfoService
{
    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicallyInstalledSystemMemory(out long totalMemoryInKilobytes);

    public SystemSummary GetSummary()
    {
        string os = ReadWindowsEdition();
        string processor = ReadProcessorName();
        string memory = GetInstalledMemory();

        return new SystemSummary(
            Environment.MachineName,
            os,
            processor,
            memory,
            RuntimeInformation.OSArchitecture.ToString());
    }

    private static string ReadWindowsEdition()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion");

            string? build = key?.GetValue("CurrentBuildNumber")?.ToString();
            // Windows 11 still writes "Windows 10 ..." into ProductName; the build number tells them apart.
            string? product = WindowsEdition.CorrectProductName(key?.GetValue("ProductName")?.ToString(), build);
            string? displayVersion = key?.GetValue("DisplayVersion")?.ToString();

            var parts = new[] { product, displayVersion, build is null ? null : $"Build {build}" }
                .Where(part => !string.IsNullOrWhiteSpace(part));

            string result = string.Join(" • ", parts);
            if (!string.IsNullOrWhiteSpace(result))
                return result;
        }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }

        return Environment.OSVersion.VersionString;
    }

    private static string ReadProcessorName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return key?.GetValue("ProcessorNameString")?.ToString()?.Trim()
                   ?? $"{Environment.ProcessorCount} logical processors";
        }
        catch (UnauthorizedAccessException)
        {
            return $"{Environment.ProcessorCount} logical processors";
        }
        catch (System.Security.SecurityException)
        {
            return $"{Environment.ProcessorCount} logical processors";
        }
    }

    private static string GetInstalledMemory()
    {
        try
        {
            if (GetPhysicallyInstalledSystemMemory(out long kb) && kb > 0)
                return $"{kb / 1024d / 1024d:0.0} GB";
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        catch (BadImageFormatException) { }

        return "Unavailable";
    }
}
