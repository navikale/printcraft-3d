using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Canisters.Tests;

/// <summary>Joints with neighbors, and loose inserts.</summary>
public class JointTests
{
    static readonly WallPattern Plain = new() { Kind = PatternKind.None };
    static readonly InsertDesign Mixed = new() { IsUsed = true, Sections = new InsertSection[] { new() { Diameter = 8, Count = 4 }, new() { Kind = InsertCell.Slots, Diameter = 11.6, Thickness = 3, Count = 3, IsBelow = true }, new() { Kind = InsertCell.Compartments, Columns = 1, Rows = 2 } } };

    [Theory]
    [InlineData(BodyShape.Round, 0, false, PatternKind.None)]
    [InlineData(BodyShape.Round, 0, false, PatternKind.None, SideJointKind.Keys)]
    [InlineData(BodyShape.Round, 0, false, PatternKind.None, SideJointKind.Magnets)]
    [InlineData(BodyShape.Rectangle, 0, true, PatternKind.None, SideJointKind.Keys)]
    [InlineData(BodyShape.Rectangle, 0, true, PatternKind.None, SideJointKind.RailClick)]
    [InlineData(BodyShape.Round, 0, false, PatternKind.None, SideJointKind.RailClick)]
    [InlineData(BodyShape.Polygon, 6, true, PatternKind.None, SideJointKind.Magnets)]
    [InlineData(BodyShape.Round, 0, true, PatternKind.Diamonds)]
    [InlineData(BodyShape.Polygon, 6, false, PatternKind.Ribs)]
    [InlineData(BodyShape.Polygon, 3, true, PatternKind.None)]
    [InlineData(BodyShape.Polygon, 8, false, PatternKind.HexHoles)]
    [InlineData(BodyShape.Fluted, 0, false, PatternKind.None)]
    [InlineData(BodyShape.Oval, 0, true, PatternKind.None)]
    [InlineData(BodyShape.Rectangle, 0, true, PatternKind.Reeds)]
    [InlineData(BodyShape.Rectangle, 0, false, PatternKind.None)]
    public void Neighbors_join(BodyShape shape, int sides, bool isOpen, PatternKind pattern, SideJointKind kind = SideJointKind.Rail)
    {
        var design = new CanisterDesign { Height = 70, Pattern = new() { Kind = pattern, IsRaised = pattern == PatternKind.Ribs } };
        var model = Check.Build(new() { Frame = new() { Shape = shape, Sides = sides, IsStack = false, IsOpen = isOpen, SideJoint = SideJoint.Both, SideLink = new() { Kind = kind } }, Canisters = new[] { design, kind == SideJointKind.RailClick ? design with { Height = 84 } : design } });
        Assert.All(model.Canisters, c => Assert.DoesNotContain(c.Notes, n => n.Contains("joint")));
        foreach (var part in model.Parts.Where(p => p.Owner == 0)) Check.AssertClosed(part.Printed, part.Name);
        var (first, second) = (model.Parts.Where(p => p.Owner == 0).Select(p => p.Assembled).ToList(), model.Parts.Where(p => p.Owner == 1).Select(p => p.Assembled).ToList());
        double Meets(double dx, double dz) => first.Max(a => second.Max(b => Probe.Interference(new(a), new(CanisterModelBuilder.Moved(b, dx, 0, -dz)), samples: 8000)));
        foreach (double up in new[] { 0, 5, 30, 60 }) Assert.True(Meets(0, up) < (kind == SideJointKind.RailClick && up > 0 ? 4 : .02), $"The neighbor collides {up} mm down.");
        if (kind == SideJointKind.Magnets) return;
        if (kind == SideJointKind.RailClick) Assert.True(Meets(0, 1.5) > .3, "The rail does not click.");
        Assert.True(Meets(0, -2) > .5, "The groove is open below.");
        Assert.True(Meets(1.5, 0) > 1, "The joint does not hold.");
    }

    [Theory]
    [InlineData(BodyShape.Rectangle, true, PatternKind.None, 0)]
    [InlineData(BodyShape.Rectangle, true, PatternKind.Diamonds, 4)]
    [InlineData(BodyShape.Rectangle, false, PatternKind.None, 3)]
    public void Magnets_lie_in_flat_walls(BodyShape shape, bool isOpen, PatternKind pattern, double wall)
    {
        var design = new CanisterDesign { Height = 70, FrontHeight = isOpen ? 50 : 0, Pattern = new() { Kind = pattern }, Label = "Tea" };
        var project = new CanisterProject { Frame = new() { Shape = shape, IsStack = false, IsOpen = isOpen, SideJoint = SideJoint.Both, SideLink = new() { Kind = SideJointKind.Magnets, IsFlat = true, JointWall = wall } }, Canisters = new[] { design, design } };
        Assert.Null(Conflicts.FlatWall(project));
        var model = Check.Build(project);
        Assert.All(model.Canisters, c => Assert.DoesNotContain(c.Notes, n => n.Contains("joint")));
        foreach (var part in model.Parts.Where(p => p.Owner == 0)) Check.AssertClosed(part.Printed, part.Name);
        var (a, b) = (model.Parts.First(p => p.Owner == 0 && p.Kind == PartKind.Canister).Assembled, model.Parts.First(p => p.Owner == 1 && p.Kind == PartKind.Canister).Assembled);
        double face = a.Vertices.Max(v => v.X), gap = b.Vertices.Min(v => v.X) - face;
        Assert.InRange(gap, .15, .25);
        // A pocket at the middle, and the same flat wall further away.
        var probe = new Probe(a);
        double Solid(double inwards, double y) => probe.Column(face - inwards + 1e-5, y + 1.3e-5).Sum(q => q.To - q.From);
        Assert.True(Solid(.2, 0) < Solid(.2, 8) - 5.5, "There is no pocket.");
        Assert.True(Math.Abs(Solid(2.5, 0) - Solid(2.5, 8)) < 3, "The pocket goes through the wall.");
    }

