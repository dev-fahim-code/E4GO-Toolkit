using E4GO.Core.Actions;
using E4GO.Core.Network;

namespace E4GO.Core.Tests;

/// <summary>Stage 4: DNS providers, custom DNS, DHCP restore, DNS backup, adapter information and network tests.</summary>
public sealed class NetworkManagementTests
{
    private const string EthGuid = "{3F2504E0-4F89-11D3-9A0C-0305E82C3301}";
    private const string VmGuid = "{6B29FC40-CA47-1067-B31D-00DD010662DA}";

    private static NetworkAdapterInfo Ethernet(string? dhcp = "Enabled", string[]? staticDns = null) => new(
        12, "Ethernet", "Intel(R) Ethernet Connection I219-V", EthGuid, "Up", "AA-BB-CC-DD-EE-FF", "1 Gbps", true, false,
        new[] { "192.168.1.5" }, "192.168.1.1", new[] { "192.168.1.1" }, staticDns ?? Array.Empty<string>(), dhcp);

    private static NetworkAdapterInfo VirtualAdapter() => new(
        7, "vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter", VmGuid, "Up", null, "10 Gbps", false, true,
        new[] { "172.20.0.1" }, null, Array.Empty<string>(), Array.Empty<string>(), "Enabled");

    private static string Script(ActionDefinition action) => action.Command.Arguments[^1];

    // ---------- DNS address validation ----------

    [Test]
    public void Valid_IPv4_addresses_are_accepted_trimmed_and_normalised()
    {
        foreach (string good in new[] { "1.1.1.1", " 8.8.8.8 ", "192.168.0.1", "10.0.0.53", "127.0.0.1", "149.112.112.112", "223.255.255.254" })
        {
            Assert.True(DnsValidation.TryNormalizeIPv4(good, out string normalized, out string error), $"{good}: {error}");
            Assert.Equal(good.Trim(), normalized);
        }
    }

    [Test]
    public void Anything_that_is_not_a_plain_unicast_IPv4_address_is_refused()
    {
        string[] bad =
        {
            "", "   ", "1.1.1", "1.1.1.1.1", "256.1.1.1", "1.1.1.256", "01.1.1.1", "1.1.001.1", "1.1.1.1/24", "1.1.1.1:53",
            "0.0.0.0", "0.1.2.3", "255.255.255.255", "224.0.0.1", "239.1.1.1", "240.0.0.1", "169.254.10.10",
            "::1", "2606:4700:4700::1111", "0x01010101", "16843009", "one.one.one.one", "1.1.1.1 8.8.8.8", "1.1.1.1,8.8.8.8",
            "1.1.1.1; calc", "1.1.1.1 | whoami", "$(calc)", "'1.1.1.1'", "1.1.1.1\n8.8.8.8", "-1.1.1.1",
            "\uFF11.\uFF11.\uFF11.\uFF11", "1.1.1.\u0661", // full-width and Arabic-Indic digits must not pass as digits
        };

        foreach (string text in bad)
        {
            Assert.False(DnsValidation.TryNormalizeIPv4(text, out string normalized, out string error), $"'{text}' was accepted");
            Assert.True(error.Length > 0, $"'{text}' was refused without a message");
            Assert.Equal(string.Empty, normalized);
        }
    }

    [Test]
    public void Server_lists_need_a_primary_allow_a_blank_secondary_and_refuse_duplicates_or_too_many()
    {
        Assert.True(DnsValidation.TryParseServers("1.1.1.1", "1.0.0.1", out var two, out _));
        Assert.SequenceEqual(new[] { "1.1.1.1", "1.0.0.1" }, two);

        Assert.True(DnsValidation.TryParseServers("9.9.9.9", "  ", out var one, out _));
        Assert.SequenceEqual(new[] { "9.9.9.9" }, one);

        Assert.False(DnsValidation.TryParseServers("", "1.0.0.1", out _, out string noPrimary));
        Assert.Contains("IPv4", noPrimary);

        Assert.False(DnsValidation.TryParseServers("1.1.1.1", "1.1.1.1", out _, out string dup));
        Assert.Contains("twice", dup);

        Assert.False(DnsValidation.TryParseServers("1.1.1.1", "nonsense", out _, out _));

        Assert.False(DnsValidation.TryNormalizeList(new[] { "1.1.1.1", "1.0.0.1", "8.8.8.8", "8.8.4.4", "9.9.9.9" }, out _, out string many));
        Assert.Contains("At most", many);
        Assert.False(DnsValidation.TryNormalizeList(Array.Empty<string>(), out _, out _));
    }

