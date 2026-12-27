using E4GO.Core.Execution;

namespace E4GO.Core.Tests;

public sealed class ExecutableResolverTests
{
    private const string Sys = @"C:\Windows\System32";

    [Test]
    public void Other_platforms_keep_the_name_unchanged()
    {
        Assert.Equal("ipconfig.exe", ExecutableResolver.Resolve("ipconfig.exe", false, "", _ => true));
    }

    [Test]
    public void Windows_tools_are_pinned_to_System32_so_a_look_alike_next_to_the_app_cannot_run_elevated()
    {
        string resolved = ExecutableResolver.Resolve("ipconfig.exe", true, Sys, p => p == @"C:\Windows\System32\ipconfig.exe");
        Assert.Equal(@"C:\Windows\System32\ipconfig.exe", resolved);
    }

    [Test]
    public void PowerShell_resolves_to_the_Windows_PowerShell_folder()
    {
        string expected = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";
        Assert.Equal(expected, ExecutableResolver.Resolve("powershell.exe", true, Sys, p => p == expected));
    }

    [Test]
    public void A_name_without_extension_gets_exe_appended_when_looking_in_System32()
    {
        string resolved = ExecutableResolver.Resolve("sort", true, Sys, p => p == @"C:\Windows\System32\sort.exe");
        Assert.Equal(@"C:\Windows\System32\sort.exe", resolved);
    }

    [Test]
    public void System_directory_with_a_trailing_backslash_does_not_double_the_separator()
    {
        string resolved = ExecutableResolver.Resolve("netsh.exe", true, Sys + @"\", p => p == @"C:\Windows\System32\netsh.exe");
        Assert.Equal(@"C:\Windows\System32\netsh.exe", resolved);
    }

    [Test]
    public void Tools_that_are_not_in_System32_fall_back_to_the_normal_lookup()
    {
        Assert.Equal("winget.exe", ExecutableResolver.Resolve("winget.exe", true, Sys, _ => false));
    }

    [Test]
    public void Names_that_already_contain_a_path_are_left_alone()
    {
        Assert.Equal(@"C:\Tools\x.exe", ExecutableResolver.Resolve(@"C:\Tools\x.exe", true, Sys, _ => true));
        Assert.Equal("/bin/sh", ExecutableResolver.Resolve("/bin/sh", true, Sys, _ => true));
    }
}
