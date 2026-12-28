using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Automation;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using E4GO.Core;
using E4GO.Core.Actions;
using E4GO.Core.Execution;
using E4GO.Core.Storage;
using E4GO.Services;
using E4GO.Views;
using Button = Wpf.Ui.Controls.Button;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;
using InfoBar = Wpf.Ui.Controls.InfoBar;
using InfoBarSeverity = Wpf.Ui.Controls.InfoBarSeverity;
using SymbolIcon = Wpf.Ui.Controls.SymbolIcon;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace E4GO;

public partial class MainWindow : Window
{
    private readonly SystemInfoService _systemInfo = new();
    private readonly ElevationService _elevation = new();
    private readonly IReadOnlyDictionary<string, IReadOnlyList<ActionDefinition>> _actions =
        ActionCatalog.Create();
    private readonly SettingsStore _settingsStore = new(AppPaths.SettingsFile);
    private readonly FileActionLog _log = new(AppPaths.LogFile);
    private readonly ActionExecutor _executor;
    private readonly AppSettings _settings;
    private readonly bool _isAdministrator;
    private readonly bool _isOtherAccount;

    private readonly List<Button> _actionButtons = new();
    private readonly List<RadioButton> _navButtons = new();
    private string _currentPage = "Dashboard";
    private CancellationTokenSource? _runCts;
    private bool _isBusy;
    private bool _closeWhenIdle;

    public MainWindow()
    {
        InitializeComponent();
        WindowStyling.FitToWorkArea(this);

        _isAdministrator = _elevation.IsAdministrator();
        _isOtherAccount = SignedInUser.IsOtherAccount(_isAdministrator);
        _settings = _settingsStore.Load();
        _log.Enabled = _settings.LoggingEnabled;
        _executor = new ActionExecutor(new ProcessCommandRunner(), _log, new DialogConfirmationPrompt(this),
            ActionCatalog.RestorePointAction);
        _log.Write($"Session started v{AppVersion} admin={(_isAdministrator ? 1 : 0)}");

        ApplySessionState();
        BuildNavigation();
        NavigateTo(_currentPage);
    }

    private static string AppVersion =>
        typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "unknown";

    /// <summary>What the safety checks need to know about this session. Read fresh so Settings changes apply at once.</summary>
    private SessionState Session => new(_isAdministrator, _settings.ReadOnlyMode, _isOtherAccount);

    /// <summary>Refreshes the header badges and buttons that depend on read-only mode and elevation.</summary>
    private void ApplySessionState()
    {
        VersionText.Text = $"Version {AppVersion}";
        ReadOnlyBadge.Visibility = _settings.ReadOnlyMode ? Visibility.Visible : Visibility.Collapsed;
        // A standard user sees "Restart as admin" instead, which says the same and keeps the title from being cut off.
        AdminBadge.Visibility = _isAdministrator ? Visibility.Visible : Visibility.Collapsed;
        ElevateButton.Visibility = _isAdministrator ? Visibility.Collapsed : Visibility.Visible;
    }

    private static readonly Dictionary<string, SymbolRegular> PageIcons = new()
    {
        ["Dashboard"] = SymbolRegular.Home24,
        ["System Information"] = SymbolRegular.Desktop24,
        ["Network Tools"] = SymbolRegular.Globe24,
        ["Updates & Packages"] = SymbolRegular.ArrowSync24,
        ["System Repair"] = SymbolRegular.Wrench24,
        ["Cleanup & Optimization"] = SymbolRegular.Broom24,
        ["Processes & Services"] = SymbolRegular.AppsList24,
        ["Disk & Storage"] = SymbolRegular.Storage24, // HardDrive24 is above U+FFFF and renders blank
        ["Security & Defender"] = SymbolRegular.ShieldCheckmark24,
        ["Intrusion Check"] = SymbolRegular.ShieldError24,
        ["Gaming & Crash Fix"] = SymbolRegular.Games24,
        ["Hardware Monitor"] = SymbolRegular.Pulse24,
        ["Settings"] = SymbolRegular.Settings24
    };