    [Fact]
    public void Curved_sides_have_no_flat_walls()
    {
        CanisterProject Of(BodyShape shape, PatternKind pattern = PatternKind.None) => new() { Frame = new() { Shape = shape, IsOpen = true }, Canisters = new CanisterDesign[] { new() { Pattern = new() { Kind = pattern } } } };
        Assert.Contains("curved", Conflicts.FlatWall(Of(BodyShape.Round)));
        Assert.Null(Conflicts.FlatWall(Of(BodyShape.Rectangle)));
        Assert.Contains("holes", Conflicts.FlatWall(Of(BodyShape.Rectangle, PatternKind.HexHoles)));
    }

    [Theory]
    [InlineData(BodyShape.Round, 5, PatternKind.Diamonds)]
    [InlineData(BodyShape.Rectangle, 10, PatternKind.Ribs)]
    [InlineData(BodyShape.Rectangle, 3, PatternKind.HexHoles)]
    [InlineData(BodyShape.Polygon, 5, PatternKind.None)]
    public void Open_containers_have_base_rings(BodyShape shape, double height, PatternKind pattern)
    {
        var design = new CanisterDesign { Height = 60, FrontHeight = 40, Pattern = new() { Kind = pattern }, Dividers = new() { Columns = 2, Rows = 2 } };
        var model = Check.Build(new() { Frame = new() { Shape = shape, IsOpen = true, HasBaseRing = true, BaseRingHeight = height }, Canisters = new[] { design } });
        Assert.Empty(model.Canisters[0].Notes);
        foreach (var part in model.Parts) Check.AssertClosed(part.Printed, part.Name);
        var ring = model.Parts.Single(p => p.Kind == PartKind.BaseRing);
        foreach (double down in new[] { 0, -3.0 }) Assert.True(Probe.Interference(new(model.Parts.Single(p => p.Kind == PartKind.Canister).Assembled), new(ring.Assembled), down) < .02);
        var bare = Check.Build(new() { Frame = new() { IsOpen = true, HasBaseRing = true }, Canisters = new CanisterDesign[] { new() { Lean = 20 } } });
        Assert.Contains(bare.Canisters[0].Notes, n => n.Contains("no base ring"));
    }

    [Fact]
    public void Separate_jars_have_lids_of_their_own()
    {
        var document = new Editing.CanisterDocument(new() { Frame = new() { IsStack = false }, Canisters = new CanisterDesign[] { new(), new(), new() } }) { Selected = 1 };
        var feature = new Features.CanistersFeature();
        feature.Handle(new Features.ChangeLid(new() { Thickness = 5, Top = LidTop.Plain }), document);
        Assert.Equal(new[] { 2.4, 5, 2.4 }, Enumerable.Range(0, 3).Select(i => document.Project.LidOf(i).Thickness));
        var lids = Check.Build(document.Project).Parts.Where(p => p.Kind == PartKind.Lid).ToList();
        Assert.Equal(2.6, lids[1].Size.Z - lids[0].Size.Z, 6);
        Assert.Equal(document.Project.LidOf(1), CanisterJson.Deserialize(CanisterJson.Serialize(document.Project)).LidOf(1));
        // A stack has one lid, whichever canister is on top.
        Assert.Equal(2.4, (document.Project with { Frame = new() }).LidOf(1).Thickness);
        feature.Handle(new Features.ChangeLid(document.Project.LidOf(1), AllCanisters: true), document);
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(5, document.Project.LidOf(i).Thickness));
        Assert.All(document.Project.Canisters, c => Assert.Null(c.Lid));
    }

    [Fact]
    public void Curved_walls_have_no_joint()
    {
        var model = Check.Build(new() { Frame = new() { SideJoint = SideJoint.Both }, Canisters = new CanisterDesign[] { new() { Form = BodyForm.Barrel } } });
        Assert.Contains(model.Canisters[0].Notes, n => n.Contains("no joint"));
    }

    [Theory]
    [InlineData(BodyShape.Round, false)]
    [InlineData(BodyShape.Round, true)]
    [InlineData(BodyShape.Polygon, true)]
    [InlineData(BodyShape.Rectangle, true)]
    [InlineData(BodyShape.Rectangle, false)]
    [InlineData(BodyShape.Oval, true)]
    public void Mixed_inserts_go_in_from_above(BodyShape shape, bool isOpen)
    {
        var model = Check.Build(new() { Frame = new() { Shape = shape, Size = 90, Length = 130, IsOpen = isOpen }, Lid = new() { IsUsed = false }, Canisters = new CanisterDesign[] { new() { Height = 60, Insert = Mixed, Pattern = Plain } } });
        Assert.Empty(model.Canisters[0].Notes);
        var insert = model.Parts.Single(p => p.Kind == PartKind.Insert);
        Check.AssertClosed(insert.Printed, "Insert");
        var body = new Probe(model.Parts.Single(p => p.Kind == PartKind.Canister).Assembled);
        foreach (double up in new[] { 0, 10, 40.0 }) Assert.True(Probe.Interference(body, new(insert.Assembled), up) < .02, $"The insert does not fit {up} mm up.");
    }
}
