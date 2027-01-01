using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Builds the loose blocks with holes, slots and compartments that go into bins of any outline.</summary>
public sealed class BinInserts
{
    const double Play = .3;
    readonly ITextOutlines text;
    public BinInserts(ITextOutlines text) => this.text = text;

    /// <summary>The outline of a loose block in a bin. It has fewer than three points if there is no room.</summary>
    public static Outline OutlineOf(Bin b, OrganizerProject p)
    {
        // It has to pass the lip.
        var rings = BinOutlines.Rings(b, p);
        var inner = b.Lip == LipContour.Inside && rings.InnerTop.Count >= 3 ? rings.InnerTop : rings.Inner;
        // Joints with neighbors make the walls thicker.
        return Outlines.Offset(inner, Play + BinJoints.Thicker(b, p));
    }

    /// <summary>The block in its place. Null for none.</summary>
    /// <param name="notes">Gets what does not fit.</param>
    public InsertMesh? Build(Bin b, OrganizerProject p, List<string>? notes = null)
    {
        notes ??= new();
        if (b.Insert is not { IsUsed: true } design) return null;
        if (b.Partitions.Count > 0 || LabelShelves.Find(b, p) is not null)
        {
            notes.Add("There is no insert, because partitions or the shelf of a label are in its way.");
            return null;
        }
        var outline = OutlineOf(b, p);
        if (outline.Count < 3)
        {
            notes.Add("There is no insert, because the bin is too narrow for it.");
            return null;
        }
        // The legs of clips and the ridge of a lid reach down into the bin.
        double low = p.Floor + .1, top = b.Height - .5 - (b.Lid is not null ? BinLids.Below(b, p) : p.Clips is { Kind: BinJointKind.Clips } clips ? clips.Reach : 0);
        return InsertBlock.Build(design, outline, low, design.Height > 0 ? Math.Min(top, low + design.Height) : top, text, notes);
    }
}