    private void BuildNavigation()
    {
        AddNavigationItem(NavigationPanel, "Dashboard");

        AddNavigationHeading("System");
        foreach (string page in new[]
        {
            "System Information", "Network Tools", "Updates & Packages",
            "System Repair", "Cleanup & Optimization", "Processes & Services",
            "Disk & Storage"
        })
            AddNavigationItem(NavigationPanel, page);

        AddNavigationHeading("Security and gaming");
        foreach (string page in new[]
        {
            "Security & Defender", "Intrusion Check", "Gaming & Crash Fix", "Hardware Monitor"
        })
            AddNavigationItem(NavigationPanel, page);

        // Pinned under the scrolling list, where Windows 11 apps keep Settings.
        AddNavigationItem(FooterNavigationPanel, "Settings");
    }

    private void AddNavigationHeading(string heading)
    {
        TextBlock label = Text(heading, 12, "MutedBrush", bold: true);
        label.Margin = new Thickness(12, 10, 8, 2);
        NavigationPanel.Children.Add(label);
    }

    private void AddNavigationItem(Panel panel, string page)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new SymbolIcon { Symbol = PageIcons[page], FontSize = 18, Margin = new Thickness(0, 0, 12, 0) });
        content.Children.Add(new TextBlock { Text = page, VerticalAlignment = VerticalAlignment.Center });

        var item = new RadioButton { Content = content, Tag = page, Style = (Style)FindResource("NavItemStyle") };
        AutomationProperties.SetName(item, page);
        item.Click += (_, _) => NavigateTo(page);
        _navButtons.Add(item);
        panel.Children.Add(item);
    }

    private void NavigateTo(string page)
    {
        // The viewer is shared by all pages: a new page must start at the top, but Refresh keeps the position.
        if (page != _currentPage) PageScroll.ScrollToTop();
        _currentPage = page;
        PageTitle.Text = page;
        _actionButtons.Clear();
        PageContent.Content = page switch
        {
            "Dashboard" => BuildDashboard(),
            "Settings" => BuildSettingsPage(),
            _ => BuildModulePage(page)
        };

        foreach (RadioButton item in _navButtons)
            item.IsChecked = Equals(item.Tag, page);

        StatusText.Text = _settings.ReadOnlyMode
            ? "Ready. Read-only mode is on."
            : "Ready. Actions that change your PC always ask first.";
        if (_isOtherAccount)
            StatusText.Text = "Running as a different account from the signed-in user: per-user changes are off, and previews show this account's folders.";
    }

    private UIElement BuildDashboard()
    {
        SystemSummary info = _systemInfo.GetSummary();
        var root = new StackPanel();

        var overview = new Grid();
        overview.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        overview.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 220 });

        Border computer = MakeCard(BuildDetails("This PC",
            ("Computer", info.ComputerName, "TextBrush"),
            ("Windows", info.OperatingSystem, "TextBrush"),
            ("Processor", info.Processor, "TextBrush"),
            ("Installed memory", info.InstalledMemory, "TextBrush"),
            ("Architecture", info.Architecture, "TextBrush")));
        computer.Margin = new Thickness(0, 0, 8, 8);
        overview.Children.Add(computer);

        Border session = MakeCard(BuildDetails("This session",
            ("Read-only mode", _settings.ReadOnlyMode ? "On" : "Off", _settings.ReadOnlyMode ? "HighlightBrush" : "TextBrush"),
            ("Administrator", _isAdministrator ? "Yes" : "No", _isAdministrator ? "HighlightBrush" : "TextBrush"),
            ("Action log", _settings.LoggingEnabled ? "On" : "Off", "TextBrush")));
        Grid.SetColumn(session, 1);
        overview.Children.Add(session);
        root.Children.Add(overview);

        TextBlock quickHeading = Text("Quick access", 14, bold: true);
        quickHeading.Margin = new Thickness(0, 12, 0, 8);
        root.Children.Add(quickHeading);

        var quick = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -8, 0) };
        quick.SizeChanged += (_, e) => quick.Columns = Math.Clamp((int)(e.NewSize.Width / 300), 2, 4);
        foreach (var (page, description) in new[]
        {
            ("System Information", "Windows edition, drivers, graphics and installed updates."),
            ("Network Tools", "Inspect adapters, test DNS and latency, change DNS."),
            ("Processes & Services", "See busy processes; manage startup entries and services."),
            ("Cleanup & Optimization", "Preview and clear temp files, caches and the Recycle Bin."),
            ("Updates & Packages", "Check updates and export or import your app list."),
            ("Gaming & Crash Fix", "GPU, DirectX, runtimes, shader caches and crash checks."),
            ("Hardware Monitor", "One-off CPU, memory, GPU, disk and temperature readings."),
            ("Disk & Storage", "Review drive space, volumes and available disk health data."),
            ("Security & Defender", "Check Defender, Windows Firewall and local administrators."),
            ("Intrusion Check", "Review common security indicators without changing settings.")
        })
            quick.Children.Add(BuildQuickTile(page, description));
        root.Children.Add(quick);

        root.Children.Add(new InfoBar
        {
            Title = "Safety",
            Message = "Checks only read Windows information. Anything that changes your PC is marked, asks for confirmation first, and is blocked while read-only mode is on. The app does not start with Windows or run in the background.",
            Severity = InfoBarSeverity.Informational,
            IsOpen = true,
            IsClosable = false,
            FontSize = 13,
            Margin = new Thickness(0, 4, 0, 0)
        });

        return root;
    }

    private static UIElement BuildDetails(string heading, params (string Label, string Value, string Brush)[] rows)
    {
        var panel = new StackPanel();
        panel.Children.Add(Text(heading, 14, bold: true));

        var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock label = Muted(rows[i].Label);
            label.Margin = new Thickness(0, 4, 16, 4);
            TextBlock value = Text(rows[i].Value, 13, rows[i].Brush);
            value.Margin = new Thickness(0, 3, 0, 3);
            Grid.SetRow(label, i);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);
            grid.Children.Add(label);
            grid.Children.Add(value);
        }

        panel.Children.Add(grid);
        return panel;
    }

    private UIElement BuildQuickTile(string page, string description)
    {
        var icon = new SymbolIcon { Symbol = PageIcons[page], FontSize = 22, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 12, 0) };
        icon.SetResourceReference(ForegroundProperty, "HighlightBrush");
        DockPanel.SetDock(icon, Dock.Left);

        var text = new StackPanel();
        text.Children.Add(Text(page, 13, bold: true));
        TextBlock detail = Muted(description);
        detail.Margin = new Thickness(0, 2, 0, 0);
        text.Children.Add(detail);

        var content = new DockPanel();
        content.Children.Add(icon);
        content.Children.Add(text);

        var tile = new Button
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 8, 8)
        };
        AutomationProperties.SetName(tile, page);
        tile.Click += (_, _) => NavigateTo(page);
        return tile;
    }

    private UIElement BuildModulePage(string page)
    {
        var root = new StackPanel();

        if (!_actions.TryGetValue(page, out IReadOnlyList<ActionDefinition>? actions) || actions is null)
        {
            var placeholder = new StackPanel();
            placeholder.Children.Add(Text("This module is planned from the original E4GO toolkit and is not enabled in this build.", 13, bold: true));
            TextBlock note = Muted("No system command is connected to this section yet. The next stages will add guided operations with previews, confirmations, backups where appropriate, and clear results.");
            note.Margin = new Thickness(0, 6, 0, 0);
            placeholder.Children.Add(note);
            root.Children.Add(MakeCard(placeholder));
            return root;
        }

        // Processes & Services changes things from its panels only, not from the fixed rows.
        bool canChangePc = page == "Processes & Services" || actions.Any(a => a.Risk != RiskLevel.ReadOnly);
        TextBlock intro = Muted(canChangePc
            ? "Anything that changes your PC asks for your confirmation first and is blocked in read-only mode. Checks only read Windows information."
            : "These checks only read Windows information. They do not modify settings, delete files, stop processes or install software.", 13);
        intro.Margin = new Thickness(0, 0, 0, 12);
        root.Children.Add(intro);

        TextBox output = CreateOutputBox("Choose an item above. Results will appear here.");

        TextBlock pageStatus = Muted(string.Empty);
        pageStatus.VerticalAlignment = VerticalAlignment.Center;
        SetPageStatus(pageStatus, "Ready");

        string lastActionTitle = string.Empty;
        Button saveResultButton = MakeButton("Save result", SymbolRegular.Save24);
        saveResultButton.Margin = new Thickness(12, 0, 0, 0);
        saveResultButton.IsEnabled = false;
        saveResultButton.Click += (_, _) =>
            SaveResultToFile(page, lastActionTitle, output, pageStatus);

        var rows = new StackPanel();
        foreach (ActionDefinition action in actions)
        {
            Button actionButton = MakeButton(action.Risk == RiskLevel.ReadOnly ? "Run check" : "Run…",
                appearance: action.Risk == RiskLevel.Changes ? ControlAppearance.Primary : ControlAppearance.Secondary);
            if (action.Risk == RiskLevel.Destructive) UseDangerStyle(actionButton);
            actionButton.MinWidth = 104;
            actionButton.Margin = new Thickness(16, 0, 0, 0);
            actionButton.IsEnabled = !_isBusy;
            AutomationProperties.SetName(actionButton, $"Run {action.Title}");
            _actionButtons.Add(actionButton);
            actionButton.Click += async (_, _) =>
            {
                lastActionTitle = action.Title;
                await RunActionAsync(action, output, pageStatus, saveResultButton);
            };

            var description = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            description.Children.Add(BuildActionTitle(action));
            TextBlock detail = Muted(action.Description);
            detail.Margin = new Thickness(0, 2, 0, 0);
            description.Children.Add(detail);

            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(16, 10, 16, 10) };
            DockPanel.SetDock(actionButton, Dock.Right);
            row.Children.Add(actionButton);
            row.Children.Add(description);

            if (rows.Children.Count > 0)
            {
                var divider = new Border { Height = 1 };
                divider.SetResourceReference(Border.BackgroundProperty, "BorderBrush");
                rows.Children.Add(divider);
            }

            rows.Children.Add(row);
        }

        root.Children.Add(MakeCard(rows, new Thickness(0)));

        // Features that need a choice (an adapter, a service, an app...) get an interactive panel; see MainWindow.Panels.cs.
        foreach (UIElement panel in BuildToolPanels(page, output, pageStatus, saveResultButton, title => lastActionTitle = title))
            root.Children.Add(panel);

        var resultToolbar = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(saveResultButton, Dock.Right);
        resultToolbar.Children.Add(saveResultButton);
        TextBlock resultHeading = Text("Results", 14, bold: true);
        resultHeading.VerticalAlignment = VerticalAlignment.Center;
        resultHeading.Margin = new Thickness(0, 0, 12, 0);
        resultToolbar.Children.Add(resultHeading);
        resultToolbar.Children.Add(pageStatus);
        root.Children.Add(resultToolbar);
        root.Children.Add(output);
        root.Children.Add(Muted("Saved reports may contain computer, network or process details. Review them before sharing.", 11));
        return root;
    }

    private UIElement BuildActionTitle(ActionDefinition action)
    {
        var line = new WrapPanel();
        line.Children.Add(Text(action.Title, 13, bold: true));

        if (action.Risk == RiskLevel.Destructive)
            line.Children.Add(MakeTag("Hard to undo", "SystemFillColorCriticalBrush"));
        else if (action.Risk != RiskLevel.ReadOnly)
            line.Children.Add(MakeTag("Changes PC", "HighlightBrush"));
        if (action.RequiresAdmin)
            line.Children.Add(MakeTag("Needs admin", "MutedBrush"));

        return line;
    }

    private static Border MakeTag(string text, string brush)
    {
        var tag = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 0, 6, 1),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Text(text, 11, brush)
        };
        tag.SetResourceReference(Border.BackgroundProperty, "ChipBrush");
        return tag;
    }

    private TextBox CreateOutputBox(string text)
    {
        var box = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top,
            MinHeight = 250,
            MaxHeight = 430,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            Padding = new Thickness(12),
            Margin = new Thickness(0, 8, 0, 8)
        };
        box.SetResourceReference(BackgroundProperty, "ConsoleBrush");
        box.SetResourceReference(ForegroundProperty, "TextBrush");
        box.SetResourceReference(BorderBrushProperty, "BorderBrush");
        return box;
    }

    /// <summary>
    /// The result box sits below the action list and panels, often off-screen. It takes its full height first,
    /// so lines that arrive later cannot grow it back out of view.
    /// </summary>
    private static void RevealOutput(TextBox output)
    {
        output.MinHeight = output.MaxHeight;
        output.UpdateLayout();
        output.BringIntoView();
    }

    /// <summary>
    /// Runs one action through the executor (read-only mode, administrator check, confirmation, logging).
    /// Output is shown live; the Cancel button in the header stops the process.
    /// </summary>
    /// <param name="capture">Receives every output line (also the data lines, see ScriptJson), so a panel can read a list the action printed.</param>
    /// <param name="quietOnSuccess">
    /// For loading lists: the output box and the Save button are left alone, and the raw output is only shown when the run did not
    /// complete cleanly. A change that was just run keeps its result on screen while the list behind it is refreshed.
    /// </param>
    private async Task<ExecutionResult?> RunActionAsync(
        ActionDefinition action,
        TextBox output,
        TextBlock pageStatus,
        Button saveResultButton,
        List<string>? capture = null,
        bool quietOnSuccess = false)
    {
        SetBusy(true);
        if (!quietOnSuccess) saveResultButton.IsEnabled = false;
        _runCts = new CancellationTokenSource();

        SetPageStatus(pageStatus, $"Running: {action.Title}…");
        StatusText.Text = $"Running {action.Title}…";
        if (!quietOnSuccess)
        {
            output.Clear();
            RevealOutput(output);
        }

        var held = new List<string>();

        // Created on the UI thread, so every report is delivered back on the UI thread, in order.
        var progress = new Progress<OutputLine>(line =>
        {
            capture?.Add(line.Text);
            // The data line carries a list for the app (see ScriptJson); it is not meant to be read.
            if (line.Text.StartsWith(ScriptJson.Marker, StringComparison.Ordinal)) return;
            if (quietOnSuccess)
            {
                held.Add(line.Text);
                return;
            }

            output.AppendText(line.Text + Environment.NewLine);
            output.ScrollToEnd();
        });

        ExecutionResult? result = null;
        try
        {
            result = await _executor.ExecuteAsync(action, Session, progress, _runCts.Token);
            // result.Duration starts after the user confirms, so reading the dialog is not counted as run time.
            string status = DescribeOutcome(result.Outcome, result.Duration);
            SetPageStatus(pageStatus, status, OutcomeBrush(result.Outcome));
            StatusText.Text = $"{status}: {action.Title}";
            if (quietOnSuccess && result.Outcome != ExecutionOutcome.Completed)
            {
                // Something went wrong while loading a list: show what the command said so the reason is visible.
                foreach (string text in held)
                    output.AppendText(text + Environment.NewLine);
                // With warnings the list still loads, so stay on it; scroll only when there is no list to look at.
                if (!Succeeded(result)) RevealOutput(output);
            }
            else if (action.Risk == RiskLevel.ReadOnly && !quietOnSuccess)
            {
                output.ScrollToHome();
            }
        }
        catch (Exception ex)
        {
            _log.Write($"ERROR: {action.Title}: {ex.GetType().Name}");
            output.AppendText($"The action could not be completed.{Environment.NewLine}{Environment.NewLine}{ex.Message}{Environment.NewLine}");
            SetPageStatus(pageStatus, "Action failed", "SystemFillColorCriticalBrush");
            StatusText.Text = $"Failed: {action.Title}";
            RevealOutput(output);
        }
        finally
        {
            _runCts.Dispose();
            _runCts = null;
            SetBusy(false);

            if (!quietOnSuccess)
            {
                saveResultButton.IsEnabled = result?.Outcome is
                    ExecutionOutcome.Completed or ExecutionOutcome.CompletedWithWarnings or ExecutionOutcome.Failed;
            }

            if (_closeWhenIdle)
                Close();
        }

        if (result?.Outcome == ExecutionOutcome.BlockedNeedsAdministrator && !_closeWhenIdle)
            RestartAsAdministrator($"\"{action.Title}\" needs administrator rights. Restart E4GO Toolkit as administrator now? " +
                                   "It closes and reopens, and results on screen will be lost.");

        return result;
    }

    private static string OutcomeBrush(ExecutionOutcome outcome) => outcome switch
    {
        ExecutionOutcome.Completed => "SystemFillColorSuccessBrush",
        ExecutionOutcome.Declined => "MutedBrush",
        ExecutionOutcome.CompletedWithWarnings or ExecutionOutcome.BlockedReadOnlyMode or
            ExecutionOutcome.BlockedNeedsAdministrator or ExecutionOutcome.BlockedOtherAccount or ExecutionOutcome.TimedOut or
            ExecutionOutcome.Cancelled => "SystemFillColorCautionBrush",
        _ => "SystemFillColorCriticalBrush"
    };

    private static string DescribeOutcome(ExecutionOutcome outcome, TimeSpan elapsed) => outcome switch
    {
        ExecutionOutcome.Completed => $"Completed in {elapsed.TotalSeconds:0.0}s",
        ExecutionOutcome.CompletedWithWarnings => $"Completed with warnings in {elapsed.TotalSeconds:0.0}s",
        ExecutionOutcome.Failed => "Failed (see the output)",
        ExecutionOutcome.Declined => "Cancelled, nothing was changed",
        ExecutionOutcome.BlockedReadOnlyMode => "Blocked by read-only mode",
        ExecutionOutcome.BlockedNeedsAdministrator => "Needs administrator rights",
        ExecutionOutcome.BlockedOtherAccount => "Blocked: running as a different account",
        ExecutionOutcome.TimedOut => "Stopped: time limit reached",
        ExecutionOutcome.Cancelled => "Stopped by you",
        _ => "Could not be started"
    };

    /// <summary>
    /// While an action runs, navigation and other actions are disabled so output always belongs to the page on screen.
    /// </summary>
    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        CancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        BusyIndicator.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.IsEnabled = !busy;
        ElevateButton.IsEnabled = !busy;

        foreach (RadioButton item in _navButtons)
            item.IsEnabled = !busy;
        foreach (Button button in _actionButtons)
            button.IsEnabled = !busy;
    }

    private void SaveResultToFile(string page, string actionTitle, TextBox output, TextBlock pageStatus)
    {
        if (string.IsNullOrWhiteSpace(output.Text) || string.IsNullOrWhiteSpace(actionTitle))
            return;

        string safePageName = MakeSafeFileName(page);
        var dialog = new SaveFileDialog
        {
            Title = "Save E4GO Toolkit diagnostic result",
            Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
            DefaultExt = ".txt",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"E4GO-{safePageName}-{DateTime.Now:yyyyMMdd-HHmmss}.txt"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var report = new StringBuilder();
            report.AppendLine("E4GO Toolkit — Diagnostic Result");
            report.AppendLine($"Section: {page}");
            report.AppendLine($"Check: {actionTitle}");
            report.AppendLine($"Computer: {Environment.MachineName}");
            report.AppendLine($"Created: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            report.AppendLine(new string('-', 72));
            report.AppendLine(output.Text);

            File.WriteAllText(dialog.FileName, report.ToString(), new UTF8Encoding(false));
            SetPageStatus(pageStatus, $"Saved: {Path.GetFileName(dialog.FileName)}", "SystemFillColorSuccessBrush");
            StatusText.Text = "Diagnostic result saved";
        }
        catch (Exception ex)
        {
            SetPageStatus(pageStatus, "Could not save the report.", "SystemFillColorCriticalBrush");
            StatusText.Text = "Save failed";
            AppDialog.Show(
                this,
                $"The report could not be saved.{Environment.NewLine}{Environment.NewLine}{ex.Message}",
                "Save diagnostic result",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static string MakeSafeFileName(string value)
    {
        char[] invalidChars = Path.GetInvalidFileNameChars();
        char[] safeChars = value.Select(character =>
            invalidChars.Contains(character) ? '-' : character).ToArray();
        return new string(safeChars).Replace(' ', '-');
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        NavigateTo(_currentPage);
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Stopping…";
        _runCts?.Cancel();
    }

    private void ElevateButton_Click(object sender, RoutedEventArgs e) =>
        RestartAsAdministrator("E4GO Toolkit will close and reopen with administrator rights. Results on screen will be lost.");

    private void RestartAsAdministrator(string question)
    {
        MessageBoxResult answer = AppDialog.Show(
            this,
            question,
            "Restart as administrator",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);

        if (answer != MessageBoxResult.OK)
            return;

        _log.Write("Restart as administrator");
        switch (_elevation.RestartAsAdministrator())
        {
            case ElevationRestartResult.Started:
                Application.Current.Shutdown();
                break;
            case ElevationRestartResult.Declined:
                StatusText.Text = "Administrator restart was cancelled";
                break;
            default:
                StatusText.Text = "Could not restart as administrator";
                break;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyling.ApplyTitleBarTheme(this);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_isBusy)
        {
            // Never leave a repair or scan running with nothing watching it: stop it first, then close.
            e.Cancel = true;
            MessageBoxResult answer = AppDialog.Show(
                this,
                "An action is still running. Stop it and close E4GO Toolkit?",
                "E4GO Toolkit",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (answer == MessageBoxResult.Yes)
            {
                // The action may have finished while the question was open; then nothing is left to close the window for us.
                if (_isBusy)
                {
                    _closeWhenIdle = true;
                    _runCts?.Cancel();
                }
                else
                {
                    Dispatcher.BeginInvoke(new Action(Close));
                }
            }

            return;
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _log.Write("Session ended");
        base.OnClosed(e);
    }
}
