using System.Text.RegularExpressions;
using E4GO.Core.Actions;
using static E4GO.Core.Tests.Stage67Support;

namespace E4GO.Core.Tests;

public sealed class Stage6GamingTests
{
    private const string Page = GamingActions.Page;

    private static readonly string[] ReadOnlyTitles =
    {
        "GPU detection", "GPU driver information", "Official GPU driver download links", "DirectX information",
        "Visual C++ runtime detection", "Preview shader caches", "Gaming overlay troubleshooting", "DDU usage guidance"
    };

    private static IEnumerable<ActionDefinition> ReadOnlyChecks() => New(Page, ReadOnlyTitles);

    // ---- Catalog shape ---------------------------------------------------------------------------------------

    [Test]
    public void All_stage_6_features_are_on_the_gaming_page()
    {
        var titles = Page_().Select(a => a.Title).ToList();
        foreach (string title in ReadOnlyTitles.Append("Clear shader caches"))
            Assert.True(titles.Contains(title), $"'{title}' is missing from the gaming page.");
        Assert.True(titles.Contains("Recent application crashes"), "The existing crash check must still be there.");
    }

    private static IReadOnlyList<ActionDefinition> Page_() => Stage67Support.Page(Page);

    [Test]
    public void Only_the_shader_cache_cleanup_changes_anything()
    {
        foreach (var check in ReadOnlyChecks())
        {
            Assert.Equal(RiskLevel.ReadOnly, check.Risk, $"'{check.Title}' must only read.");
            Assert.False(check.RequiresAdmin, $"'{check.Title}' must not need administrator rights.");
        }

        var clear = Get(Page, "Clear shader caches");
        Assert.Equal(RiskLevel.Changes, clear.Risk);
        Assert.Equal(ConfirmationMode.YesNo, clear.Confirmation);
        Assert.False(clear.RequiresAdmin, "The caches are per-user, so no administrator rights are needed.");
    }

    [Test]
    public void Shader_cache_cleanup_tells_the_user_what_will_happen()
    {
        string impact = Get(Page, "Clear shader caches").Impact!;
        Assert.Contains("rebuild", impact);
        Assert.Contains("stutter", impact);
        Assert.Contains("Recycle Bin", impact);
        Assert.Contains("in use", impact);
        foreach (string folder in GamingActions.ShaderCacheFolders)
            Assert.Contains(folder, impact, "The confirmation must name every folder it clears.");
    }

    // ---- Shader cache safety ---------------------------------------------------------------------------------

    [Test]
    public void Shader_cache_preview_and_cleanup_use_the_same_folder_list()
    {
        string preview = Script(Get(Page, "Preview shader caches"));
        string clear = Script(Get(Page, "Clear shader caches"));
        string list = "$folders = @(" + string.Join(", ", GamingActions.ShaderCacheFolders.Select(f => "'" + f + "'")) + ")";
        Assert.Contains(list, preview);
        Assert.Contains(list, clear);
    }

    [Test]
    public void Shader_cache_folders_are_relative_cache_folders()
    {
        foreach (string folder in GamingActions.ShaderCacheFolders)
        {
            Assert.False(Path.IsPathRooted(folder) || folder.Contains(':') || folder.Contains(".."), $"'{folder}' must stay inside local app data.");
            Assert.True(Regex.IsMatch(folder, @"Cache$"), $"'{folder}' must be a folder whose name ends in Cache.");
        }
    }

    [Test]
    public void Shader_cache_cleanup_deletes_files_only_inside_local_app_data_and_never_through_links()
    {
        string script = Script(Get(Page, "Clear shader caches"));
        Assert.Contains("InsideLocal", script);
        Assert.Contains("ReparsePoint", script);
        Assert.False(script.Contains("-Recurse"), "Recursive deletion could follow a link out of the cache folder.");
        Assert.Equal(1, Regex.Matches(script, @"Remove-Item").Count, "Exactly one delete, of one file at a time.");
        Assert.True(Regex.IsMatch(script, @"Remove-Item -LiteralPath \$file\.FullName"), "Files are removed by literal path.");
        Assert.False(Regex.IsMatch(script, @"[A-Za-z]:\\|ProgramFiles|ProgramData|SystemRoot|\$env:TEMP|\$env:USERPROFILE"), "Only %LOCALAPPDATA% may be used.");
    }

