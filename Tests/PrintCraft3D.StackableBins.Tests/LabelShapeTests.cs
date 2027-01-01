namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Labels that go around the corners, and straight ones.</summary>
public class LabelShapeTests
{
    static StackModel Build(Label label, double lip, LatchSides latches = LatchSides.LeftAndRight) => new StackModelBuilder(new BlockText()).Build(ProjectLimits.Apply(new()
    {
        Frame = new() { Width = 90, Depth = 100, CornerRadius = 20, LipWidth = lip, Latches = latches },
        Bins = new BinDesign[] { new() { Name = "ooooooo", Height = 70, Label = label, Ribs = new() { PerWall = 4 } }, new() { Name = "Top", Height = 50 } }
    }));

    [Theory]
    [InlineData(Walls.Front, 0)]
    [InlineData(Walls.Front, 3)]
    [InlineData(Walls.Back, 1.2)]
    [InlineData(Walls.Right, 1.2)]
    public void Wide_plates_go_around_the_corners(Walls wall, double lip)
    {
        var latches = wall == Walls.Right ? LatchSides.None : LatchSides.LeftAndRight;
        var label = new Label { Style = LabelStyle.Insert, Wall = wall, Width = 85 };
        foreach (bool isStraight in new[] { false, true })
        {
            var model = Build(label with { IsStraight = isStraight }, lip, latches);
            var (bin, plate) = (model.Parts.First(p => p.Kind == PartKind.Bin), model.Parts.Single(p => p.Kind == PartKind.LabelInsert));
            MeshCheck.AssertPrintable(bin.Printed, "Bin");
            MeshCheck.AssertPrintable(plate.Printed, "Plate");
            Assert.True(plate.TextStart < plate.Printed.Vertices.Count);
            Assert.Equal(!isStraight, plate.Size.Z > 3);
            Assert.Equal(isStraight, model.Bins[0].Notes.Any(n => n.Contains("label was made smaller")));
            foreach (double up in new[] { 0, 2, 10, 50.0 }) Assert.True(Probe.Interference(new(bin.Assembled), new(plate.Assembled), up) < .05, $"Straight {isStraight}: the plate meets the bin {up} mm up.");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Wide_letters_go_around_the_corners(bool isLoose)
    {
        var model = Build(new() { Style = LabelStyle.RaisedText, Text = "ooooooooo", Width = 90, Height = 20, HasLooseLetters = isLoose }, 1.2);
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name, mayBeApart: part.Kind == PartKind.Letters);
        var lettered = model.Parts.First(p => p.Kind == (isLoose ? PartKind.Letters : PartKind.Bin));
        var letters = lettered.Assembled.Vertices.Skip(isLoose ? 0 : lettered.TextStart).ToList();
        Assert.True(letters.Max(v => v.Y) > 3, "The letters stay on the front.");
        if (isLoose) Assert.True(lettered.Size.Z < 1);
    }
}
