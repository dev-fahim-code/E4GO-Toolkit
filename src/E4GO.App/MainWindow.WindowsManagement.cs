using System.Windows;
using System.Windows.Controls;
using E4GO.Core.Actions;
using E4GO.Core.WindowsManagement;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;
using Microsoft.Win32;

namespace E4GO;

// Startup, services and app update panels. Rules live in E4GO.Core.WindowsManagement; this file only wires controls to them.
public partial class MainWindow
{
    // ---------------------------------------------------------------- startup entries

    private UIElement BuildStartupPanel(PanelContext context)
    {
        var entries = new List<StartupEntry>();
        ListBox list = PanelList(150);

        StartupEntry? Selected() => list.SelectedIndex >= 0 && list.SelectedIndex < entries.Count ? entries[list.SelectedIndex] : null;

        async Task LoadAsync(bool keepOutput)
        {
            var lines = new List<string>();
            if (!keepOutput) context.Output.Clear();

            ExecutionResult? result = await RunRequestAsync(context, ActionRequest.Ok(StartupInventory.LoadAction()), lines, quietOnSuccess: true);
            if (!Succeeded(result)) return;

            InventoryResult<StartupEntry> parsed = StartupInventory.Parse(lines);
            if (!parsed.Succeeded)
            {
                context.Output.AppendText(parsed.Error + Environment.NewLine);
                RevealOutput(context.Output);
                return;
            }

            entries = parsed.Items.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
            list.ItemsSource = entries.Select(e => e.Summary).ToList();
            if (!keepOutput)
                context.Output.AppendText($"Found {entries.Count} startup entries. [On] starts with Windows, [Off] does not.{Environment.NewLine}");
        }

        async Task ChangeAsync(bool enable)
        {
            ExecutionResult? result = await RunRequestAsync(context, StartupActions.SetEnabled(Selected(), enable));
            if (result?.Outcome is ExecutionOutcome.Completed)
                await ReloadKeepingStatusAsync(context, () => LoadAsync(keepOutput: true));
        }

        return PanelCard(
            "Startup applications",
            "Programs that start when Windows starts. Switching one off keeps it in Windows (nothing is deleted) and you can switch it on again here " +
            "or in Task Manager. Entries for all users need administrator rights, and a change applies at the next sign-in.",
            PanelRow(PanelButton("Load startup entries", () => LoadAsync(keepOutput: false), ControlAppearance.Primary)),
            list,
            PanelRow(
                PanelButton("Switch on", () => ChangeAsync(true)),
                PanelButton("Switch off", () => ChangeAsync(false))));
    }

    // ---------------------------------------------------------------- services

    private UIElement BuildServicesPanel(PanelContext context)
    {
        var services = new List<ServiceInfo>();
        var shown = new List<ServiceInfo>();
        ListBox list = PanelList(200);
        TextBox filter = PanelInput(220);
        var runningOnly = new CheckBox { Content = "Running only", Margin = new Thickness(0, 0, 14, 6), VerticalAlignment = VerticalAlignment.Center };

        ServiceInfo? Selected() => list.SelectedIndex >= 0 && list.SelectedIndex < shown.Count ? shown[list.SelectedIndex] : null;

        void ShowServices()
        {
            string text = filter.Text.Trim();
            shown = services
                .Where(s => runningOnly.IsChecked != true || s.IsRunning)
                .Where(s => text.Length == 0
                            || s.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                            || s.DisplayName.Contains(text, StringComparison.OrdinalIgnoreCase))
                .ToList();
            list.ItemsSource = shown.Select(s => s.Summary).ToList();
        }

        async Task LoadAsync(bool keepOutput)
        {
            var lines = new List<string>();
            if (!keepOutput) context.Output.Clear();

            ExecutionResult? result = await RunRequestAsync(context, ActionRequest.Ok(ServiceInventory.LoadAction()), lines, quietOnSuccess: true);
            if (!Succeeded(result)) return;

            InventoryResult<ServiceInfo> parsed = ServiceInventory.Parse(lines);
            if (!parsed.Succeeded)
            {
                context.Output.AppendText(parsed.Error + Environment.NewLine);
                RevealOutput(context.Output);
                return;
            }

            services = parsed.Items.ToList();
            ShowServices();
            if (!keepOutput)
                context.Output.AppendText($"Found {services.Count} services. Use the filter to narrow the list, then select one.{Environment.NewLine}");
        }

        async Task ChangeAsync(ServiceCommand command)
        {
            ExecutionResult? result = await RunRequestAsync(context, ServiceActions.Create(command, Selected()));
            if (result?.Outcome is ExecutionOutcome.Completed or ExecutionOutcome.Failed)
                await ReloadKeepingStatusAsync(context, () => LoadAsync(keepOutput: true));
        }

        filter.TextChanged += (_, _) => ShowServices();
        runningOnly.Click += (_, _) => ShowServices();

        return PanelCard(
            "Windows services",
            "Start, stop, restart or change the startup type of one service. Core Windows and security services are marked PROTECTED and can only be started. Windows Update and a few others cannot be disabled. " +
            "Stopping a service never forces other services that depend on it, and every change needs administrator rights and your confirmation.",
            PanelRow(
                PanelButton("Load services", () => LoadAsync(keepOutput: false), ControlAppearance.Primary),
                PanelLabel("Filter"), filter, runningOnly),
            list,
            PanelRow(
                PanelButton("Start", () => ChangeAsync(ServiceCommand.Start)),
                PanelButton("Stop", () => ChangeAsync(ServiceCommand.Stop)),
                PanelButton("Restart", () => ChangeAsync(ServiceCommand.Restart))),
            PanelNote("Startup type:"),
            PanelRow(
                PanelButton("Automatic", () => ChangeAsync(ServiceCommand.SetAutomatic)),
                PanelButton("Manual", () => ChangeAsync(ServiceCommand.SetManual)),
                PanelButton("Disabled", () => ChangeAsync(ServiceCommand.SetDisabled))));
    }