    // ---- Official links --------------------------------------------------------------------------------------

    [Test]
    public void Every_official_link_is_https_and_on_a_vendor_domain()
    {
        foreach (string url in OfficialLinks.All)
            Assert.True(OfficialLinks.IsOfficial(url), $"'{url}' is not an https address on an allowed vendor domain.");
    }

    [Test]
    public void Look_alike_and_insecure_addresses_are_rejected()
    {
        foreach (string bad in new[]
        {
            "http://www.nvidia.com/Download/index.aspx", "https://nvidia.com.example.org/drivers", "https://www.evilnvidia.com/",
            "https://www.amd.com.cn.example.net/", "ftp://www.intel.com/", "not a url", "https://example.com/?u=https://www.nvidia.com/"
        })
            Assert.False(OfficialLinks.IsOfficial(bad), $"'{bad}' must be rejected.");
        Assert.True(OfficialLinks.IsOfficial("https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist"));
    }

    [Test]
    public void Every_web_address_in_a_gaming_script_is_official_and_none_is_left_as_a_placeholder()
    {
        var all = ReadOnlyChecks().Append(Get(Page, "Clear shader caches"));
        foreach (var action in all)
        {
            string script = Script(action);
            Assert.False(script.Contains("@@"), $"'{action.Title}' still has a link placeholder.");
            foreach (Match m in Regex.Matches(script, @"https?://[^\s'""<>)]+"))
                Assert.True(OfficialLinks.IsOfficial(m.Value), $"'{action.Title}' mentions a non-official address: {m.Value}");
        }
        Assert.Throws<InvalidOperationException>(() => OfficialLinks.Apply("see @@NOT_A_LINK@@"));
    }

    [Test]
    public void The_links_check_gives_the_official_page_for_each_vendor()
    {
        string script = Script(Get(Page, "Official GPU driver download links"));
        foreach (string url in new[]
        {
            OfficialLinks.NvidiaDrivers, OfficialLinks.AmdDrivers, OfficialLinks.IntelAutoDetect, OfficialLinks.IntelGraphicsDrivers,
            OfficialLinks.VisualCppRedistributable, OfficialLinks.LegacyDirectXRuntime
        })
            Assert.Contains(url, script);
        Assert.Contains("never downloads or installs", script);
        Assert.Contains("driver updater", script);
    }

    // ---- Nothing is downloaded, installed or launched --------------------------------------------------------

    [Test]
    public void Gaming_scripts_never_download_install_or_launch_drivers()
    {
        var forbidden = new Regex(@"Start-Process|Invoke-\w+|DownloadFile|DownloadString|WebClient|HttpClient|bitsadmin|certutil|msiexec|pnputil|devcon|setup\.exe|Add-WindowsDriver|Install-\w+|Update-\w+",
            RegexOptions.IgnoreCase);
        AssertNoMatch(ReadOnlyChecks().Append(Get(Page, "Clear shader caches")), forbidden, "must not download, install or launch anything");
    }

    [Test]
    public void The_DirectX_check_deletes_only_its_own_temporary_report()
    {
        string script = Script(Get(Page, "DirectX information"));
        Assert.Contains("e4go-dxdiag-", script);
        Assert.Contains("[guid]::NewGuid()", script);
        Assert.Contains("/whql:off", script);
        Assert.Contains(@"System32\dxdiag.exe", script);
        Assert.Equal(1, Regex.Matches(script, @"::Delete\(").Count);
        Assert.Contains("[System.IO.File]::Delete($report)", script);
        Assert.False(script.Contains("Remove-Item"), "The report is removed by exact path only.");
    }

