using E4GO.Core.Actions;
using E4GO.Core.Execution;

namespace E4GO.Core.Tests;

/// <summary>Catalog rules for the network changes added after the repair and cleanup batch.</summary>
public sealed class Batch3CatalogTests
{
    private static ActionDefinition Get(string title) => ActionCatalog.Create().Values.SelectMany(v => v).Single(a => a.Title == title);

    private const string ResetTitle = "Reset Winsock and TCP/IP (restart required)";

    private static string Script(ActionDefinition action) => string.Join("\n", action.AllSteps.SelectMany(s => s.Command.Arguments));

    [Test]
    public void Renew_IP_is_a_confirmed_admin_action_on_the_Network_Tools_page()
    {
        var renew = Get("Release and renew IP address");

        Assert.Equal("Network Tools", renew.Page);
        Assert.Equal(RiskLevel.Changes, renew.Risk);
        Assert.Equal(ConfirmationMode.YesNo, renew.Confirmation);
        Assert.True(renew.RequiresAdmin, "ipconfig /release and /renew need elevation");
        Assert.Equal(1, renew.AllSteps.Count, "release and renew are one script, see the next test");
    }

    [Test]
    public void Renew_IP_always_asks_for_a_new_address_even_when_release_reports_an_error()
    {
        string script = Script(Get("Release and renew IP address"));

        int release = script.IndexOf("& $ipconfig /release", StringComparison.Ordinal);
        int renew = script.IndexOf("& $ipconfig /renew", StringComparison.Ordinal);
        Assert.True(release >= 0 && renew > release, "release must run first and renew after it");

        // Nothing between the two commands may stop the script, or an adapter that was released stays offline.
        string between = script[release..renew];
        Assert.False(between.Contains("exit"), "the script must not exit between release and renew");
        Assert.False(between.Contains("if ("), "renew must not depend on how release ended");
        Assert.False(between.Contains("return"), "the script must not return between release and renew");

        string afterRenew = script[renew..];
        Assert.Contains("exit 1", afterRenew, "a failed renew must reach the exit code so it is not shown as OK");
    }

    [Test]
    public void Renew_IP_uses_the_System32_ipconfig_and_no_bare_tool_name()
    {
        string script = Script(Get("Release and renew IP address"));

        Assert.Contains(@"System32\ipconfig.exe", script);
        foreach (string line in script.Split('\n').Select(l => l.Trim()))
            Assert.False(line.StartsWith("ipconfig", StringComparison.OrdinalIgnoreCase) || line.StartsWith("& ipconfig", StringComparison.OrdinalIgnoreCase),
                $"a bare ipconfig could be a look-alike file: {line}");
    }

    [Test]
    public void The_network_reset_is_destructive_needs_YES_and_runs_winsock_before_tcpip()
    {
        var reset = Get(ResetTitle);

        Assert.Equal("Network Tools", reset.Page);
        Assert.Equal(RiskLevel.Destructive, reset.Risk);
        Assert.Equal(ConfirmationMode.TypeYes, reset.Confirmation);
        Assert.True(reset.RequiresAdmin);
        Assert.True(reset.Timeout is null, "the user stops it with Cancel");
        Assert.Equal(2, reset.AllSteps.Count);

        Assert.Equal("netsh.exe", reset.AllSteps[0].Command.FileName);
        Assert.SequenceEqual(new[] { "winsock", "reset" }, reset.AllSteps[0].Command.Arguments);
        Assert.Equal("netsh.exe", reset.AllSteps[1].Command.FileName);
        Assert.SequenceEqual(new[] { "int", "ip", "reset" }, reset.AllSteps[1].Command.Arguments);
    }

    [Test]
    public void The_network_reset_tells_the_user_about_the_restart_and_the_settings_it_can_remove()
    {
        var reset = Get(ResetTitle);

        Assert.Contains("restart", reset.Title);
        Assert.Contains("restart", reset.Impact ?? "");
        Assert.Contains("VPN", reset.Impact ?? "", "Winsock reset removes network layers added by VPN or security software");
        Assert.Contains("fixed IP", reset.Impact ?? "", "TCP/IP reset can remove a fixed IP address");
        Assert.Contains("cannot be undone", reset.Impact ?? "");
    }

    [Test]
    public async Task The_network_reset_needs_the_word_YES_and_stops_after_a_failed_Winsock_reset()
    {
        var reset = Get(ResetTitle);

        // A bare "y" is not enough for a destructive action: nothing may run.
        var declined = new FakeRunner();
        var declinedResult = await new ActionExecutor(declined, new ListLog(), new FakePrompt { Answer = "y" })
            .ExecuteAsync(reset, Defs.Admin, null, CancellationToken.None);
        Assert.Equal(ExecutionOutcome.Declined, declinedResult.Outcome);
        Assert.Equal(0, declined.Calls, "a declined action must never reach the runner");

        // Winsock reset fails: the TCP/IP reset must not run on top of it.
        var failing = new FakeRunner { Result = new CommandResult(CommandStatus.Completed, 1, TimeSpan.Zero) };
        var failedResult = await new ActionExecutor(failing, new ListLog(), new FakePrompt { Answer = "YES" })
            .ExecuteAsync(reset, Defs.Admin, null, CancellationToken.None);
        Assert.Equal(ExecutionOutcome.Failed, failedResult.Outcome);
        Assert.Equal(1, failing.Calls, "only step 1 may run when step 1 fails");
        Assert.SequenceEqual(new[] { "winsock", "reset" }, failing.LastSpec!.Arguments);
    }

    [Test]
    public void Both_network_changes_are_blocked_in_read_only_mode()
    {
        foreach (string title in new[] { "Release and renew IP address", ResetTitle })
            Assert.Equal(GateVerdict.BlockedReadOnlyMode, ActionGate.Evaluate(Get(title), Defs.ReadOnlyAdmin), $"'{title}' must respect read-only mode");
    }
}
