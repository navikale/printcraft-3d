namespace PrintCraft3D.Geometry;

/// <summary>What joints are called. All tools offer the same ones in the same order, and grey out those that do not go with a design.</summary>
public static class JointNames
{
    /// <summary>Titles of the settings, the same in all tools: what holds parts on top of each other, neighbors together, and a lid closed.</summary>
    public const string Stacked = "Joint - stacked", Sides = "Joint - sides", Lid = "Joint - lid";
    public const string None = "No", Rail = "Rail and slot, without loose parts", RailClick = "Latch, a rail that clicks", Keys = "Slots on both, with a loose key", Magnets = "Magnets in pockets",
        Screws = "Screws through both walls", Clips = "Clips over both walls";
    public const string Loose = "Loose, held by their weight", Snap = "Snap on, with hidden ridges", SpringArm = "Latches, spring arms", Lever = "Latches, levers on an axle", Pin = "Ears with a pin";
    /// <summary>Only between the pieces of a part that was cut.</summary>
    public const string Glue = "No joint, just cut";
}