    // ---- Guidance content ------------------------------------------------------------------------------------

    [Test]
    public void DDU_guidance_is_cautious_and_complete()
    {
        string script = Script(Get(Page, "DDU usage guidance"));
        foreach (string part in new[]
        {
            "does not download or run it", "Wagnardsoft", "restore point", "Safe Mode", "Do not use it for routine updates",
            "Perform a clean installation", "AMD Cleanup Utility", OfficialLinks.DisplayDriverUninstaller, OfficialLinks.AmdCleanupUtility,
            "Download the new driver BEFORE", "Disconnect from the internet", "Clean and restart"
        })
            Assert.Contains(part, script);
    }

    [Test]
    public void Visual_cpp_check_covers_every_runtime_family_and_does_not_tell_people_to_install_everything()
    {
        string script = Script(Get(Page, "Visual C++ runtime detection"));
        foreach (string family in new[] { "'2005'", "'2008'", "'2010'", "'2012'", "'2013'", "'2015-2022'" })
            Assert.Contains(family, script);
        Assert.Contains("Install one only when an error names its file", script);
        Assert.Contains("Do not remove existing versions", script);
    }

    [Test]
    public void Overlay_troubleshooting_changes_nothing_and_does_not_suggest_turning_off_antivirus()
    {
        string script = Script(Get(Page, "Gaming overlay troubleshooting"));
        Assert.Contains("nothing is changed for you", script);
        Assert.Contains("Do not turn off your antivirus", script);
        Assert.False(Regex.IsMatch(script, @"Set-ItemProperty|New-ItemProperty|Remove-ItemProperty|reg\s+add", RegexOptions.IgnoreCase));
    }

    // ---- PowerShell: syntax and helper functions -------------------------------------------------------------

    [Test]
    public void Every_gaming_script_is_valid_powershell()
    {
        PowerShellHost.RequireOrSkip();
        var scripts = ScriptsByTitle(ReadOnlyChecks().Append(Get(Page, "Clear shader caches")));
        var errors = PowerShellHost.ParseErrors(scripts);
        Assert.True(errors.Count == 0, "PowerShell syntax errors:\n  " + string.Join("\n  ", errors));
    }

    [Test]
    public void Helper_functions_give_the_right_answers_for_real_world_values()
    {
        PowerShellHost.RequireOrSkip();
        const string probe = """

            'nv1=' + (ConvertTo-NvidiaDriverVersion '31.0.15.5123')
            'nv2=' + (ConvertTo-NvidiaDriverVersion '24.21.13.9826')
            'nv3=' + (ConvertTo-NvidiaDriverVersion '32.0.15.9671')
            'nv4=' + (ConvertTo-NvidiaDriverVersion 'not a version')
            'v1=' + (Get-GpuVendor 'PCI\VEN_10DE&DEV_2684&SUBSYS_1' 'whatever')
            'v2=' + (Get-GpuVendor 'PCI\VEN_1002&DEV_744C' 'whatever')
            'v3=' + (Get-GpuVendor 'PCI\VEN_8086&DEV_A780' 'whatever')
            'v4=' + (Get-GpuVendor 'ROOT\BASICDISPLAY\0000' 'NVIDIA GeForce GTX 1060')
            'v5=' + (Get-GpuVendor '' 'AMD Radeon(TM) Graphics')
            'v6=' + (Get-GpuVendor '' 'Intel(R) Arc(TM) A750 Graphics')
            'v7=' + (Get-GpuVendor 'PCI\VEN_1234' 'Some Other Card')
            'virt1=' + (Test-VirtualGpu 'Microsoft Basic Display Adapter')
            'virt2=' + (Test-VirtualGpu 'NVIDIA GeForce RTX 4070')
            'virt3=' + (Test-VirtualGpu 'Parsec Virtual Display Adapter')
            foreach ($n in 'Microsoft Visual C++ 2010  x64 Redistributable - 10.0.40219', 'Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.38.33135',
                'Microsoft Visual C++ 2008 Redistributable - x86 9.0.30729.6161', 'Microsoft Visual C++ 2013 Redistributable (x86) - 12.0.40664',
                'Microsoft Visual C++ v14 Redistributable (arm64) - 14.50.1', 'Microsoft Visual C++ 2005 Redistributable', 'Microsoft Visual Studio Code') {
                $f = Get-VcFamily $n
                if ($f) { 'vc=' + $f.Family + '|' + $f.Arch } else { 'vc=none' }
            }
            'age=' + (Get-AgeDays ([DateTime]::Now.AddDays(-10.5)))
            'age2=' + [string](Get-AgeDays $null)
            """;
        var result = PowerShellHost.RunScript(ScriptSnippets.Common + "\n" + probe, TimeSpan.FromSeconds(30));
        Assert.True(!result.TimedOut && result.ExitCode == 0 && result.StdErr.Length == 0, "Helper probe failed: " + result.All);

        var values = result.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        Assert.SequenceEqual(new[]
        {
            "nv1=551.23", "nv2=398.26", "nv3=596.71", "nv4=",
            "v1=NVIDIA", "v2=AMD", "v3=Intel", "v4=NVIDIA", "v5=AMD", "v6=Intel", "v7=Other",
            "virt1=True", "virt2=False", "virt3=True",
            "vc=2010|x64", "vc=2015-2022|x64", "vc=2008|x86", "vc=2013|x86", "vc=2015-2022|arm64", "vc=2005|x86", "vc=none",
            "age=10", "age2="
        }, values);
    }

