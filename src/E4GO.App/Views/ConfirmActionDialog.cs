using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using E4GO.Core.Actions;
using Button = Wpf.Ui.Controls.Button;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;

namespace E4GO.Views;

/// <summary>
/// Asks the user to confirm an action that changes the PC. Cancel is the default button, so pressing Enter
/// never runs anything. Destructive actions also require typing YES. An optional step (a restore point) also gets a
/// Skip button, so that Cancel can mean "stop everything". Built in code to match the rest of the UI.
/// </summary>
public sealed class ConfirmActionDialog : Window
{
    private readonly TextBox? _answerBox;

    public ConfirmActionDialog(ConfirmationRequest request)
    {
        ActionDefinition action = request.Action;

        Title = "Confirm";
        Rect work = SystemParameters.WorkArea;
        Width = Math.Min(520, work.Width - WindowStyling.ScreenMargin);
        MaxHeight = Math.Min(640, work.Height - WindowStyling.ScreenMargin);
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;
        Background = Resource("BackgroundBrush");
        Foreground = Resource("TextBrush");

        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock
        {
            Text = action.Title,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap
        });
        if (!string.IsNullOrWhiteSpace(request.Context))
        {
            panel.Children.Add(new TextBlock
            {
                Text = request.Context,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            });
        }

        panel.Children.Add(new TextBlock
        {
            Text = action.Impact ?? string.Empty,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0)
        });

        if (action.Risk == RiskLevel.Destructive)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "This is hard to undo.",
                FontWeight = FontWeights.SemiBold,
                Foreground = Resource("SystemFillColorCriticalBrush"),
                Margin = new Thickness(0, 10, 0, 0)
            });
        }

        var runButton = new Button
        {
            Content = request.CanSkip ? "Create it" : "Run",
            MinWidth = 96,
            Margin = new Thickness(0, 0, 8, 0),
            Appearance = ControlAppearance.Primary
        };
        if (action.Risk == RiskLevel.Destructive)
        {
            runButton.Appearance = ControlAppearance.Secondary;
            runButton.Style = (Style)Application.Current.FindResource("DangerButtonStyle");
        }

        var cancelButton = new Button
        {
            Content = "Cancel",
            MinWidth = 96,
            IsDefault = true,
            IsCancel = true
        };

        if (request.Mode == ConfirmationMode.TypeYes)
        {
            panel.Children.Add(new TextBlock { Text = "Type YES to continue:", Margin = new Thickness(0, 16, 0, 6) });
            var box = new TextBox();
            box.TextChanged += (_, _) =>
                runButton.IsEnabled = ConfirmationRules.IsAccepted(ConfirmationMode.TypeYes, box.Text);
            // Enter would press the default button, which is Cancel, and close the dialog right after the user typed YES.
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) e.Handled = true;
            };
            runButton.IsEnabled = false;
            panel.Children.Add(box);
            _answerBox = box;
        }

        runButton.Click += (_, _) =>
        {
            Answer = _answerBox is null ? "yes" : _answerBox.Text;
            DialogResult = true;
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };
        buttons.Children.Add(runButton);
        if (request.CanSkip)
        {
            var skipButton = new Button
            {
                Content = "Skip",
                MinWidth = 96,
                Margin = new Thickness(0, 0, 8, 0)
            };
            skipButton.Click += (_, _) =>
            {
                Answer = "no";
                DialogResult = true;
            };
            buttons.Children.Add(skipButton);
        }

        buttons.Children.Add(cancelButton);

        // The buttons sit outside the scroller, so a long list (for example many app updates) can never push them off the dialog.
        panel.Margin = new Thickness(22, 22, 22, 0);
        buttons.Margin = new Thickness(22, 20, 22, 22);
        var layout = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        layout.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel });
        Content = layout;

        Loaded += (_, _) =>
        {
            if (_answerBox is not null) _answerBox.Focus();
            else cancelButton.Focus();
        };
    }

    /// <summary>What the user answered. Null when they cancelled or closed the window.</summary>
    public string? Answer { get; private set; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyling.ApplyTitleBarTheme(this);
    }

    private static Brush Resource(string key) => (Brush)Application.Current.FindResource(key);
}
