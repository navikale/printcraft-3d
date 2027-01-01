using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Canisters.Tests;

/// <summary>Labels that follow the wall, and straight ones.</summary>
public class LabelShapeTests
{
    static CanisterModel Build(BodyShape shape, CanisterDesign design, bool isOpen = true, SideJoint joint = SideJoint.None) =>
        Check.Build(new() { Frame = new() { Shape = shape, Size = 90, Length = 120, Sides = 6, CornerRadius = 14, IsOpen = isOpen, IsStack = false, SideJoint = joint }, Lid = new() { IsUsed = false }, Canisters = new[] { design } });

    [Theory]
    [InlineData(BodyShape.Round, BodyForm.Straight, 0)]
    [InlineData(BodyShape.Round, BodyForm.Barrel, 0)]
    [InlineData(BodyShape.Oval, BodyForm.Straight, 0)]
    [InlineData(BodyShape.Fluted, BodyForm.Straight, 0)]
    [InlineData(BodyShape.Polygon, BodyForm.Straight, 0)]
    [InlineData(BodyShape.Rectangle, BodyForm.Straight, 0)]
    [InlineData(BodyShape.Rectangle, BodyForm.Straight, 12)]
    public void Wide_plates_go_around_the_wall_and_slide_in(BodyShape shape, BodyForm form, double lean)
    {
        foreach (bool isStraight in new[] { false, true })
            foreach (bool isOpen in new[] { true, false })
            {
                if (!isOpen && lean > 0) continue;
                var model = Build(shape, new() { Name = "Coo", Height = 80, Form = form, FormAmount = 4, Lean = lean, LabelStyle = LabelStyle.Insert, LabelWidth = 112, LabelHeight = 14, IsLabelStraight = isStraight, Pattern = new() { Kind = PatternKind.Ribs, IsRaised = true } }, isOpen);
                Assert.DoesNotContain(model.Canisters[0].Notes, n => n.Contains("holder"));
                var (body, plate) = (model.Parts.Single(p => p.Kind == PartKind.Canister), model.Parts.Single(p => p.Kind == PartKind.LabelInsert));
                Check.AssertClosed(body.Printed, "Canister");
                Check.AssertClosed(plate.Printed, "Label");
                // A straight plate lies on the bed, a curved one stands on it.
                double thick = plate.Assembled.Vertices.Max(v => v.Y) - plate.Assembled.Vertices.Min(v => v.Y);
                Assert.Equal(isStraight, plate.Size.Z < 3);
                Assert.Equal(isStraight, thick < 3);
                var wall = new Probe(body.Assembled);
                // Once it is out of its slot, a plate need not go straight up past a wall that leans.
                foreach (double up in lean > 0 ? new[] { 0, 3, 12.0 } : new[] { 0, 3, 12, 40.0 }) Assert.True(Probe.Interference(wall, new(plate.Assembled), up, samples: 12000) < .05, $"Straight {isStraight}, open {isOpen}: the plate meets the holder {up} mm up.");
            }
    }

    [Fact]
    public void A_plate_follows_a_round_wall_closely()
    {
        (double Out, double Width) Of(bool isStraight)
        {
            var plate = Build(BodyShape.Round, new() { Name = "Coo", Height = 80, LabelStyle = LabelStyle.Insert, LabelWidth = 60, IsLabelStraight = isStraight, Pattern = new() { Kind = PatternKind.None } }).Parts.Single(p => p.Kind == PartKind.LabelInsert).Assembled;
            var radii = plate.Vertices.Select(v => Math.Sqrt(v.X * v.X + v.Y * v.Y)).ToList();
            return (radii.Max() - radii.Min(), plate.Vertices.Max(v => v.X) - plate.Vertices.Min(v => v.X));
        }
        Assert.InRange(Of(false).Out, 1.6, 2.4);
        Assert.True(Of(true).Out > 5);
        Assert.Equal(60, Of(true).Width, 6);
        Assert.InRange(Of(false).Width, 50, 58);
    }

    [Theory]
    [InlineData(BodyShape.Round, LabelStyle.Raised, false)]
    [InlineData(BodyShape.Round, LabelStyle.Raised, true)]
    [InlineData(BodyShape.Round, LabelStyle.Engraved, false)]
    [InlineData(BodyShape.Oval, LabelStyle.Raised, false)]
    [InlineData(BodyShape.Fluted, LabelStyle.Engraved, false)]
    public void Straight_letters_stand_on_a_flat_pad(BodyShape shape, LabelStyle style, bool isLoose)
    {
        foreach (bool isOpen in new[] { true, false })
            foreach (bool isUpright in new[] { false, true })
            {
                var design = new CanisterDesign { Height = 80, Label = "Coo", LabelStyle = style, LabelHeight = 12, IsLabelUpright = isUpright, IsLabelStraight = true, HasLooseLetters = isLoose };
                var model = Build(shape, design, isOpen);
                foreach (var part in model.Parts) Check.AssertClosed(part.Printed, part.Name);
                var body = model.Parts.Single(p => p.Kind == PartKind.Canister);
                double front = body.Assembled.Vertices.Min(v => v.Y);
                var bent = Build(shape, design with { IsLabelStraight = false }, isOpen).Parts.Single(p => p.Kind == PartKind.Canister);
                Assert.True(front < bent.Assembled.Vertices.Min(v => v.Y) - .2, "There is no pad.");
                if (isLoose) Assert.Equal(design.LabelDepth, model.Parts.Single(p => p.Kind == PartKind.Letters).Size.Z, 6);
                else if (style == LabelStyle.Raised) Assert.All(body.Assembled.Vertices.Skip(body.TextStart), v => Assert.InRange(v.Y, front - 1e-6, front + design.LabelDepth + .21));
            }
    }

    [Fact]
    public void A_flat_front_needs_no_pad_and_joints_stay_free()
    {
        var design = new CanisterDesign { Height = 80, Label = "Coo", LabelHeight = 12 };
        int Count(CanisterDesign d) => Build(BodyShape.Rectangle, d).Parts[0].Assembled.Vertices.Count;
        Assert.Equal(Count(design), Count(design with { IsLabelStraight = true }));
        var joined = Build(BodyShape.Round, new() { Height = 80, Name = "Coo", LabelStyle = LabelStyle.Insert, LabelWidth = 300, Pattern = new() { Kind = PatternKind.None } }, joint: SideJoint.Both);
        Assert.All(joined.Parts.Single(p => p.Kind == PartKind.LabelInsert).Assembled.Vertices, v => Assert.True(v.Y < -SideRail.Half));
    }
}