    [Test]
    public void The_four_providers_use_the_published_addresses()
    {
        Assert.Equal(4, DnsProviders.All.Count);
        Assert.SequenceEqual(new[] { "1.1.1.1", "1.0.0.1" }, DnsProviders.Cloudflare.Servers);
        Assert.SequenceEqual(new[] { "8.8.8.8", "8.8.4.4" }, DnsProviders.Google.Servers);
        Assert.SequenceEqual(new[] { "9.9.9.9", "149.112.112.112" }, DnsProviders.Quad9.Servers);
        Assert.SequenceEqual(new[] { "94.140.14.14", "94.140.15.15" }, DnsProviders.AdGuard.Servers);

        foreach (DnsProvider provider in DnsProviders.All)
            Assert.True(DnsValidation.TryNormalizeList(provider.Servers, out _, out string error), $"{provider.Name}: {error}");
    }

    // ---------- adapter information ----------

    [Test]
    public void Adapter_list_is_parsed_from_the_marker_line_and_ignores_other_output()
    {
        string json =
            "[{\"Index\":12,\"Name\":\"Ethernet\",\"Description\":\"Intel(R) Ethernet Connection\",\"Guid\":\"{3f2504e0-4f89-11d3-9a0c-0305e82c3301}\"," +
            "\"Status\":\"Up\",\"Mac\":\"AA-BB\",\"LinkSpeed\":\"1 Gbps\",\"Hardware\":true,\"VirtualFlag\":false,\"Ipv4\":\"192.168.1.5\"," + // a bare string, as Windows PowerShell can emit
            "\"Gateway\":\"192.168.1.1\",\"Dns\":[\"192.168.1.1\"],\"StaticDns\":[],\"Dhcp\":\"Enabled\"}," +
            "{\"Index\":7,\"Name\":\"vEthernet (WSL)\",\"Description\":\"Hyper-V Virtual Ethernet Adapter\",\"Guid\":\"{6B29FC40-CA47-1067-B31D-00DD010662DA}\"," +
            "\"Status\":\"Up\",\"Hardware\":false,\"VirtualFlag\":true,\"Ipv4\":[\"172.20.0.1\"],\"Gateway\":\"\",\"Dns\":[],\"StaticDns\":[\"1.1.1.1\",\"1.0.0.1\"],\"Dhcp\":\"Disabled\"}," +
            "{\"Index\":0,\"Name\":\"broken\",\"Guid\":\"{3f2504e0-4f89-11d3-9a0c-0305e82c3301}\"}," +
            "{\"Index\":3,\"Name\":\"no guid\",\"Guid\":\"not-a-guid\"}]";

        var result = AdapterInventory.Parse(new[] { "WARNING: something", "E4GO-JSON:" + json, "[OK] Load network adapters" });

        Assert.True(result.Succeeded, result.Error ?? string.Empty);
        Assert.Equal(2, result.Items.Count, "the adapter with index 0 and the one with a bad GUID must be dropped");

        NetworkAdapterInfo eth = result.Items[0];
        Assert.Equal(EthGuid, eth.Guid, "the GUID is normalised to upper case with braces");
        Assert.SequenceEqual(new[] { "192.168.1.5" }, eth.Ipv4Addresses);
        Assert.True(eth.UsesAutomaticDns);
        Assert.Equal<bool?>(true, eth.DhcpEnabled);
        Assert.False(eth.IsVirtual);
        Assert.Contains("Automatic (DHCP)", eth.DnsDescription);

        NetworkAdapterInfo vm = result.Items[1];
        Assert.True(vm.IsVirtual);
        Assert.False(vm.UsesAutomaticDns);
        Assert.Equal<bool?>(false, vm.DhcpEnabled);
        Assert.Equal("1.1.1.1, 1.0.0.1", vm.DnsDescription);
        Assert.Contains("VIRTUAL", vm.Summary);
    }

