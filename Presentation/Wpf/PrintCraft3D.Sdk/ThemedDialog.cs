using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PrintCraft3D;

/// <summary>Message box that follows the PrintCraft-3D theme. Mirrors the MessageBox.Show signature.</summary>
public static class ThemedDialog
{
    public static MessageBoxResult Show(Window? owner, string text, string title, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None)
    {
        // What closing the dialog without choosing means, as in MessageBox.
        var result = buttons switch { MessageBoxButton.OK => MessageBoxResult.OK, MessageBoxButton.YesNo => MessageBoxResult.No, _ => MessageBoxResult.Cancel };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var dialog = Frame(owner, text, title, row, image == MessageBoxImage.Error);
        void Add(string label, MessageBoxResult value, bool primary = false, bool cancel = false)
        {
            var button = new Button { Content = label, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0), IsDefault = primary, IsCancel = cancel };
            if (primary) button.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
            button.Click += (_, _) => { result = value; dialog.Close(); };
            row.Children.Add(button);
        }
        if (buttons is MessageBoxButton.YesNoCancel or MessageBoxButton.OKCancel) Add("Cancel", MessageBoxResult.Cancel, cancel: true);
        if (buttons is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel) { Add("No", MessageBoxResult.No, cancel: buttons == MessageBoxButton.YesNo); Add("Yes", MessageBoxResult.Yes, primary: true); }
        else Add("OK", MessageBoxResult.OK, primary: true, cancel: buttons == MessageBoxButton.OK);
        Run(dialog);
        return result;
    }

    /// <summary>Lets the user pick one of several ways to go on, each with a line that explains it.</summary>
    /// <returns>The index of the choice, or -1 if the dialog was cancelled.</returns>
    public static int Choose(Window? owner, string text, string title, IReadOnlyList<(string Name, string Description)> choices)
    {
        int result = -1;
        var list = new StackPanel();
        var dialog = Frame(owner, text, title, list, isError: false);
        for (int i = 0; i < choices.Count; i++)
        {
            int index = i;
            var content = new StackPanel { Width = 372 };
            content.Children.Add(new TextBlock { Text = choices[i].Name, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            content.Children.Add(new TextBlock { Text = choices[i].Description, TextWrapping = TextWrapping.Wrap, Opacity = .8, Margin = new Thickness(0, 3, 0, 0) });
            var button = new Button { Content = content, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 8) };
            System.Windows.Automation.AutomationProperties.SetName(button, choices[i].Name);
            System.Windows.Automation.AutomationProperties.SetHelpText(button, choices[i].Description);
            button.Click += (_, _) => { result = index; dialog.Close(); };
            list.Children.Add(button);
        }
        var cancel = new Button { Content = "Cancel", MinWidth = 84, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0), IsCancel = true };
        cancel.Click += (_, _) => dialog.Close();
        list.Children.Add(cancel);
        Run(dialog);
        return result;
    }

    /// <summary>A question can come up in the middle of work that shows a waiting pointer.</summary>
    static void Run(Window dialog)
    {
        var pointer = Mouse.OverrideCursor;
        Mouse.OverrideCursor = null;
        try { dialog.ShowDialog(); }
        finally { Mouse.OverrideCursor = pointer; }
    }

    static Window Frame(Window? owner, string text, string title, UIElement below, bool isError)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 18), LineHeight = 19 });
        content.Children.Add(below);
        return Frame(owner, title, content, isError);
    }

    /// <summary>An empty dialog with a title, for windows of the app itself.</summary>
    internal static Window Frame(Window? owner, string title, UIElement content, bool isError = false)
    {
        var dialog = new Window
        {
            Title = title, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = owner is null, SizeToContent = SizeToContent.WidthAndHeight, Owner = owner,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner
        };
        dialog.SetResourceReference(FrameworkElement.StyleProperty, "WindowText");
        var heading = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        if (isError) heading.SetResourceReference(TextBlock.ForegroundProperty, "DangerText");
        var stack = new StackPanel { Width = 400 };
        stack.Children.Add(heading); stack.Children.Add(content);
        var card = new Border
        {
            Child = stack, Padding = new Thickness(20), Margin = new Thickness(24), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = .5 }
        };
        card.SetResourceReference(Border.BackgroundProperty, "PopupSurface");
        card.SetResourceReference(Border.BorderBrushProperty, "StrongEdge");
        card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) dialog.DragMove(); };
        dialog.Content = card;
        return dialog;
    }
}