    // ---- PowerShell: real behaviour --------------------------------------------------------------------------

    [Test]
    public void Read_only_gaming_checks_finish_cleanly_without_raw_errors()
    {
        PowerShellHost.RequireOrSkip();
        foreach (var check in ReadOnlyChecks())
        {
            var result = PowerShellHost.RunAction(check, TimeSpan.FromSeconds(80));
            Assert.False(result.TimedOut, $"'{check.Title}' did not finish.");
            Assert.True(result.ExitCode is 0 or 1, $"'{check.Title}' exited with {result.ExitCode}: {result.All}");
            Assert.True(result.StdErr.Trim().Length == 0, $"'{check.Title}' wrote raw errors: {result.StdErr}");
            Assert.True(result.StdOut.Trim().Length > 0, $"'{check.Title}' printed nothing.");
            Assert.False(Regex.IsMatch(result.StdOut, @"At line:\d+|CategoryInfo|Exception calling|is not recognized as"), $"'{check.Title}' leaked a PowerShell error: {result.StdOut}");

            if (!OperatingSystem.IsWindows())
            {
                // On a PC without the Windows features these scripts need, they must say so in plain words.
                Assert.True(Regex.IsMatch(result.StdOut, @"Unavailable|could not|not found|no graphics|Windows reports|None of the common|GUIDANCE|OFFICIAL GPU DRIVER", RegexOptions.IgnoreCase),
                    $"'{check.Title}' gave no plain explanation on an unsupported system: {result.StdOut}");
            }
        }
    }