    [Test]
    public void A_missing_or_broken_adapter_list_gives_a_message_instead_of_an_exception()
    {
        var none = AdapterInventory.Parse(new[] { "Get-NetAdapter : access denied" });
        Assert.False(none.Succeeded);
        Assert.Equal(0, none.Items.Count);
        Assert.Contains("network adapter", none.Error!);

        var broken = AdapterInventory.Parse(new[] { "E4GO-JSON:[{\"Index\":" });
        Assert.False(broken.Succeeded);
        Assert.Contains("could not be read", broken.Error!);

        var empty = AdapterInventory.Parse(new[] { "E4GO-JSON:[]" });
        Assert.True(empty.Succeeded);
        Assert.Equal(0, empty.Items.Count);
    }

    [Test]
    public void Virtual_adapters_are_recognised_and_doubt_counts_as_virtual()
    {
        Assert.False(AdapterClassifier.IsVirtual(true, false, "Intel(R) Wi-Fi 6 AX201 160MHz", "Wi-Fi"));
        Assert.False(AdapterClassifier.IsVirtual(true, false, "Realtek PCIe GbE Family Controller", "Ethernet"));
        Assert.False(AdapterClassifier.IsVirtual(true, false, "Bluetooth Device (Personal Area Network)", "Bluetooth Network Connection"));

        Assert.True(AdapterClassifier.IsVirtual(false, false, "Realtek PCIe GbE Family Controller", "Ethernet"), "not a hardware interface");
        Assert.True(AdapterClassifier.IsVirtual(true, true, "Realtek PCIe GbE Family Controller", "Ethernet"), "Windows says virtual");
        foreach (string description in new[]
                 {
                     "TAP-Windows Adapter V9", "Hyper-V Virtual Ethernet Adapter", "VMware Virtual Ethernet Adapter for VMnet8", "VirtualBox Host-Only Ethernet Adapter",
                     "NordLynx Tunnel", "WireGuard Tunnel", "Wintun Userspace Tunnel", "Microsoft Wi-Fi Direct Virtual Adapter", "Cisco AnyConnect Secure Mobility Client",
                     "Npcap Loopback Adapter", "Tailscale Tunnel", "ZeroTier Virtual Port",
                 })
            Assert.True(AdapterClassifier.IsVirtual(true, false, description, "Local Area Connection"), $"{description} should count as virtual");
        Assert.True(AdapterClassifier.IsVirtual(true, false, "Some NIC", "vEthernet (Default Switch)"), "the connection name counts too");
    }

    [Test]
    public void Adapter_inventory_actions_are_read_only_and_the_details_check_is_listed_on_Network_Tools()
    {
        ActionDefinition load = AdapterInventory.LoadAction();
        Assert.Equal(RiskLevel.ReadOnly, load.Risk);
        Assert.False(load.RequiresAdmin);
        Assert.Contains("E4GO-JSON:", Script(load));

        var details = ActionCatalog.Create()["Network Tools"].Single(a => a.Title == "Network adapter details");
        Assert.Equal(RiskLevel.ReadOnly, details.Risk);
        Assert.Contains("StaticDns", Script(details));
    }

    // ---------- explicit adapter selection ----------

    [Test]
    public void No_adapter_means_no_action()
    {
        Assert.False(DnsActions.SetProvider(null, DnsProviders.Cloudflare, allowVirtual: true).IsValid);
        Assert.False(DnsActions.SetCustom(null, "1.1.1.1", null, allowVirtual: true).IsValid);
        Assert.False(DnsActions.ResetToAutomatic(null, allowVirtual: true).IsValid);
        Assert.False(DnsActions.Restore(null, new DnsBackup(DateTime.UtcNow, EthGuid, "x", Array.Empty<string>(), "t"), true).IsValid);
        Assert.Contains("Choose a network adapter", DnsActions.SetProvider(null, DnsProviders.Google, false).Error!);
    }

