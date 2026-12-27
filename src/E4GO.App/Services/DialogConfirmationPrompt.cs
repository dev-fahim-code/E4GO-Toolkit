using System.Windows;
using E4GO.Core.Actions;
using E4GO.Views;

namespace E4GO.Services;

/// <summary>Shows the confirmation dialog for <see cref="ActionExecutor"/>. Always opens on the UI thread.</summary>
public sealed class DialogConfirmationPrompt : IConfirmationPrompt
{
    private readonly Window _owner;

    public DialogConfirmationPrompt(Window owner) => _owner = owner;

    public Task<string?> AskAsync(ConfirmationRequest request, CancellationToken cancellationToken)
    {
        // The executor may continue on a thread-pool thread, so hop to the UI thread before touching WPF.
        return _owner.Dispatcher.InvokeAsync<string?>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dialog = new ConfirmActionDialog(request) { Owner = _owner };
            // Cancelling the run while the question is open closes it, which answers "nothing".
            using CancellationTokenRegistration registration = cancellationToken.Register(
                () => dialog.Dispatcher.BeginInvoke(new Action(dialog.Close)));
            return dialog.ShowDialog() == true ? dialog.Answer : null;
        }).Task;
    }
}
