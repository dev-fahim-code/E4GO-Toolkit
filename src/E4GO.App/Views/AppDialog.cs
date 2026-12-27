using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Button = Wpf.Ui.Controls.Button;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;
using SymbolIcon = Wpf.Ui.Controls.SymbolIcon;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace E4GO.Views;

/// <summary>
/// MessageBox in the app's theme, with the same buttons, answers and default. It blocks like MessageBox does, so callers
/// such as OnClosing keep working. Escape or closing the window gives the safe answer: Cancel, else No, else OK.
/// The crash handler keeps the Windows MessageBox, which still works if the app's own resources are the problem.
/// </summary>
public sealed class AppDialog : Window
{
    private MessageBoxResult _result;

    private AppDialog(string message, string title, MessageBoxButton buttons, MessageBoxImage image, MessageBoxResult defaultResult)
    {
        MessageBoxResult[] choices = buttons switch
        {
            MessageBoxButton.OKCancel => [MessageBoxResult.OK, MessageBoxResult.Cancel],
            MessageBoxButton.YesNo => [MessageBoxResult.Yes, MessageBoxResult.No],
            MessageBoxButton.YesNoCancel => [MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel],
            _ => [MessageBoxResult.OK]
        };
        MessageBoxResult escape = choices[^1];
        if (!choices.Contains(defaultResult)) defaultResult = choices[0];
        _result = escape;

        Title = title;
        Rect work = SystemParameters.WorkArea;
        Width = Math.Min(460, work.Width - WindowStyling.ScreenMargin);
        MaxHeight = work.Height - WindowStyling.ScreenMargin;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;
        SetResourceReference(BackgroundProperty, "BackgroundBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");

        (SymbolRegular symbol, string brush) = image switch
        {
            MessageBoxImage.Error => (SymbolRegular.ErrorCircle24, "SystemFillColorCriticalBrush"),
            MessageBoxImage.Warning => (SymbolRegular.Warning24, "SystemFillColorCautionBrush"),
            MessageBoxImage.Question => (SymbolRegular.QuestionCircle24, "HighlightBrush"),
            _ => (SymbolRegular.Info24, "HighlightBrush")
        };
        var icon = new SymbolIcon { Symbol = symbol, FontSize = 28, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0) };
        icon.SetResourceReference(ForegroundProperty, brush);
        DockPanel.SetDock(icon, Dock.Left);

        var body = new DockPanel();
        body.Children.Add(icon);
        // Long messages (file paths, error text) scroll instead of pushing the buttons off the screen.
        body.Children.Add(new ScrollViewer
        {
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }
        });

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        Button? initial = null;
        foreach (MessageBoxResult choice in choices)
        {
            var button = new Button
            {
                Content = choice.ToString(),
                MinWidth = 96,
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = choice == defaultResult,
                IsCancel = choice == escape,
                Appearance = choice == defaultResult ? ControlAppearance.Primary : ControlAppearance.Secondary
            };
            button.Click += (_, _) =>
            {
                _result = choice;
                Close();
            };
            if (choice == defaultResult) initial = button;
            row.Children.Add(button);
        }

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(body);
        panel.Children.Add(row);
        Content = panel;

        Loaded += (_, _) => initial?.Focus();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyling.ApplyTitleBarTheme(this);
    }

    public static MessageBoxResult Show(Window owner, string message, string title, MessageBoxButton buttons, MessageBoxImage image,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var dialog = new AppDialog(message, title, buttons, image, defaultResult) { Owner = owner };
        dialog.ShowDialog();
        return dialog._result;
    }
}
