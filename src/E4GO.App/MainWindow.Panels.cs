using System.Windows;
using System.Windows.Controls;
using E4GO.Core.Actions;
using E4GO.Core.Network;
using E4GO.Core.WindowsManagement;
using Button = Wpf.Ui.Controls.Button;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;

namespace E4GO;

// Interactive panels for features that need a choice (an adapter, a service, an app...). This file holds only controls and wiring:
// every rule (validation, safety checks, the commands) lives in E4GO.Core, and every change still goes through RunActionAsync,
// so the read-only gate, administrator check, confirmation dialog, progress, Cancel and the log apply exactly as for any other action.
public partial class MainWindow
{
    /// <summary>What a panel needs from the page it sits on.</summary>
    private sealed record PanelContext(TextBox Output, TextBlock PageStatus, Button SaveResultButton, Action<string> NoteTitle);

    private IEnumerable<UIElement> BuildToolPanels(string page, TextBox output, TextBlock pageStatus, Button saveResultButton, Action<string> noteTitle)
    {
        var context = new PanelContext(output, pageStatus, saveResultButton, noteTitle);
        var panels = new List<UIElement>();

        if (page == DnsActions.Page) panels.Add(BuildDnsPanel(context));
        if (page == StartupActions.Page)
        {
            panels.Add(BuildStartupPanel(context));
            panels.Add(BuildServicesPanel(context));
        }

        if (page == WingetActions.Page) panels.Add(BuildAppUpdatesPanel(context));
        return panels;
    }

    /// <summary>Runs an action built from the person's choice. A refused request is explained in the output box and nothing runs.</summary>
    private async Task<ExecutionResult?> RunRequestAsync(PanelContext context, ActionRequest request, List<string>? capture = null, bool quietOnSuccess = false)
    {
        if (!request.IsValid)
        {
            context.Output.Text = "Not started. " + request.Error;
            SetPageStatus(context.PageStatus, "Not started", "SystemFillColorCautionBrush");
            RevealOutput(context.Output);
            return null;
        }

        ActionDefinition action = request.Action!;
        if (!quietOnSuccess) context.NoteTitle(action.Title);
        return await RunActionAsync(action, context.Output, context.PageStatus, context.SaveResultButton, capture, quietOnSuccess);
    }

    /// <summary>True when a list-loading run produced output that is worth parsing.</summary>
    private static bool Succeeded(ExecutionResult? result) =>
        result?.Outcome is ExecutionOutcome.Completed or ExecutionOutcome.CompletedWithWarnings;

    /// <summary>
    /// A change ran (successfully or not, so the list may have moved on): refresh the list behind it without letting the refresh
    /// overwrite the status of the change.
    /// </summary>
    private async Task ReloadKeepingStatusAsync(PanelContext context, Func<Task> reload)
    {
        if (_closeWhenIdle) return; // the window is closing: do not start another command behind it

        string status = context.PageStatus.Text;
        string brush = context.PageStatus.Tag as string ?? "MutedBrush";
        await reload();
        SetPageStatus(context.PageStatus, status, brush);
    }

    private Border PanelCard(string heading, string description, params UIElement[] content)
    {
        var stack = new StackPanel();
        stack.Children.Add(Text(heading, 14, bold: true));
        TextBlock detail = Muted(description);
        detail.Margin = new Thickness(0, 2, 0, 10);
        stack.Children.Add(detail);
        foreach (UIElement item in content)
            stack.Children.Add(item);

        Border card = MakeCard(stack);
        card.Margin = new Thickness(0, 0, 0, 8);
        return card;
    }

    /// <summary>A button that is disabled while an action runs, like the buttons of the fixed action rows.</summary>
    private Button PanelButton(string text, Func<Task> onClick, ControlAppearance appearance = ControlAppearance.Secondary)
    {
        Button button = MakeButton(text, appearance: appearance);
        button.MinWidth = 96;
        button.Margin = new Thickness(0, 0, 8, 6);
        button.IsEnabled = !_isBusy;
        _actionButtons.Add(button);
        button.Click += async (_, _) => await onClick();
        return button;
    }

    private static WrapPanel PanelRow(params UIElement[] items)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (UIElement item in items)
            row.Children.Add(item);
        return row;
    }

    private ListBox PanelList(double height)
    {
        var list = new ListBox
        {
            Style = (Style)FindResource("PanelListStyle"),
            Height = height,
            Margin = new Thickness(0, 4, 0, 8),
            BorderThickness = new Thickness(1)
        };
        list.SetResourceReference(BackgroundProperty, "ConsoleBrush");
        list.SetResourceReference(ForegroundProperty, "TextBrush");
        list.SetResourceReference(BorderBrushProperty, "BorderBrush");
        return list;
    }

    private static TextBox PanelInput(double width) => new() { Width = width, Margin = new Thickness(0, 0, 10, 6) };

    private static TextBlock PanelNote(string text)
    {
        TextBlock note = Muted(text);
        note.Margin = new Thickness(0, 2, 0, 4);
        return note;
    }

    private static TextBlock PanelLabel(string text) => new()
    {
        Text = text,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 8, 6)
    };
}