    [Test]
    public void A_virtual_adapter_is_refused_unless_the_caller_explicitly_allows_it()
    {
        foreach (var request in new[]
                 {
                     DnsActions.SetProvider(VirtualAdapter(), DnsProviders.Cloudflare, allowVirtual: false),
                     DnsActions.SetCustom(VirtualAdapter(), "1.1.1.1", null, allowVirtual: false),
                     DnsActions.ResetToAutomatic(VirtualAdapter(), allowVirtual: false),
                 })
        {
            Assert.False(request.IsValid, "a virtual adapter must not be changed without the explicit opt-in");
            Assert.Contains("virtual adapter", request.Error!);
        }

        var allowed = DnsActions.SetProvider(VirtualAdapter(), DnsProviders.Cloudflare, allowVirtual: true);
        Assert.True(allowed.IsValid, allowed.Error ?? string.Empty);
        Assert.Contains("VIRTUAL adapter", allowed.Action!.Impact!, "the confirmation must warn about it");
    }

    [Test]
    public void An_adapter_that_cannot_be_identified_is_refused()
    {
        Assert.False(DnsActions.SetProvider(Ethernet() with { InterfaceIndex = 0 }, DnsProviders.Google, false).IsValid);
        Assert.False(DnsActions.SetProvider(Ethernet() with { InterfaceIndex = -4 }, DnsProviders.Google, false).IsValid);
        Assert.False(DnsActions.SetProvider(Ethernet() with { Guid = "not a guid" }, DnsProviders.Google, false).IsValid);
        Assert.False(DnsActions.SetProvider(Ethernet() with { Guid = "{3F2504E0-4F89-11D3-9A0C-0305E82C3301}'; calc; '" }, DnsProviders.Google, false).IsValid);
    }

    // ---------- provider and custom DNS actions ----------

    [Test]
    public void Each_provider_action_is_a_confirmed_admin_change_that_names_the_adapter_and_the_servers()
    {
        foreach (DnsProvider provider in DnsProviders.All)
        {
            var request = DnsActions.SetProvider(Ethernet(), provider, allowVirtual: false);
            Assert.True(request.IsValid, request.Error ?? string.Empty);

            ActionDefinition action = request.Action!;
            Assert.Equal("Network Tools", action.Page);
            Assert.Equal(RiskLevel.Changes, action.Risk);
            Assert.Equal(ConfirmationMode.YesNo, action.Confirmation);
            Assert.True(action.RequiresAdmin, "changing DNS needs administrator rights");

            Assert.Contains("Ethernet", action.Impact!);
            Assert.Contains(provider.Primary, action.Impact!);
            Assert.Contains(provider.Secondary, action.Impact!);
            Assert.Contains("Only this adapter changes", action.Impact!);

            string script = Script(action);
            Assert.Contains($"@('{provider.Primary}', '{provider.Secondary}')", script);
            Assert.Contains("$index = 12", script);
            Assert.Contains($"'{EthGuid}'", script);
            Assert.Contains("-ServerAddresses $servers", script);
            Assert.False(script.Contains("-ResetServerAddresses"), "a provider change must not also reset");
        }
    }

    [Test]
    public void The_script_checks_the_adapter_again_before_changing_anything()
    {
        string script = Script(DnsActions.SetProvider(Ethernet(), DnsProviders.Cloudflare, false).Action!);

        int guardAt = script.IndexOf("-ne $expectedGuid", StringComparison.Ordinal);
        int changeAt = script.IndexOf("Set-DnsClientServerAddress", StringComparison.Ordinal);
        Assert.True(guardAt > 0 && changeAt > guardAt, "the GUID check must come before the change");
        Assert.Contains("exit 1", script);
        Assert.Contains("E4GO-JSON:", script, "the previous DNS is reported so it can be backed up");
    }

