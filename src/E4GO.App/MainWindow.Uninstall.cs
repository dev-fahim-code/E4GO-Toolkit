using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using E4GO.Core;
using E4GO.Core.Actions;
using E4GO.Core.Execution;
using E4GO.Core.Storage;
using E4GO.Views;
using Button = Wpf.Ui.Controls.Button;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace E4GO;

// Settings > Clean uninstall: optional backup, then removal of everything the app keeps on this PC.
public partial class MainWindow
{
    private UIElement BuildUninstallCard()
    {
        int fileCount = CleanUninstall.DataFiles(AppPaths.DataDirectory).Count;

        Button backup = MakeButton("Save backup…", SymbolRegular.Save24);
        backup.Margin = new Thickness(0, 0, 8, 0);
        backup.IsEnabled = fileCount > 0;
        backup.ToolTip = fileCount > 0 ? "Save your settings and action log as one .zip file" : "Nothing to back up yet";
        backup.Click += (_, _) => TrySaveBackup();

        Button uninstall = MakeButton("Uninstall and remove all data…", SymbolRegular.Delete24);
        UseDangerStyle(uninstall);
        uninstall.Click += (_, _) => UninstallEverything();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(backup);
        buttons.Children.Add(uninstall);

        var panel = new StackPanel();
        panel.Children.Add(Text("Clean uninstall", 14, bold: true));
        panel.Children.Add(Muted("Removes everything E4GO Toolkit keeps on this PC: the data folder above, this program file and its " +
                                 "temporary unpack folder. The app does not use the registry, startup entries or scheduled tasks, so " +
                                 "nothing else is left behind. Files you saved yourself, such as reports and backups, are never touched."));
        panel.Children.Add(buttons);
        return MakeCard(panel);
    }

    /// <summary>Asks where to save the backup, then writes it. False when cancelled or when saving failed.</summary>
    private bool TrySaveBackup()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save E4GO Toolkit backup",
            Filter = "Zip files (*.zip)|*.zip",
            DefaultExt = ".zip",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"E4GO-Toolkit-backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip"
        };

        if (dialog.ShowDialog(this) != true)
            return false;

        try
        {
            int saved = CleanUninstall.CreateBackup(AppPaths.DataDirectory, dialog.FileName);
            StatusText.Text = saved > 0
                ? $"Backup saved: {Path.GetFileName(dialog.FileName)}"
                : "Nothing to back up yet";
            return saved > 0;
        }
        catch (Exception ex)
        {
            StatusText.Text = "Backup failed";
            AppDialog.Show(
                this,
                $"The backup could not be saved.{Environment.NewLine}{Environment.NewLine}{ex.Message}",
                "Save backup",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
    }

    private void UninstallEverything()
    {
        if (_settings.ReadOnlyMode)
        {
            AppDialog.Show(
                this,
                "Read-only mode is on, so nothing can be removed. Turn it off above to uninstall.",
                "Clean uninstall",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        if (_isOtherAccount)
        {
            AppDialog.Show(
                this,
                "E4GO Toolkit is running as a different account from the one signed in to Windows, so this would remove that account's data. " +
                "Start E4GO normally and uninstall from there.",
                "Clean uninstall",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        // Offer the backup first. Cancelling the save dialog stops the uninstall: the user asked for a backup.
        if (CleanUninstall.DataFiles(AppPaths.DataDirectory).Count > 0)
        {
            MessageBoxResult backup = AppDialog.Show(
                this,
                "Save a backup of your settings and action log first?" + Environment.NewLine + Environment.NewLine +
                "It is saved as one .zip file wherever you choose. Nothing has been removed yet.",
                "Clean uninstall",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question,
                MessageBoxResult.Yes);

            if (backup == MessageBoxResult.Cancel || (backup == MessageBoxResult.Yes && !TrySaveBackup()))
                return;
        }

        string extractionBase = Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR")
                                ?? Path.Combine(Path.GetTempPath(), ".net");
        IReadOnlyList<string> leftovers = CleanUninstall.ProgramLeftovers(Environment.ProcessPath, extractionBase);

        var impact = new StringBuilder("This permanently deletes:");
        impact.AppendLine().AppendLine($"• Data folder: {AppPaths.DataDirectory} (settings and action log; the batch toolkit's settings.ini and log are kept here too)");
        if (leftovers.Count > 0)
        {
            impact.AppendLine($"• This program: {leftovers[0]}");
            impact.AppendLine($"• Temporary unpack folder: {leftovers[1]}");
        }
        else
        {
            impact.AppendLine("• Program files are left alone because the app was started with \"dotnet run\".");
        }

        impact.AppendLine().Append("E4GO Toolkit closes right after. Files you saved yourself are not touched.");

        // Presentation only: this definition feeds the existing confirmation dialog and is never run by the executor.
        var action = new ActionDefinition
        {
            Id = "settings.clean-uninstall",
            Page = "Settings",
            Title = "Clean uninstall",
            Description = "Remove everything E4GO Toolkit keeps on this PC.",
            Risk = RiskLevel.Destructive,
            Command = new CommandSpec(string.Empty, Array.Empty<string>()),
            Impact = impact.ToString()
        };

        var dialog = new ConfirmActionDialog(new ConfirmationRequest(action, ConfirmationMode.TypeYes)) { Owner = this };
        if (dialog.ShowDialog() != true || !ConfirmationRules.IsAccepted(ConfirmationMode.TypeYes, dialog.Answer))
            return;

        RunCleanUninstall(leftovers);
    }

    private void RunCleanUninstall(IReadOnlyList<string> leftovers)
    {
        // Nothing may write into the data folder again: no more log lines, and no "Session ended" from OnClosed.
        _log.Enabled = false;
        CleanUninstall.DeleteDataDirectory(AppPaths.DataDirectory);

        // The data folder is on the list too, so anything that could not be deleted just now is retried after exit.
        var paths = new List<string> { AppPaths.DataDirectory };
        paths.AddRange(leftovers);

        try
        {
            string script = CleanUninstall.BuildCleanupScript(Environment.ProcessId, paths);
            Process.Start(new ProcessStartInfo
            {
                FileName = ExecutableResolver.Resolve("powershell.exe", OperatingSystem.IsWindows(), Environment.SystemDirectory, File.Exists),
                Arguments = "-NoLogo -NoProfile -NonInteractive -EncodedCommand " +
                            Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                UseShellExecute = false,
                CreateNoWindow = true
            })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            AppDialog.Show(
                this,
                "The data folder was removed, but E4GO Toolkit could not start the step that deletes its own files. " +
                "Delete these yourself after closing it:" + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, leftovers) + Environment.NewLine + Environment.NewLine + ex.Message,
                "Clean uninstall",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        Application.Current.Shutdown();
    }
}
