using E4GO.Core.Actions;

namespace E4GO.Core.Tests;

public sealed class ActionDefinitionTests
{
    [Test]
    public void ReadOnlyCheck_builds_a_stable_id_from_page_and_title()
    {
        var action = ActionDefinition.ReadOnlyCheck("System Information", "Windows version", "d", "Get-ComputerInfo");
        Assert.Equal("system-information.windows-version", action.Id);
    }

    [Test]
    public void Id_drops_punctuation_and_collapses_separators()
    {
        var action = ActionDefinition.ReadOnlyCheck("Processes & Services", "Top 15 processes (by CPU)", "d", "Get-Process");
        Assert.Equal("processes-services.top-15-processes-by-cpu", action.Id);
    }

    [Test]
    public void ReadOnlyCheck_is_read_only_needs_no_admin_and_stops_after_60_seconds()
    {
        var action = ActionDefinition.ReadOnlyCheck("P", "T", "d", "Get-Date");
        Assert.Equal(RiskLevel.ReadOnly, action.Risk);
        Assert.False(action.RequiresAdmin);
        Assert.Equal(ConfirmationMode.None, action.Confirmation);
        Assert.Equal(TimeSpan.FromSeconds(60), action.Timeout);
    }

    [Test]
    public void PowerShell_spec_is_non_interactive_skips_the_profile_and_ends_with_the_script()
    {
        var spec = CommandSpec.PowerShell("Get-Date");
        Assert.Equal("powershell.exe", spec.FileName);
        foreach (string flag in new[] { "-NoLogo", "-NoProfile", "-NonInteractive" })
            Assert.True(spec.Arguments.Contains(flag), $"missing {flag}");

        string script = spec.Arguments[^1];
        Assert.Equal("-Command", spec.Arguments[^2]);
        Assert.True(script.EndsWith("Get-Date", StringComparison.Ordinal), "the script must be the final part of the command text");
        Assert.Contains("OutputEncoding", script, "output must be forced to UTF-8 so non-English Windows text is not garbled");
    }

    [Test]
    public void Change_requires_a_plain_language_impact_statement()
    {
        var spec = new CommandSpec("ipconfig.exe", new[] { "/flushdns" });
        Assert.Throws<ArgumentException>(() => ActionDefinition.Change("P", "T", "d", "   ", spec, requiresAdmin: false));
    }

    [Test]
    public void Change_is_Changes_risk_unless_marked_destructive()
    {
        Assert.Equal(RiskLevel.Changes, Defs.Change().Risk);
        Assert.Equal(ConfirmationMode.YesNo, Defs.Change().Confirmation);
        Assert.Equal(RiskLevel.Destructive, Defs.Destructive().Risk);
        Assert.Equal(ConfirmationMode.TypeYes, Defs.Destructive().Confirmation);
    }

    [Test]
    public void Change_keeps_the_admin_flag_and_has_no_automatic_timeout()
    {
        var action = Defs.Change(requiresAdmin: true);
        Assert.True(action.RequiresAdmin);
        Assert.Equal<TimeSpan?>(null, action.Timeout, "long repairs must not be killed by a default timeout; the user cancels instead");
    }
}

public sealed class ElevationRelaunchTests
{
    [Test]
    public void Normal_executable_is_relaunched_as_itself_with_no_arguments()
    {
        Assert.Equal((@"C:\Apps\E4GO.exe", ""), ElevationRelaunch.Build(@"C:\Apps\E4GO.exe", @"C:\Apps\E4GO.dll"));
        Assert.Equal((@"C:\Apps\E4GO.exe", ""), ElevationRelaunch.Build(@"C:\Apps\E4GO.exe", null));
    }

    [Test]
    public void Dotnet_host_is_relaunched_with_the_quoted_app_dll()
    {
        var windows = ElevationRelaunch.Build(@"C:\Program Files\dotnet\dotnet.exe", @"C:\src\My App\E4GO.dll");
        Assert.Equal((@"C:\Program Files\dotnet\dotnet.exe", "\"C:\\src\\My App\\E4GO.dll\""), windows);

        var linux = ElevationRelaunch.Build("/usr/bin/dotnet", "/x/E4GO.dll");
        Assert.Equal(("/usr/bin/dotnet", "\"/x/E4GO.dll\""), linux);
    }
}