    [Test]
    public void Custom_DNS_accepts_one_or_two_valid_servers_and_rebuilds_them_from_numbers()
    {
        var two = DnsActions.SetCustom(Ethernet(), " 192.168.1.53 ", "9.9.9.9", false);
        Assert.True(two.IsValid, two.Error ?? string.Empty);
        Assert.Contains("@('192.168.1.53', '9.9.9.9')", Script(two.Action!));
        Assert.Contains("custom DNS", two.Action!.Impact!);

        var one = DnsActions.SetCustom(Ethernet(), "1.1.1.1", "", false);
        Assert.True(one.IsValid, one.Error ?? string.Empty);
        Assert.Contains("@('1.1.1.1')", Script(one.Action!));
    }

    [Test]
    public void Custom_DNS_refuses_bad_input_and_nothing_typed_reaches_a_script()
    {
        string[] hostile = { "1.1.1.1; Remove-Item C:\\ -Recurse", "$(calc)", "1.1.1.1' ; calc ; '", "1.1.1.1\r\ncalc", "`calc`", "1.1.1.1 -ServerAddresses 2.2.2.2" };
        foreach (string text in hostile)
        {
            Assert.False(DnsActions.SetCustom(Ethernet(), text, null, false).IsValid, $"'{text}' as primary");
            Assert.False(DnsActions.SetCustom(Ethernet(), "1.1.1.1", text, false).IsValid, $"'{text}' as secondary");
        }

        Assert.False(DnsActions.SetCustom(Ethernet(), "", "8.8.8.8", false).IsValid, "primary is required");
        Assert.False(DnsActions.SetCustom(Ethernet(), "8.8.8.8", "8.8.8.8", false).IsValid, "duplicates");
        Assert.False(DnsActions.SetCustom(Ethernet(), "0.0.0.0", null, false).IsValid);
    }

    // ---------- automatic (DHCP) restoration ----------

    [Test]
    public void Automatic_DNS_resets_the_adapter_to_DHCP_and_is_a_confirmed_admin_change()
    {
        var request = DnsActions.ResetToAutomatic(Ethernet(staticDns: new[] { "1.1.1.1", "1.0.0.1" }), false);
        Assert.True(request.IsValid, request.Error ?? string.Empty);

        ActionDefinition action = request.Action!;
        Assert.Equal(RiskLevel.Changes, action.Risk);
        Assert.True(action.RequiresAdmin);
        Assert.Contains("-ResetServerAddresses", Script(action));
        Assert.False(Script(action).Contains("-ServerAddresses $servers"));
        Assert.Contains("1.1.1.1, 1.0.0.1", action.Impact!, "the confirmation shows what is being replaced");
    }

    [Test]
    public void Automatic_DNS_is_refused_for_a_fixed_IP_adapter_and_the_script_checks_it_again()
    {
        var refused = DnsActions.ResetToAutomatic(Ethernet(dhcp: "Disabled"), false);
        Assert.False(refused.IsValid);
        Assert.Contains("fixed IP address", refused.Error!);

        string script = Script(DnsActions.ResetToAutomatic(Ethernet(dhcp: null), false).Action!);
        Assert.Contains("Get-NetIPInterface", script, "the state can have changed since the list was loaded");
        Assert.Contains("'Disabled'", script);
        Assert.True(script.IndexOf("'Disabled'", StringComparison.Ordinal) < script.IndexOf("Set-DnsClientServerAddress", StringComparison.Ordinal));
    }

    // ---------- backup and restore ----------

    [Test]
    public void Restore_puts_back_what_was_saved_for_that_adapter_only()
    {
        var staticBackup = new DnsBackup(new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), EthGuid, "Ethernet", new[] { "192.168.1.53", "9.9.9.9" }, "before-change");
        var set = DnsActions.Restore(Ethernet(), staticBackup, false);
        Assert.True(set.IsValid, set.Error ?? string.Empty);
        Assert.Contains("@('192.168.1.53', '9.9.9.9')", Script(set.Action!));
        Assert.Contains("Restores", set.Action!.Impact!);

