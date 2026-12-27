using System.IO;
using System.Windows;
using System.Windows.Controls;
using E4GO.Core;
using E4GO.Core.Actions;
using E4GO.Core.Network;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;

namespace E4GO;

// DNS panel for the Network Tools page. Rules live in E4GO.Core.Network (DnsActions); this file only wires controls to them.
public partial class MainWindow
{
    private readonly DnsBackupStore _dnsBackups = new(Path.Combine(AppPaths.DataDirectory, "dns-backups.json"));

    private UIElement BuildDnsPanel(PanelContext context)
    {
        var adapters = new List<NetworkAdapterInfo>();
        var shown = new List<NetworkAdapterInfo>();
        var backups = new List<DnsBackup>();

        var showVirtual = new CheckBox
        {
            Content = "Include virtual adapters (VPN, virtual machines)",
            Margin = new Thickness(0, 0, 14, 6),
            VerticalAlignment = VerticalAlignment.Center
        };
        ListBox adapterList = PanelList(118);
        TextBlock details = PanelNote("Press \"Load adapters\", then select the one adapter to change. Nothing changes until you confirm.");
        ListBox backupList = PanelList(72);
        TextBox primary = PanelInput(130);
        TextBox secondary = PanelInput(130);

        // The adapter that is selected in the list is the only one a change can apply to; there is no "all adapters" option.
        NetworkAdapterInfo? Selected() =>
            adapterList.SelectedIndex >= 0 && adapterList.SelectedIndex < shown.Count ? shown[adapterList.SelectedIndex] : null;

        bool AllowVirtual() => showVirtual.IsChecked == true;

        void ShowBackups()
        {
            NetworkAdapterInfo? adapter = Selected();
            backups = adapter is null ? new List<DnsBackup>() : _dnsBackups.ForAdapter(adapter.Guid).ToList();
            backupList.ItemsSource = backups.Select(b => $"{b.CreatedUtc.ToLocalTime():g}   {b.Describe()}   ({b.Source})").ToList();

            details.Text = adapter is null
                ? "Select an adapter."
                : $"Selected: {adapter.Name} ({adapter.Status}){(adapter.IsVirtual ? " - VIRTUAL adapter" : string.Empty)}\n" +
                  $"IPv4: {(adapter.Ipv4Addresses.Count > 0 ? string.Join(", ", adapter.Ipv4Addresses) : "-")}    Router: {adapter.Gateway ?? "-"}\n" +
                  $"DNS now: {adapter.DnsDescription}\n" +
                  $"Speed: {adapter.LinkSpeed ?? "-"}    MAC: {adapter.MacAddress ?? "-"}";
        }

        void ShowAdapters()
        {
            string? keep = Selected()?.Guid;
            shown = adapters.Where(a => AllowVirtual() || !a.IsVirtual).ToList();
            adapterList.ItemsSource = shown.Select(a => a.Summary).ToList();
            adapterList.SelectedIndex = keep is null ? -1 : shown.FindIndex(a => a.Guid == keep);
            ShowBackups();
        }

        async Task LoadAsync(bool keepOutput)
        {
            var lines = new List<string>();
            if (!keepOutput) context.Output.Clear();

            ExecutionResult? result = await RunRequestAsync(context, ActionRequest.Ok(AdapterInventory.LoadAction()), lines, quietOnSuccess: true);
            if (!Succeeded(result)) return;

            InventoryResult<NetworkAdapterInfo> parsed = AdapterInventory.Parse(lines);
            if (!parsed.Succeeded)
            {
                context.Output.AppendText(parsed.Error + Environment.NewLine);
                RevealOutput(context.Output);
                return;
            }

            adapters = parsed.Items.ToList();
            ShowAdapters();
            if (!keepOutput)
            {
                int virtualCount = adapters.Count(a => a.IsVirtual);
                context.Output.AppendText($"Found {adapters.Count} network adapter(s), {virtualCount} of them virtual" +
                                          (virtualCount > 0 && !AllowVirtual() ? " (hidden until you tick \"Include virtual adapters\")" : string.Empty) +
                                          $". Select one in the list below.{Environment.NewLine}");
            }
        }

        // One path for every DNS change: build the action from the selected adapter, run it through the executor, then keep a backup of
        // what the adapter had before (the script prints it) and refresh the list.
        async Task ApplyAsync(Func<NetworkAdapterInfo?, ActionRequest> build)
        {
            NetworkAdapterInfo? adapter = Selected();
            var lines = new List<string>();
            ExecutionResult? result = await RunRequestAsync(context, build(adapter), lines);

            // The "before" line only exists if the script actually ran, so it is a true snapshot however the run ended.
            if (adapter is not null && DnsBackupStore.ReadBeforeState(lines) is { } before)
            {
                try
                {
                    _dnsBackups.Add(new DnsBackup(DateTime.UtcNow, adapter.Guid, adapter.Name, before, "before change"));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    context.Output.AppendText(Environment.NewLine + "The previous DNS setting could not be saved as a backup: " + ex.Message + Environment.NewLine);
                }
            }

            if (result?.Outcome is ExecutionOutcome.Completed or ExecutionOutcome.Failed)
                await ReloadKeepingStatusAsync(context, () => LoadAsync(keepOutput: true));
        }

        void BackUpNow()
        {
            NetworkAdapterInfo? adapter = Selected();
            if (adapter is null)
            {
                context.Output.Text = "Select an adapter first.";
                RevealOutput(context.Output);
                return;
            }

            try
            {
                bool saved = _dnsBackups.Add(new DnsBackup(DateTime.UtcNow, adapter.Guid, adapter.Name, adapter.StaticDnsServers, "manual"));
                context.Output.Text = saved
                    ? $"Saved the DNS setting of \"{adapter.Name}\" ({adapter.DnsDescription}) as a backup."
                    : "The newest backup of this adapter already holds exactly this setting, so nothing new was saved.";
                ShowBackups();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                context.Output.Text = "The backup could not be saved: " + ex.Message;
            }

            SetPageStatus(context.PageStatus, "Ready");
            RevealOutput(context.Output);
        }

        Task RestoreAsync()
        {
            DnsBackup? backup = backupList.SelectedIndex >= 0 && backupList.SelectedIndex < backups.Count ? backups[backupList.SelectedIndex] : null;
            return ApplyAsync(a => DnsActions.Restore(a, backup, AllowVirtual()));
        }

        async Task TestAsync()
        {
            IEnumerable<string> typed = new[] { primary.Text, secondary.Text }.Where(t => !string.IsNullOrWhiteSpace(t));
            await RunRequestAsync(context, DnsActions.Test(typed));
        }

        adapterList.SelectionChanged += (_, _) => ShowBackups();
        showVirtual.Click += (_, _) => ShowAdapters();

        WrapPanel providerRow = PanelRow();
        foreach (DnsProvider provider in DnsProviders.All)
        {
            DnsProvider chosen = provider;
            providerRow.Children.Add(PanelButton(chosen.Name, () => ApplyAsync(a => DnsActions.SetProvider(a, chosen, AllowVirtual()))));
        }

        providerRow.Children.Add(PanelButton("Automatic (DHCP)", () => ApplyAsync(a => DnsActions.ResetToAutomatic(a, AllowVirtual()))));

        return PanelCard(
            "DNS settings",
            "Change the IPv4 DNS servers of one network adapter, test servers, and restore an earlier setting. Only the adapter you select is changed, " +
            "and changing DNS needs administrator rights.",
            PanelRow(showVirtual, PanelButton("Load adapters", () => LoadAsync(keepOutput: false), ControlAppearance.Primary)),
            adapterList,
            details,
            PanelNote("Set the selected adapter to:"),
            providerRow,
            PanelNote("Custom IPv4 DNS (the secondary server is optional):"),
            PanelRow(
                PanelLabel("Primary"), primary,
                PanelLabel("Secondary"), secondary,
                PanelButton("Test these servers", TestAsync),
                PanelButton("Apply custom DNS", () => ApplyAsync(a => DnsActions.SetCustom(a, primary.Text, secondary.Text, AllowVirtual())))),
            PanelNote("Backups of the selected adapter, newest first. One is saved automatically before every change."),
            backupList,
            PanelRow(
                PanelButton("Back up DNS now", () => { BackUpNow(); return Task.CompletedTask; }),
                PanelButton("Restore selected backup", RestoreAsync)));
    }
}
