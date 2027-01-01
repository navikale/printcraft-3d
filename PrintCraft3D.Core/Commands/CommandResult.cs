namespace PrintCraft3D.Commands;

public enum CommandOutcome
{
    /// <summary>The command ran.</summary>
    Applied,
    /// <summary>The input was refused and the previous values were kept. Views should show the stored values again.</summary>
    Rejected,
    /// <summary>Nothing happened, so there is nothing to undo.</summary>
    Cancelled
}

/// <summary>A message the user must see once the views show the new state.</summary>
public sealed record Alert(string Title, string Text);

/// <summary>What a command did, in terms any user interface can present.</summary>
public sealed record CommandResult(CommandOutcome Outcome, string? Message = null, Alert? Alert = null)
{
    public static readonly CommandResult Done = new(CommandOutcome.Applied);
    public static CommandResult Applied(string message) => new(CommandOutcome.Applied, message);
    public static CommandResult Rejected(string message) => new(CommandOutcome.Rejected, message);
    public static CommandResult Cancelled(string? message = null, Alert? alert = null) => new(CommandOutcome.Cancelled, message, alert);

    /// <summary>The result of two commands run as one step: the later message wins, and so does the least successful outcome.</summary>
    public CommandResult Then(CommandResult next) =>
        new(next.Outcome > Outcome ? next.Outcome : Outcome, next.Message ?? Message, next.Alert ?? Alert);
}
