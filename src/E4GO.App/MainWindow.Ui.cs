using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using Border = System.Windows.Controls.Border;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace E4GO;

// Building blocks shared by every page. Colours are set as resource references so they follow the light/dark switch.
public partial class MainWindow
{
    private static TextBlock Text(string text, double size = 13, string brush = "TextBrush", bool bold = false)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    private static TextBlock Muted(string text, double size = 12) => Text(text, size, "MutedBrush");

    private static Border MakeCard(UIElement content, Thickness? padding = null)
    {
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = padding ?? new Thickness(16),
            Margin = new Thickness(0, 0, 0, 8),
            Child = content
        };
        card.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return card;
    }

    private static Button MakeButton(string text, SymbolRegular? icon = null, ControlAppearance appearance = ControlAppearance.Secondary)
    {
        var button = new Button { Content = text, Appearance = appearance };
        if (icon is { } symbol) button.Icon = new SymbolIcon { Symbol = symbol };
        return button;
    }

    private void UseDangerStyle(Button button) => button.Style = (Style)FindResource("DangerButtonStyle");

    /// <summary>The line above a result box. The brush key is kept in Tag so a list reload can put the colour back.</summary>
    private static void SetPageStatus(TextBlock status, string text, string brush = "MutedBrush")
    {
        status.Text = text;
        status.Tag = brush;
        status.SetResourceReference(TextBlock.ForegroundProperty, brush);
    }
}
