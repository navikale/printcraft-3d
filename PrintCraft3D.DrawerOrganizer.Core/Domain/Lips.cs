namespace PrintCraft3D.DrawerOrganizer.Domain;

// Numeric values 1/2 preserve the old Outside/RoundedRim meanings when loaded.
// Legacy None (0) and InwardLedge (3) are migrated when a project is opened.
public enum LipContour { Outside = 1, Inside = 2, LegacyInside = 3 }

[Flags]
public enum LipWalls { None = 0, Front = 1, Back = 2, Left = 4, Right = 8, All = Front | Back | Left | Right }
