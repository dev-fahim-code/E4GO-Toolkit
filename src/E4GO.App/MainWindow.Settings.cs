using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using E4GO.Core;
using E4GO.Views;
using Button = Wpf.Ui.Controls.Button;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;
using ToggleSwitch = Wpf.Ui.Controls.ToggleSwitch;

namespace E4GO;

// Settings page, including the action log viewer.
public partial class MainWindow
{
    // Set while Settings is built, so whatever writes to the log from that page can update the view in place.
    private Action? _refreshActionLog;

    private UIElement BuildSettingsPage()
    {
        var root = new StackPanel();
        TextBlock intro = Muted("Saved automatically. These settings are shared with the batch toolkit, which reads the same settings.ini.", 13);
        intro.Margin = new Thickness(0, 0, 0, 12);
        root.Children.Add(intro);

        root.Children.Add(MakeSettingCard(
            "Read-only mode",
            "Blocks every action that changes your PC. Checks and diagnostics keep working.",
            _settings.ReadOnlyMode,
            isOn =>
            {
                _settings.ReadOnlyMode = isOn;
                _log.Write($"Read-only mode set to {(isOn ? "on" : "off")}");
                SaveSettings();
                ApplySessionState();
                _refreshActionLog?.Invoke();
            }));

        root.Children.Add(MakeSettingCard(
            "Log actions",
            "Records which actions you ran and how they ended in glowup.log. Results and output are never logged.",
            _settings.LoggingEnabled,
            isOn =>
            {
                _settings.LoggingEnabled = isOn;
                if (isOn) _log.Enabled = true;
                _log.Write($"Logging set to {(isOn ? "on" : "off")}");
                _log.Enabled = isOn;
                SaveSettings();
                _refreshActionLog?.Invoke();
            },
            BuildActionLogView()));

        Button openFolder = MakeButton("Open data folder", SymbolRegular.FolderOpen24);
        openFolder.Margin = new Thickness(0, 10, 0, 0);
        openFolder.Click += (_, _) => OpenDataFolder();

        var folderPanel = new StackPanel();
        folderPanel.Children.Add(Text("Data folder", 14, bold: true));
        folderPanel.Children.Add(Muted(AppPaths.DataDirectory));
        folderPanel.Children.Add(openFolder);
        root.Children.Add(MakeCard(folderPanel));
        root.Children.Add(BuildSettingsBackupCard());
        root.Children.Add(BuildUninstallCard());

        return root;
    }

    /// <summary>Recent log entries and the Clear button, shown under the "Log actions" switch.</summary>
    private UIElement BuildActionLogView()
    {
        TextBlock summary = Muted(string.Empty, 11);

        TextBox box = CreateOutputBox(string.Empty);
        // Shorter than a result box, so the settings below stay easy to reach.
        box.MinHeight = box.MaxHeight = 200;
        box.Loaded += (_, _) => box.ScrollToEnd();

        Button clear = MakeButton("Clear log", SymbolRegular.Delete24);

        void Refresh()
        {
            IReadOnlyList<string> entries = _log.ReadLast(200);
            summary.Text = $"The most recent {entries.Count} log entries, oldest first. {AppPaths.LogFile}";
            box.Text = entries.Count > 0
                ? string.Join(Environment.NewLine, entries)
                : _settings.LoggingEnabled
                    ? "No actions logged yet."
                    : "Logging is off, so actions are not being recorded. Turn it on above.";
            box.ScrollToEnd();
            clear.IsEnabled = entries.Count > 0;
        }

        clear.Click += (_, _) =>
        {
            MessageBoxResult answer = AppDialog.Show(
                this,
                "Delete the action log? This cannot be undone.",
                "Clear log",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);

            if (answer != MessageBoxResult.Yes)
                return;

            _log.Clear();
            _log.Write("Log cleared");
            Refresh();
        };

        Refresh();
        _refreshActionLog = Refresh;

        var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(summary);
        panel.Children.Add(box);
        panel.Children.Add(clear);
        return panel;
    }

    private Border MakeSettingCard(string title, string description, bool isOn, Action<bool> onChanged, UIElement? extra = null)
    {
        var toggle = new ToggleSwitch
        {
            IsChecked = isOn,
            OnContent = "On",
            OffContent = "Off",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 0, 0)
        };
        AutomationProperties.SetName(toggle, title);
        toggle.Click += (_, _) => onChanged(toggle.IsChecked == true);

        var labels = new StackPanel();
        labels.Children.Add(Text(title, 14, bold: true));
        labels.Children.Add(Muted(description));

        var header = new DockPanel();
        DockPanel.SetDock(toggle, Dock.Right);
        header.Children.Add(toggle);
        header.Children.Add(labels);

        var panel = new StackPanel();
        panel.Children.Add(header);
        if (extra is not null) panel.Children.Add(extra);
        return MakeCard(panel);
    }

    private void SaveSettings()
    {
        try
        {
            _settingsStore.Save(_settings);
            StatusText.Text = "Settings saved";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Could not save settings: {ex.Message}";
        }
    }

    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            Process.Start(new ProcessStartInfo { FileName = AppPaths.DataDirectory, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            StatusText.Text = $"Could not open the data folder: {ex.Message}";
        }
    }
}
