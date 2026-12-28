using System.Text.RegularExpressions;
using E4GO.Core.Actions;

namespace E4GO.Core.WindowsManagement;

/// <summary>One Windows service. <see cref="StartMode"/> is Windows' own word: Auto, Manual, Disabled, Boot or System.</summary>
public sealed record ServiceInfo(string Name, string DisplayName, string State, string StartMode, bool DelayedAutoStart, bool AcceptStop)
{
    public bool IsRunning => string.Equals(State, "Running", StringComparison.OrdinalIgnoreCase);

    public bool IsDisabled => string.Equals(StartMode, "Disabled", StringComparison.OrdinalIgnoreCase);

    public bool IsProtected => ServiceSafety.IsProtected(Name);

    public string StartText => StartMode.ToLowerInvariant() switch
    {
        "auto" => DelayedAutoStart ? "Automatic (Delayed)" : "Automatic",
        "manual" => "Manual",
        "disabled" => "Disabled",
        _ => StartMode,
    };

    public string Summary => $"{DisplayName}  ({Name})  |  {State}  |  {StartText}" + (IsProtected ? "  |  PROTECTED" : string.Empty);
}

public enum ServiceCommand { Start, Stop, Restart, SetAutomatic, SetManual, SetDisabled }

/// <summary>What E4GO refuses to touch, and which names it will pass to a command at all.</summary>
public static class ServiceSafety
{
    // Per-user service instances are named <template>_<hex>, for example CDPUserSvc_3f2a1.
    private static readonly Regex PerUserSuffix = new("_[0-9a-fA-F]{4,}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Letters, digits, space and _ . $ ( ) -  : no wildcard characters (* ? [ ]), no quotes, no path separators.
    private static readonly Regex ValidName = new(@"^[A-Za-z0-9_.$()-][A-Za-z0-9 _.$()-]{0,255}\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Windows cannot run, or cannot be kept safe, without these. They can be looked at and started, but E4GO never stops, restarts
    /// or reconfigures them. The list is deliberately cautious: for a service that is not here, Windows itself still refuses to stop
    /// the ones it needs, and the person still has to confirm.
    /// </summary>
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        // Core operating system
        "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "SamSs", "ProfSvc", "EventLog", "EventSystem", "PlugPlay", "Power",
        "Winmgmt", "gpsvc", "Schedule", "StateRepository", "CoreMessagingRegistrar", "BrokerInfrastructure",
        "SystemEventsBroker", "TimeBrokerSvc", "UserManager", "CryptSvc", "KeyIso", "TrustedInstaller", "Appinfo",
        // Networking basics
        "Dhcp", "Dnscache", "nsi", "NlaSvc", "LanmanWorkstation",
        // Security: antivirus, firewall and the Security Center must never be switched off from here
        "WinDefend", "WdNisSvc", "Sense", "SecurityHealthService", "wscsvc", "BFE", "mpssvc",
        // Defender's core service and Web Threat Defense (phishing protection) on current Windows
        "MDCoreSvc", "webthreatdefsvc", "webthreatdefusersvc",
        // Windows licensing and boot integrity
        "sppsvc", "SgrmBroker",
    };

    // Starting, stopping and restarting these is normal troubleshooting. Disabling one breaks a Windows feature until
    // somebody remembers to turn it back on, so only that is refused.
    private static readonly HashSet<string> KeepEnabled = new(StringComparer.OrdinalIgnoreCase)
    {
        // Windows Update
        "wuauserv", "UsoSvc", "WaaSMedicSvc", "BITS", "DoSvc",
        // Network status, Wi-Fi and proxy detection
        "netprofm", "Wcmsvc", "WlanSvc", "WinHttpAutoProxySvc",
        // Store apps, installers, saved credentials and restore points
        "AppXSvc", "ClipSVC", "LicenseManager", "msiserver", "VaultSvc", "VSS", "swprv",
    };

    public static bool MustStayEnabled(string name) =>
        KeepEnabled.Contains(name) || KeepEnabled.Contains(PerUserSuffix.Replace(name, string.Empty));

    public static bool IsProtected(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return true; // an unnamed service is never touched
        return Protected.Contains(name) || Protected.Contains(PerUserSuffix.Replace(name, string.Empty));
    }

    public static bool IsValidName(string? name) => name is not null && ValidName.IsMatch(name) && name.Trim().Length == name.Length;
}

/// <summary>Lists services (read-only) and turns the answer into <see cref="ServiceInfo"/> records.</summary>
public static class ServiceInventory
{
    public const string LoadTitle = "Load Windows services";