    // ---------------------------------------------------------------- app updates, export and import (winget)

    private UIElement BuildAppUpdatesPanel(PanelContext context)
    {
        var packages = new List<WingetPackage>();
        ListBox list = PanelList(170);

        List<WingetPackage> Ticked() => list.Items.OfType<CheckBox>()
            .Where(box => box.IsChecked == true)
            .Select(box => box.Tag)
            .OfType<WingetPackage>()
            .ToList();

        void SetAllTicks(bool ticked)
        {
            foreach (CheckBox box in list.Items.OfType<CheckBox>())
                box.IsChecked = ticked;
        }

        async Task CheckAsync(bool keepOutput)
        {
            // The list comes from the existing "Available app updates (winget)" check, so there is one script, not two.
            ActionDefinition? check = _actions.TryGetValue(WingetActions.Page, out IReadOnlyList<ActionDefinition>? pageActions)
                ? pageActions.FirstOrDefault(a => a.Title == WingetUpdates.CheckActionTitle)
                : null;
            if (check is null)
            {
                context.Output.Text = "The winget update check is not available in this build.";
                return;
            }

            var lines = new List<string>();
            if (!keepOutput) context.Output.Clear();

            ExecutionResult? result = await RunActionAsync(check, context.Output, context.PageStatus, context.SaveResultButton, lines, quietOnSuccess: true);
            if (!Succeeded(result)) return;

            WingetUpdateList found = WingetUpdates.Parse(lines);
            packages = found.Packages.ToList();
            list.Items.Clear();
            foreach (WingetPackage package in packages)
                list.Items.Add(new CheckBox { Content = package.Summary, Tag = package, Margin = new Thickness(2) });

            string message = found.Status switch
            {
                WingetListStatus.WingetMissing =>
                    "winget is not available for this account. Install or repair \"App Installer\" from the Microsoft Store to use app updates.",
                WingetListStatus.NoTable =>
                    "No updates were found. winget said: " + string.Join(" ", lines
                        .Where(l => l.Trim().Length > 2 && !l.StartsWith("[OK]", StringComparison.Ordinal) && !l.StartsWith("[WARNING]", StringComparison.Ordinal))
                        .Take(4)),
                _ => packages.Count == 0
                    ? "Every app that winget manages is up to date."
                    : $"{packages.Count} update(s) available. Tick the apps to update, then press \"Update ticked apps\"." +
                      (found.SkippedRows > 0
                          ? $" {found.SkippedRows} more row(s) could not be read because winget shortened their names; update those with winget directly."
                          : string.Empty)
            };

            // Appended, not assigned: the output was cleared before a fresh check, and any warnings it printed must stay visible.
            if (keepOutput) context.Output.AppendText(Environment.NewLine);
            context.Output.AppendText(message + Environment.NewLine);
            if (!keepOutput && packages.Count == 0) RevealOutput(context.Output); // nothing listed: the message is the result
        }

        async Task UpdateAsync()
        {
            ExecutionResult? result = await RunRequestAsync(context, WingetActions.UpdateSelected(Ticked()));
            if (result?.Outcome is ExecutionOutcome.Completed or ExecutionOutcome.Failed)
                await ReloadKeepingStatusAsync(context, () => CheckAsync(keepOutput: true));
        }

        async Task ExportAsync()
        {
            var dialog = new SaveFileDialog
            {
                Title = "Export the list of installed apps",
                Filter = "winget list (*.json)|*.json",
                FileName = "installed-apps.json",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != true) return;

            await RunRequestAsync(context, WingetActions.Export(dialog.FileName));
        }

        async Task ImportAsync()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Choose a winget export file",
                Filter = "winget list (*.json)|*.json",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true) return;

            if (!WingetExport.TryLoad(dialog.FileName, out WingetExportFile? file, out string error))
            {
                context.Output.Text = "Not started. " + error;
                SetPageStatus(context.PageStatus, "Not started", "SystemFillColorCautionBrush");
                RevealOutput(context.Output);
                return;
            }

            await RunRequestAsync(context, WingetActions.Import(dialog.FileName, file));
        }

        return PanelCard(
            "App updates and installed app list",
            "Uses winget. Check which apps have updates, update the ones you tick, and save or restore the list of installed apps. " +
            "If winget is not installed, this panel says so and nothing else happens.",
            PanelRow(
                PanelButton("Check for updates", () => CheckAsync(keepOutput: false), ControlAppearance.Primary),
                PanelButton("Tick all", () => { SetAllTicks(true); return Task.CompletedTask; }),
                PanelButton("Tick none", () => { SetAllTicks(false); return Task.CompletedTask; })),
            list,
            PanelRow(PanelButton("Update ticked apps", UpdateAsync)),
            PanelNote("Installed app list:"),
            PanelRow(
                PanelButton("Export list…", ExportAsync),
                PanelButton("Import list…", ImportAsync)));
    }
}
