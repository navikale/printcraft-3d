namespace PrintCraft3D.Interaction;

public enum Answer { Yes, No, Cancel }

/// <summary>One of several ways to go on.</summary>
public sealed record Choice(string Name, string Description);

/// <summary>How features talk to the user. Each user interface provides its own.</summary>
public interface IUserInteraction
{
    void Inform(string title, string text, bool isError = false);
    bool Confirm(string title, string text);
    /// <summary>Asks a question that can also be abandoned.</summary>
    Answer Ask(string title, string text);
    /// <summary>Lets the user pick one of several ways to go on.</summary>
    /// <returns>The index of the choice, or -1 if the question was abandoned, which is all that user interfaces without such a dialog can do.</returns>
    int Choose(string title, string text, IReadOnlyList<Choice> choices) => -1;
}