    private const string Script = """
        $rows = @(Get-CimInstance -ClassName Win32_Service -ErrorAction Stop | Sort-Object DisplayName | ForEach-Object {
            [pscustomobject]@{
                Name = [string]$_.Name
                DisplayName = [string]$_.DisplayName
                State = [string]$_.State
                StartMode = [string]$_.StartMode
                Delayed = [bool]$_.DelayedAutoStart
                AcceptStop = [bool]$_.AcceptStop
            }
        })
        """;

    public static ActionDefinition LoadAction() => ActionDefinition.ReadOnlyCheck(
        ServiceActions.Page,
        LoadTitle,
        "Lists the Windows services with their state and startup type.",
        Script + "\n" + ScriptJson.EmitRows);

    public static InventoryResult<ServiceInfo> Parse(IEnumerable<string> lines) =>
        ScriptJson.ParseArray(lines, "service", element =>
        {
            string? name = ScriptJson.GetString(element, "Name");
            if (string.IsNullOrWhiteSpace(name)) return null;

            return new ServiceInfo(
                name,
                ScriptJson.GetString(element, "DisplayName") is { Length: > 0 } display ? display : name,
                ScriptJson.GetString(element, "State") ?? "Unknown",
                ScriptJson.GetString(element, "StartMode") ?? "Unknown",
                ScriptJson.GetBool(element, "Delayed"),
                ScriptJson.GetBool(element, "AcceptStop", fallback: true));
        });
}

/// <summary>
/// Start, stop, restart or change the startup type of one service. Protected services are refused, the name must be a plain
/// service name (and is quoted), and a stop never uses -Force, so a service that others depend on is reported instead of
/// taking them down with it.
/// </summary>
public static class ServiceActions
{
    public const string Page = "Processes & Services";

