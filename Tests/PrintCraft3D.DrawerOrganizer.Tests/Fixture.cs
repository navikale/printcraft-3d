using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Infrastructure;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.DrawerOrganizer.Tests;

/// <summary>A running drawer organizer without a window.</summary>
sealed class Fixture : IUserInteraction, IUnitPreferences, IRecentProject, IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "printcraft-3d-tests", Guid.NewGuid().ToString("N"));

    public Fixture()
    {
        Module = new(new(this, new WpfRegionOperations(), new BlockText(), this, this, folder));
        Session = Module.Session;
    }

    public DrawerOrganizerModule Module { get; }
    public DrawerSession Session { get; }
    public OrganizerProject Project => Session.Active.Project;
    public Bin Bin => Session.Active.SelectedBin!;
    public Answer NextAnswer { get; set; } = Answer.No;

    public void AssertValid()
    {
        if (!LayoutRules.IsValid(Project))
        {
            string Describe(Bin b) => $"{b.Name} {b.Area} {b.Shape?.Name}";
            var outside = Project.Bins.Where(b => !Footprints.IsInBounds(Project, b, b.X, b.Y, LayoutRules.SpacingTolerance)).Select(Describe);
            var close = Project.Bins.Where(b => Footprints.Conflicts(Project, b, b.X, b.Y, Footprints.ObstaclesFor(Project, b))).Select(Describe);
            Assert.Fail($"The layout breaks a rule. Out of bounds: {string.Join(", ", outside)}. Too close: {string.Join(", ", close)}.");
        }
        foreach (var bin in Project.Bins.Where(b => b.FollowsDrawer))
            Assert.True(PrintCraft3D.Geometry.Outlines.IsInside(PrintCraft3D.DrawerOrganizer.Geometry.BinOutlines.OuterOutline(bin, Project), DrawerArea.Of(Project).Usable, .01), $"{bin.Name} reaches over the drawer's outline.");
        foreach (var bin in Project.Bins) MeshCheck.AssertPrintable(Module.Meshes.Build(bin, Project), $"{bin.Name} {bin.Shape?.Name}");
    }

    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }

    public Answer Ask(string title, string question) => NextAnswer;
    public bool Confirm(string title, string question) => true;
    public void Inform(string title, string message, bool isError = false) { }
    public UnitSystem CurrentUnit => UnitSystem.Millimeters;
    public event Action<UnitSystem>? UnitSystemChanged { add { } remove { } }
    public void SetUnitSystem(UnitSystem unit) { }
    public string LastProjectPath => "";
    public void SetLastProjectPath(string path) { }
}

/// <summary>Plain blocks for letters. An "o" has a hole.</summary>
sealed class BlockText : ITextOutlines
{
    public IReadOnlyList<Outline> Outline(string text) => text.SelectMany((c, i) => c == 'o'
        ? new[] { Outlines.Rectangle(new(i * 8, 0, 6, 7)), Outlines.Rectangle(new(i * 8 + 2, 2, 2, 3)) } : new[] { Outlines.Rectangle(new(i * 8, 0, 6, 7)) }).ToList();
}

static class MeshCheck
{
    /// <summary>Every solid must be closed, and its surface must face outwards.</summary>
    /// <returns>The volume of the first solid, which is the bin without its partitions.</returns>
    public static double AssertPrintable(TriangleMesh mesh, string name)
    {
        Assert.True(mesh.Faces.Count > 0, $"{name}: the mesh is empty.");
        double total = 0;
        var starts = mesh.SolidStarts.Prepend(0).Append(mesh.Vertices.Count).ToList();
        for (int s = 0; s + 1 < starts.Count; s++)
        {
            var edges = new Dictionary<((long, long, long), (long, long, long)), int>();
            double volume = 0;
            foreach (var f in mesh.Faces.Where(f => f.A >= starts[s] && f.A < starts[s + 1]))
            {
                var (a, b, c) = (mesh.Vertices[f.A], mesh.Vertices[f.B], mesh.Vertices[f.C]);
                var n = V3.Cross(b, c);
                volume += (a.X * n.X + a.Y * n.Y + a.Z * n.Z) / 6;
                foreach (var (p, q) in new[] { (a, b), (b, c), (c, a) })
                {
                    if (Key(p) == Key(q)) continue;
                    edges[(Key(p), Key(q))] = edges.GetValueOrDefault((Key(p), Key(q))) + 1;
                    edges[(Key(q), Key(p))] = edges.GetValueOrDefault((Key(q), Key(p))) - 1;
                }
            }
            int open = edges.Values.Count(v => v != 0);
            Assert.True(open == 0, $"{name}: solid {s} has {open} open edges.");
            Assert.True(volume > 0, $"{name}: solid {s} has volume {volume}.");
            if (s == 0) total = volume;
        }
        return total;
        static (long, long, long) Key(V3 v) => ((long)Math.Round(v.X * 1e5), (long)Math.Round(v.Y * 1e5), (long)Math.Round(v.Z * 1e5));
    }
}
