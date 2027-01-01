using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Builds the printable mesh of one kind of bin. Add an implementation to support a new shape.</summary>
public interface IBinMesher
{
    bool CanBuild(Bin bin);
    TriangleMesh Build(Bin bin, OrganizerProject project);
}

/// <summary>Builds any bin with the first mesher that supports it.</summary>
public sealed class BinMeshes
{
    readonly IReadOnlyList<IBinMesher> meshers;
    public BinMeshes(ITextOutlines text, IRegionOperations regions, params IBinMesher[] meshers) => (Labels, Inserts, Lids, this.meshers) = (new(text), new(text), new(text, regions), meshers);

    public LabelShelves Labels { get; }
    public BinInserts Inserts { get; }
    public BinLids Lids { get; }

    /// <param name="withLetters">False to leave out raised letters, which views show in another color.</param>
    public TriangleMesh Build(Bin bin, OrganizerProject project, bool withLetters = true)
    {
        var mesh = meshers.First(m => m.CanBuild(bin)).Build(bin, project);
        if (mesh.Faces.Count > 0) mesh = BinJoints.Apply(mesh, bin, project);
        if (mesh.Faces.Count > 0) BinLids.AddHinge(mesh, bin, project);
        if (mesh.Faces.Count > 0 && BinLids.FlipOf(bin, project) is { } flip) mesh = flip.Prepared(mesh);
        if (mesh.Faces.Count > 0) BinHooks.Of(bin, project)?.AddTo(mesh);
        if (mesh.Faces.Count > 0) Labels.AddTo(mesh, bin, project, withLetters);
        return mesh;
    }
}