        var autoBackup = staticBackup with { StaticDns = Array.Empty<string>() };
        var auto = DnsActions.Restore(Ethernet(staticDns: new[] { "1.1.1.1" }), autoBackup, false);
        Assert.True(auto.IsValid, auto.Error ?? string.Empty);
        Assert.Contains("-ResetServerAddresses", Script(auto.Action!), "an automatic backup restores to DHCP");

        var other = DnsActions.Restore(VirtualAdapter(), staticBackup, allowVirtual: true);
        Assert.False(other.IsValid, "a backup of one adapter must never be applied to another");
        Assert.Contains("different adapter", other.Error!);

        Assert.False(DnsActions.Restore(Ethernet(), null, false).IsValid);
    }

    [Test]
    public void Restore_refuses_a_backup_that_holds_an_invalid_address()
    {
        var tampered = new DnsBackup(DateTime.UtcNow, EthGuid, "Ethernet", new[] { "1.1.1.1; calc" }, "edited by hand");
        var request = DnsActions.Restore(Ethernet(), tampered, false);

        Assert.False(request.IsValid);
        Assert.Contains("invalid DNS address", request.Error!);
    }

    [Test]
    public void The_backup_store_keeps_newest_first_ignores_repeats_and_limits_the_history()
    {
        using var temp = new TempDir();
        var store = new DnsBackupStore(temp.File("sub\\dns.json".Replace('\\', Path.DirectorySeparatorChar)));
        DateTime t0 = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

        Assert.Equal(0, store.Load().Count, "no file yet");
        Assert.True(store.Add(new DnsBackup(t0, EthGuid.ToLowerInvariant(), "Ethernet", Array.Empty<string>(), "before-change")));
        Assert.False(store.Add(new DnsBackup(t0.AddMinutes(1), EthGuid, "Ethernet", Array.Empty<string>(), "manual")), "identical to the newest one");
        Assert.True(store.Add(new DnsBackup(t0.AddMinutes(2), EthGuid, "Ethernet", new[] { "1.1.1.1", "1.0.0.1" }, "before-change")));
        Assert.True(store.Add(new DnsBackup(t0.AddMinutes(3), VmGuid, "vEthernet", new[] { "8.8.8.8" }, "manual")));

        IReadOnlyList<DnsBackup> eth = store.ForAdapter(EthGuid);
        Assert.Equal(2, eth.Count);
        Assert.True(eth[0].CreatedUtc > eth[1].CreatedUtc, "newest first");
        Assert.Equal("1.1.1.1, 1.0.0.1", eth[0].Describe());
        Assert.True(eth[1].IsAutomatic);
        Assert.Equal(EthGuid, eth[1].AdapterGuid, "GUIDs are stored in one format so they match");
        Assert.Equal(1, store.ForAdapter(VmGuid).Count);
        Assert.Equal(0, store.ForAdapter("not a guid").Count);

        for (int i = 0; i < 15; i++)
            store.Add(new DnsBackup(t0.AddHours(1 + i), EthGuid, "Ethernet", new[] { $"10.0.0.{i + 1}" }, "manual"));
        Assert.Equal(DnsBackupStore.MaxPerAdapter, store.ForAdapter(EthGuid).Count, "only the newest few are kept");
        Assert.Equal(1, store.ForAdapter(VmGuid).Count, "another adapter's history is untouched");
    }

    [Test]
    public void The_backup_store_survives_a_corrupt_or_hand_edited_file()
    {
        using var temp = new TempDir();
        string path = temp.File("dns.json");

        File.WriteAllText(path, "{ not json");
        Assert.Equal(0, new DnsBackupStore(path).Load().Count);

        File.WriteAllText(path, """
            { "Version": 1, "Entries": [
              { "CreatedUtc": "2026-12-01T08:00:00Z", "AdapterGuid": "{3F2504E0-4F89-11D3-9A0C-0305E82C3301}", "AdapterName": "ok", "StaticDns": ["1.1.1.1"], "Source": "manual" },
              { "CreatedUtc": "2026-12-01T09:00:00Z", "AdapterGuid": "{3F2504E0-4F89-11D3-9A0C-0305E82C3301}", "AdapterName": "bad address", "StaticDns": ["1.1.1.1; calc"], "Source": "manual" },
              { "CreatedUtc": "2026-12-01T10:00:00Z", "AdapterGuid": "nonsense", "AdapterName": "bad guid", "StaticDns": [], "Source": "manual" },
              { "CreatedUtc": "0001-01-01T00:00:00Z", "AdapterGuid": "{3F2504E0-4F89-11D3-9A0C-0305E82C3301}", "AdapterName": "no date", "StaticDns": [], "Source": "manual" }
            ] }
            """);
        var loaded = new DnsBackupStore(path).Load();
        Assert.Equal(1, loaded.Count, "entries with a bad address, a bad GUID or no date are dropped, the good one stays");
        Assert.Equal("ok", loaded[0].AdapterName);

        Assert.Throws<ArgumentException>(() => new DnsBackupStore(path).Add(new DnsBackup(DateTime.UtcNow, EthGuid, "x", new[] { "bad" }, "t")));
        Assert.Throws<ArgumentException>(() => new DnsBackupStore(path).Add(new DnsBackup(DateTime.UtcNow, "bad guid", "x", Array.Empty<string>(), "t")));
    }

    [Test]
    public void The_previous_DNS_is_read_from_the_marker_line_a_change_prints()
    {
        Assert.SequenceEqual(new[] { "9.9.9.9", "149.112.112.112" },
            DnsBackupStore.ReadBeforeState(new[] { "Adapter: Ethernet", "E4GO-JSON:{\"StaticDns\":[\"9.9.9.9\",\"149.112.112.112\"]}" })!);
        Assert.Equal(0, DnsBackupStore.ReadBeforeState(new[] { "E4GO-JSON:{\"StaticDns\":[]}" })!.Count, "empty means it was automatic");
        Assert.SequenceEqual(new[] { "9.9.9.9" }, DnsBackupStore.ReadBeforeState(new[] { "E4GO-JSON:{\"StaticDns\":\"9.9.9.9\"}" })!, "a bare string is a one-item list");

        Assert.True(DnsBackupStore.ReadBeforeState(new[] { "no marker here" }) is null);
        Assert.True(DnsBackupStore.ReadBeforeState(new[] { "E4GO-JSON:{broken" }) is null);
        Assert.True(DnsBackupStore.ReadBeforeState(new[] { "E4GO-JSON:{\"StaticDns\":[\"1.1.1.1; calc\"]}" }) is null, "an invalid address is never trusted");
    }

    // ---------- testing DNS ----------

    [Test]
    public void The_custom_DNS_test_is_read_only_validates_addresses_and_builds_the_script_from_them()
    {
        var request = DnsActions.Test(new[] { "1.1.1.1", " 8.8.8.8 " });
        Assert.True(request.IsValid, request.Error ?? string.Empty);

        ActionDefinition action = request.Action!;
        Assert.Equal(RiskLevel.ReadOnly, action.Risk);
        Assert.Equal(ConfirmationMode.None, action.Confirmation);
        Assert.False(action.RequiresAdmin);
        Assert.Contains("Resolve-DnsName", Script(action));
        Assert.Contains("Server = '8.8.8.8'", Script(action));

        Assert.False(DnsActions.Test(new[] { "1.1.1.1", "bad" }).IsValid);
        Assert.False(DnsActions.Test(Array.Empty<string>()).IsValid);
        Assert.False(DnsActions.Test(new[] { "1.1.1.1'; calc; '" }).IsValid);
    }

    [Test]
    public void The_fixed_network_checks_exist_are_read_only_and_cover_every_provider()
    {
        var page = ActionCatalog.Create()["Network Tools"];

        var dnsTest = page.Single(a => a.Title == "DNS connectivity test");
        Assert.Equal(RiskLevel.ReadOnly, dnsTest.Risk);
        Assert.Contains("Resolve-DnsName", Script(dnsTest));
        foreach (DnsProvider provider in DnsProviders.All)
        {
            Assert.Contains(provider.Primary, Script(dnsTest));
            Assert.Contains(provider.Secondary, Script(dnsTest));
        }
        Assert.Contains("Server = ''", Script(dnsTest), "the DNS this PC uses now is tested too");

        var ping = page.Single(a => a.Title == "Ping and latency test");
        Assert.Equal(RiskLevel.ReadOnly, ping.Risk);
        Assert.Contains("NetworkInformation.Ping", Script(ping));
        Assert.Contains("0.0.0.0/0", Script(ping), "the router is found from the default route");
        foreach (DnsProvider provider in DnsProviders.All)
            Assert.Contains(provider.Primary, Script(ping));
        Assert.Contains("Loss %", Script(ping));
        Assert.Contains("Avg ms", Script(ping));
    }

    // ---------- through the real executor ----------

    private static ActionDefinition CloudflareAction() => DnsActions.SetProvider(Ethernet(), DnsProviders.Cloudflare, false).Action!;

    [Test]
    public async Task A_DNS_change_never_runs_in_read_only_mode_or_without_administrator_rights()
    {
        var runner = new FakeRunner();
        var prompt = new FakePrompt { Answer = "y" };
        var executor = new ActionExecutor(runner, new ListLog(), prompt);

        var readOnly = await executor.ExecuteAsync(CloudflareAction(), Defs.ReadOnlyAdmin, new ListProgress(), CancellationToken.None);
        Assert.Equal(ExecutionOutcome.BlockedReadOnlyMode, readOnly.Outcome);

        var standard = await executor.ExecuteAsync(CloudflareAction(), Defs.StandardUser, new ListProgress(), CancellationToken.None);
        Assert.Equal(ExecutionOutcome.BlockedNeedsAdministrator, standard.Outcome);

        Assert.Equal(0, runner.Calls, "nothing may run when the gate says no");
        Assert.Equal(0, prompt.Requests.Count, "and nobody is asked to confirm something that cannot run");
    }

    [Test]
    public async Task A_DNS_change_runs_only_after_a_yes_and_the_confirmation_shows_the_details()
    {
        var runner = new FakeRunner();
        var prompt = new FakePrompt { Answer = null }; // the person closes the dialog
        var executor = new ActionExecutor(runner, new ListLog(), prompt);

        var declined = await executor.ExecuteAsync(CloudflareAction(), Defs.Admin, new ListProgress(), CancellationToken.None);
        Assert.Equal(ExecutionOutcome.Declined, declined.Outcome);
        Assert.Equal(0, runner.Calls);

        Assert.Equal(1, prompt.Requests.Count);
        Assert.Contains("Ethernet", prompt.Requests[0].Action.Impact!);
        Assert.Contains("1.1.1.1", prompt.Requests[0].Action.Impact!);

        prompt.Answer = "y";
        var ran = await executor.ExecuteAsync(CloudflareAction(), Defs.Admin, new ListProgress(), CancellationToken.None);
        Assert.Equal(ExecutionOutcome.Completed, ran.Outcome);
        Assert.Equal(1, runner.Calls);
        Assert.Contains("powershell", runner.LastSpec!.FileName);
    }

    [Test]
    public async Task The_read_only_network_tests_run_in_read_only_mode_without_a_prompt()
    {
        var runner = new FakeRunner();
        var prompt = new FakePrompt();
        var executor = new ActionExecutor(runner, new ListLog(), prompt);

        foreach (ActionDefinition action in new[] { AdapterInventory.LoadAction(), DnsActions.Test(new[] { "1.1.1.1" }).Action! })
        {
            var result = await executor.ExecuteAsync(action, Defs.ReadOnlyStandard, new ListProgress(), CancellationToken.None);
            Assert.Equal(ExecutionOutcome.Completed, result.Outcome, action.Title);
        }

        Assert.Equal(0, prompt.Requests.Count);
    }
}
