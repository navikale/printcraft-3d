using System.Windows;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.ToolViews;

/// <summary>Talks to the user through themed dialogs.</summary>
sealed class WpfUserInteraction : IUserInteraction
{
    readonly Func<Window?> owner;
    public WpfUserInteraction(Func<Window?> owner) => this.owner = owner;

    public void Inform(string title, string text, bool isError = false) =>
        ThemedDialog.Show(owner(), text, title, MessageBoxButton.OK, isError ? MessageBoxImage.Error : MessageBoxImage.Information);

    public bool Confirm(string title, string text) =>
        ThemedDialog.Show(owner(), text, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public Answer Ask(string title, string text) => ThemedDialog.Show(owner(), text, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
    {
        MessageBoxResult.Yes => Answer.Yes,
        MessageBoxResult.No => Answer.No,
        _ => Answer.Cancel
    };

    public int Choose(string title, string text, IReadOnlyList<Choice> choices) => ThemedDialog.Choose(owner(), text, title, choices.Select(c => (c.Name, c.Description)).ToList());
}
