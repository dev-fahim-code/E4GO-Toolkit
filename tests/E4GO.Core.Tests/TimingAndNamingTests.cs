using E4GO.Core.Actions;
using E4GO.Core.Execution;

namespace E4GO.Core.Tests;

public sealed class ExecutionTimingTests
{
    /// <summary>A prompt where the user takes a while to read the dialog before answering.</summary>
    private sealed class SlowPrompt(TimeSpan thinkTime, string answer) : IConfirmationPrompt
    {
        public async Task<string?> AskAsync(ConfirmationRequest request, CancellationToken cancellationToken)
        {
            await Task.Delay(thinkTime, cancellationToken);
            return answer;
        }
    }

    [Test]
    public async Task Duration_does_not_include_the_time_the_user_spent_on_the_confirmation_dialog()
    {
        var runner = new FakeRunner();
        var executor = new ActionExecutor(runner, new ListLog(), new SlowPrompt(TimeSpan.FromMilliseconds(600), "y"));

        ExecutionResult result = await executor.ExecuteAsync(Defs.Change(), Defs.Admin, new ListProgress(), CancellationToken.None);

        Assert.Equal(ExecutionOutcome.Completed, result.Outcome);
        Assert.True(result.Duration < TimeSpan.FromMilliseconds(400),
            $"The run itself took almost no time, but Duration was {result.Duration.TotalMilliseconds:0} ms because it counted the user reading the dialog.");
    }

    [Test]
    public async Task Duration_of_a_check_that_never_prompts_is_still_measured()
    {
        var executor = new ActionExecutor(new FakeRunner(), new ListLog(), new FakePrompt());

        ExecutionResult result = await executor.ExecuteAsync(Defs.Check(), Defs.Admin, new ListProgress(), CancellationToken.None);

        Assert.True(result.Duration >= TimeSpan.Zero, "Duration must never be negative.");
    }
}

public sealed class WindowsEditionTests
{
    [Test]
    public void Windows_11_is_reported_by_the_registry_as_Windows_10_so_the_build_number_decides()
    {
        Assert.Equal("Windows 11 Pro", WindowsEdition.CorrectProductName("Windows 10 Pro", "22631"));
        Assert.Equal("Windows 11 Home", WindowsEdition.CorrectProductName("Windows 10 Home", "22000"));
        Assert.Equal("Windows 11 Enterprise LTSC", WindowsEdition.CorrectProductName("Windows 10 Enterprise LTSC", "26100"));
    }

    [Test]
    public void Real_Windows_10_builds_keep_their_name()
    {
        Assert.Equal("Windows 10 Pro", WindowsEdition.CorrectProductName("Windows 10 Pro", "19045"));
        Assert.Equal("Windows 10 Home", WindowsEdition.CorrectProductName("Windows 10 Home", "21999"));
    }

    [Test]
    public void Names_that_are_already_right_or_not_Windows_10_are_left_alone()
    {
        Assert.Equal("Windows 11 Pro", WindowsEdition.CorrectProductName("Windows 11 Pro", "22631"));
        Assert.Equal("Windows Server 2022 Datacenter", WindowsEdition.CorrectProductName("Windows Server 2022 Datacenter", "20348"));
    }

    [Test]
    public void Only_the_leading_Windows_10_is_replaced()
    {
        Assert.Equal("Windows 11 Pro for Workstations", WindowsEdition.CorrectProductName("Windows 10 Pro for Workstations", "22631"));
        Assert.Equal("Custom Windows 10 build", WindowsEdition.CorrectProductName("Custom Windows 10 build", "22631"));
    }

    [Test]
    public void Missing_or_unreadable_values_never_throw_and_change_nothing()
    {
        Assert.Equal<string?>(null, WindowsEdition.CorrectProductName(null, "22631"));
        Assert.Equal("Windows 10 Pro", WindowsEdition.CorrectProductName("Windows 10 Pro", null));
        Assert.Equal("Windows 10 Pro", WindowsEdition.CorrectProductName("Windows 10 Pro", "not a number"));
        Assert.Equal("", WindowsEdition.CorrectProductName("", "22631"));
    }
}
