using E4GO.Core.Actions;

namespace E4GO.Core.Tests;

public sealed class ConfirmationRulesTests
{
    [Test]
    public void Risk_levels_map_to_escalating_confirmation()
    {
        Assert.Equal(ConfirmationMode.None, ConfirmationRules.For(RiskLevel.ReadOnly));
        Assert.Equal(ConfirmationMode.YesNo, ConfirmationRules.For(RiskLevel.Changes));
        Assert.Equal(ConfirmationMode.TypeYes, ConfirmationRules.For(RiskLevel.Destructive));
    }

    [Test]
    public void YesNo_accepts_y_and_yes_in_any_case_ignoring_surrounding_spaces()
    {
        foreach (string answer in new[] { "y", "Y", "yes", "YES", "Yes", "  yes  " })
            Assert.True(ConfirmationRules.IsAccepted(ConfirmationMode.YesNo, answer), $"'{answer}' should be accepted");
    }

    [Test]
    public void YesNo_rejects_anything_else_so_the_default_is_No()
    {
        foreach (string answer in new[] { "", " ", "n", "no", "yess", "yep", "ok", "1", "y es" })
            Assert.False(ConfirmationRules.IsAccepted(ConfirmationMode.YesNo, answer), $"'{answer}' should be rejected");
        Assert.False(ConfirmationRules.IsAccepted(ConfirmationMode.YesNo, null), "null (closed prompt) should be rejected");
    }

    [Test]
    public void TypeYes_accepts_the_whole_word_in_any_case()
    {
        foreach (string answer in new[] { "YES", "yes", "Yes", "  YES " })
            Assert.True(ConfirmationRules.IsAccepted(ConfirmationMode.TypeYes, answer), $"'{answer}' should be accepted");
    }

    [Test]
    public void TypeYes_rejects_a_bare_y_and_anything_that_is_not_exactly_yes()
    {
        foreach (string answer in new[] { "y", "ye", "yess", "yes please", "no", "", " " })
            Assert.False(ConfirmationRules.IsAccepted(ConfirmationMode.TypeYes, answer), $"'{answer}' should be rejected");
        Assert.False(ConfirmationRules.IsAccepted(ConfirmationMode.TypeYes, null), "null should be rejected");
    }

    [Test]
    public void No_confirmation_needed_accepts_whatever_comes_back()
    {
        Assert.True(ConfirmationRules.IsAccepted(ConfirmationMode.None, null));
    }
}

public sealed class ActionGateTests
{
    [Test]
    public void Read_only_mode_blocks_actions_that_change_the_PC_even_for_administrators()
    {
        Assert.Equal(GateVerdict.BlockedReadOnlyMode, ActionGate.Evaluate(Defs.Change(), Defs.ReadOnlyAdmin));
        Assert.Equal(GateVerdict.BlockedReadOnlyMode, ActionGate.Evaluate(Defs.Destructive(), Defs.ReadOnlyAdmin));
    }

    [Test]
    public void Read_only_mode_still_allows_read_only_checks()
    {
        Assert.Equal(GateVerdict.Allowed, ActionGate.Evaluate(Defs.Check(), Defs.ReadOnlyStandard));
    }

    [Test]
    public void Standard_user_is_blocked_from_actions_that_need_administrator_rights()
    {
        Assert.Equal(GateVerdict.BlockedNeedsAdministrator, ActionGate.Evaluate(Defs.Change(requiresAdmin: true), Defs.StandardUser));
    }

    [Test]
    public void Administrator_can_run_admin_actions_when_read_only_mode_is_off()
    {
        Assert.Equal(GateVerdict.Allowed, ActionGate.Evaluate(Defs.Change(requiresAdmin: true), Defs.Admin));
    }

    [Test]
    public void Standard_user_can_run_changing_actions_that_do_not_need_admin()
    {
        Assert.Equal(GateVerdict.Allowed, ActionGate.Evaluate(Defs.Change(requiresAdmin: false), Defs.StandardUser));
    }

    [Test]
    public void Read_only_mode_is_reported_before_the_admin_requirement()
    {
        // Elevating cannot help in read-only mode, so telling the user to elevate first would be misleading.
        Assert.Equal(GateVerdict.BlockedReadOnlyMode, ActionGate.Evaluate(Defs.Change(requiresAdmin: true), Defs.ReadOnlyStandard));
    }
}
