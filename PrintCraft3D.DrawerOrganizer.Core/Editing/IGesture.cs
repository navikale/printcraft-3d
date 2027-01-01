namespace PrintCraft3D.DrawerOrganizer.Editing;

/// <summary>A drag in progress. Distances and positions are in drawer coordinates, whatever the view.</summary>
public interface IGesture
{
    /// <summary>Ends the drag and keeps its result.</summary>
    /// <returns>A message about the outcome, if there is something to say.</returns>
    string? Complete();

    /// <summary>Ends the drag and puts everything back.</summary>
    void Cancel();
}