    [Test]
    public void Shader_cleanup_removes_only_cache_files_and_leaves_links_and_other_folders_alone()
    {
        PowerShellHost.RequireOrSkip();
        string root = Path.Combine(Path.GetTempPath(), "e4go-shader-" + Guid.NewGuid().ToString("N"));
        string local = Path.Combine(root, "local");
        string outside = Path.Combine(root, "outside");
        string outsideForFolderLink = Path.Combine(root, "outside-folder-link");
        try
        {
            string dx = Path.Combine(local, "NVIDIA", "DXCache");
            Directory.CreateDirectory(Path.Combine(dx, "sub"));
            File.WriteAllText(Path.Combine(dx, "a.bin"), new string('x', 4096));
            File.WriteAllText(Path.Combine(dx, "sub", "b.bin"), "b");
            Directory.CreateDirectory(Path.Combine(local, "AMD", "DxCache"));
            File.WriteAllText(Path.Combine(local, "AMD", "DxCache", "c.bin"), "c");
            Directory.CreateDirectory(Path.Combine(local, "D3DSCache"));
            Directory.CreateDirectory(Path.Combine(local, "NVIDIA", "Settings"));
            File.WriteAllText(Path.Combine(local, "NVIDIA", "Settings", "keep.cfg"), "keep");

            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(outside, "precious.txt"), "precious");
            Directory.CreateDirectory(outsideForFolderLink);
            File.WriteAllText(Path.Combine(outsideForFolderLink, "precious2.txt"), "precious2");
            bool linksCreated = TryLink(Path.Combine(dx, "link"), outside) && TryLink(Path.Combine(local, "AMD", "GLCache"), outsideForFolderLink);

            var env = new Dictionary<string, string?> { ["LOCALAPPDATA"] = local };

            var preview = PowerShellHost.RunAction(Get(Page, "Preview shader caches"), TimeSpan.FromSeconds(60), env);
            Assert.True(preview.ExitCode == 0 && preview.StdErr.Length == 0, "Preview failed: " + preview.All);
            Assert.Contains("Total: 3 files", preview.StdOut, "The preview must count only real cache files.");
            Assert.Contains(@"NVIDIA\DXCache", preview.StdOut);
            Assert.True(File.Exists(Path.Combine(dx, "a.bin")), "The preview must not delete anything.");

            var clear = PowerShellHost.RunAction(Get(Page, "Clear shader caches"), TimeSpan.FromSeconds(60), env);
            Assert.True(clear.ExitCode == 0 && clear.StdErr.Length == 0, "Cleanup failed: " + clear.All);
            Assert.Contains("Deleted 3 files", clear.StdOut);

            Assert.False(File.Exists(Path.Combine(dx, "a.bin")), "a.bin should be gone.");
            Assert.False(File.Exists(Path.Combine(dx, "sub", "b.bin")), "b.bin should be gone.");
            Assert.False(File.Exists(Path.Combine(local, "AMD", "DxCache", "c.bin")), "c.bin should be gone.");
            Assert.True(Directory.Exists(dx) && Directory.Exists(Path.Combine(dx, "sub")), "The folders themselves must stay.");
            Assert.True(File.Exists(Path.Combine(local, "NVIDIA", "Settings", "keep.cfg")), "Files outside the cache folders must stay.");
            if (linksCreated)
            {
                Assert.True(File.Exists(Path.Combine(outside, "precious.txt")), "A link inside a cache folder must not be followed.");
                Assert.True(File.Exists(Path.Combine(outsideForFolderLink, "precious2.txt")), "A cache folder that is a link must be skipped.");
                Assert.Contains("it is a link", clear.StdOut);
            }
        }
        finally
        {
            DeleteQuietly(root);
        }
    }

    [Test]
    public void Shader_cleanup_stops_with_a_clear_message_when_local_app_data_is_missing()
    {
        PowerShellHost.RequireOrSkip();
        string missing = Path.Combine(Path.GetTempPath(), "e4go-does-not-exist-" + Guid.NewGuid().ToString("N"));
        foreach (string title in new[] { "Preview shader caches", "Clear shader caches" })
        {
            foreach (string? value in new string?[] { null, missing })
            {
                var result = PowerShellHost.RunAction(Get(Page, title), TimeSpan.FromSeconds(60), new Dictionary<string, string?> { ["LOCALAPPDATA"] = value });
                Assert.Equal(1, result.ExitCode, $"'{title}' should stop. Output: {result.All}");
                Assert.Contains("could not be found", result.StdOut);
                Assert.True(result.StdErr.Length == 0, "No raw errors: " + result.StdErr);
            }
        }
    }

    private static bool TryLink(string linkPath, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false; // Windows without Developer Mode cannot create links without elevation; the link assertions are then skipped.
        }
    }

    private static void DeleteQuietly(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