    public static ActionRequest Create(ServiceCommand command, ServiceInfo? service)
    {
        if (service is null) return ActionRequest.Fail("Choose a service first.");

        if (!ServiceSafety.IsValidName(service.Name))
            return ActionRequest.Fail("That service has an unusual name and was not touched.");

        string label = $"\"{service.DisplayName}\" ({service.Name})";

        if (command != ServiceCommand.Start && service.IsProtected)
            return ActionRequest.Fail($"{label} is a core Windows or security service. E4GO does not stop, restart or reconfigure it, because that can make Windows unstable or unsafe.");

        if (command == ServiceCommand.SetDisabled && ServiceSafety.MustStayEnabled(service.Name))
            return ActionRequest.Fail($"{label} is needed by Windows Update, networking, Store apps, installers or restore points. E4GO will not disable it. You can still start, stop or restart it.");

        if (command is ServiceCommand.Stop or ServiceCommand.Restart && !service.AcceptStop)
            return ActionRequest.Fail($"Windows does not allow {label} to be stopped.");

        if (command == ServiceCommand.Start && service.IsDisabled)
            return ActionRequest.Fail($"{label} is disabled, so it cannot start. Set its startup type to Manual or Automatic first.");

        string now = $"Now: {service.State}, startup type {service.StartText}.";
        (string verb, string impact, string body) = command switch
        {
            ServiceCommand.Start => ("Start", $"Starts the Windows service {label}.\n{now}\nIt keeps running until it is stopped or Windows restarts.", StartBody()),
            ServiceCommand.Stop => ("Stop", $"Stops the Windows service {label}.\n{now}\n" +
                "Programs that need it may stop working until it runs again. If other running services depend on it, it is not forced: the action reports them and stops without changing anything.",
                StopBody()),
            ServiceCommand.Restart => ("Restart", $"Stops and starts the Windows service {label}.\n{now}\nPrograms that use it may lose their connection for a moment.", RestartBody()),
            ServiceCommand.SetAutomatic => ("Set to Automatic", $"Sets the startup type of {label} to Automatic (not delayed), so Windows starts it by itself every time.\n{now}\nIt is not started or stopped now.", StartupBody("Automatic")),
            ServiceCommand.SetManual => ("Set to Manual", $"Sets the startup type of {label} to Manual, so it only starts when something asks for it.\n{now}\nIt is not started or stopped now.", StartupBody("Manual")),
            ServiceCommand.SetDisabled => ("Disable", $"Sets the startup type of {label} to Disabled: Windows will refuse to start it, even when a program needs it.\n{now}\n" +
                $"It keeps running until it is stopped or Windows restarts. To undo, set the startup type back to {service.StartText}.", StartupBody("Disabled")),
            _ => throw new ArgumentOutOfRangeException(nameof(command)),
        };

        string script = $$"""
            $name = {{PowerShellLiteral.Quote(service.Name)}}
            $svc = Get-Service -Name $name -ErrorAction SilentlyContinue
            if (-not $svc) { "The service '$name' was not found on this PC (it may have been removed). Load the service list again."; exit 1 }
            $label = $svc.DisplayName
            function Show-Dependents($n) {
                $d = @(Get-Service -Name $n -DependentServices -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Running' } | ForEach-Object { $_.DisplayName })
                if ($d.Count) { 'These running services depend on it and must be stopped first: ' + ($d -join ', ') }
            }
            {{body}}
            """;

        return ActionRequest.Ok(ActionDefinition.Change(
            Page,
            $"{verb} service: {Shorten(service.DisplayName)}",
            "Changes one Windows service.",
            impact,
            CommandSpec.PowerShell(script),
            requiresAdmin: true));
    }

    private static string StartBody() => """
        if ($svc.Status -eq 'Running') { "'$label' is already running."; exit 0 }
        "Starting '$label'..."
        try { Start-Service -Name $name -ErrorAction Stop } catch { 'Could not start the service: ' + $_.Exception.Message; exit 1 }
        $svc.Refresh()
        "'$label' is now $($svc.Status)."
        """;

    private static string StopBody() => """
        if ($svc.Status -eq 'Stopped') { "'$label' is already stopped."; exit 0 }
        "Stopping '$label'..."
        try {
            Stop-Service -Name $name -ErrorAction Stop
            $svc.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
        } catch {
            'Could not stop the service: ' + $_.Exception.Message
            Show-Dependents $name
            exit 1
        }
        "'$label' is stopped."
        """;

    private static string RestartBody() => """
        "Restarting '$label'..."
        try { Restart-Service -Name $name -ErrorAction Stop } catch {
            'Could not restart the service: ' + $_.Exception.Message
            Show-Dependents $name
            exit 1
        }
        $svc.Refresh()
        "'$label' is now $($svc.Status)."
        """;

    // The mode is one of three fixed words chosen in this file, never text from the user.
    private static string StartupBody(string mode) => $$"""
        "Changing the startup type of '$label' to {{mode}}..."
        try { Set-Service -Name $name -StartupType {{mode}} -ErrorAction Stop } catch { 'Could not change the startup type: ' + $_.Exception.Message; exit 1 }
        $svc.Refresh()
        "The startup type of '$label' is now $($svc.StartType)."
        """;

    private static string Shorten(string text) => text.Length <= 50 ? text : text[..50] + "…";
}
