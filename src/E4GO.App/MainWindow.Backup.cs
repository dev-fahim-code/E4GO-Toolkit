using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using E4GO.Core;
using E4GO.Core.Storage;
using E4GO.Views;
using Button = Wpf.Ui.Controls.Button;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace E4GO;

// Settings > Settings backup: save settings.ini to a zip file and bring it back.
public partial class MainWindow
{
    private UIElement BuildSettingsBackupCard()
    {
        Button backup = MakeButton("Back up settings…", SymbolRegular.Save24);
        backup.Margin = new Thickness(0, 0, 8, 0);
        backup.Click += (_, _) => BackUpSettings();

        Button restore = MakeButton("Restore settings…");
        restore.Click += (_, _) => RestoreSettings();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(backup);
        buttons.Children.Add(restore);

        var panel = new StackPanel();
        panel.Children.Add(Text("Settings backup", 14, bold: true));
        panel.Children.Add(Muted("Saves your settings as a .zip file, or brings them back. Backups made by Clean uninstall work too."));
        panel.Children.Add(buttons);
        return MakeCard(panel);
    }

    private void BackUpSettings()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Back up E4GO Toolkit settings",
            Filter = "Zip files (*.zip)|*.zip",
            DefaultExt = ".zip",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"E4GO-Toolkit-settings-{DateTime.Now:yyyyMMdd-HHmmss}.zip"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            _settingsStore.Save(_settings); // someone who never changed a setting has no file yet
            SettingsBackup.Create(AppPaths.SettingsFile, dialog.FileName);
            _log.Write("Settings backed up");
            _refreshActionLog?.Invoke();
            StatusText.Text = $"Settings backed up: {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            ShowSettingsBackupError("The settings could not be backed up.", ex);
        }
    }

    private void RestoreSettings()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Restore E4GO Toolkit settings",
            Filter = "Zip files (*.zip)|*.zip",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) != true)
            return;

        MessageBoxResult answer = AppDialog.Show(
            this,
            "Replace your current settings with the ones in this backup? Read-only mode and logging may change." +
            Environment.NewLine + Environment.NewLine +
            "A copy of the current settings is kept as settings.ini.before-restore in the data folder.",
            "Restore settings",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (answer != MessageBoxResult.Yes)
            return;

        try
        {
            SettingsBackup.Restore(dialog.FileName, AppPaths.SettingsFile);
        }
        // InvalidDataException is not an IOException, so it is listed on its own.
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            ShowSettingsBackupError("Nothing was restored.", ex);
            return;
        }

        AppSettings restored = _settingsStore.Load();
        _settings.ReadOnlyMode = restored.ReadOnlyMode;
        _settings.LoggingEnabled = restored.LoggingEnabled;
        _log.Enabled = restored.LoggingEnabled;
        _log.Write("Settings restored from backup");
        ApplySessionState();
        NavigateTo(_currentPage);
        StatusText.Text = "Settings restored";
    }

    private void ShowSettingsBackupError(string summary, Exception ex)
    {
        StatusText.Text = summary;
        AppDialog.Show(
            this,
            $"{summary}{Environment.NewLine}{Environment.NewLine}{ex.Message}",
            "Settings backup",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
