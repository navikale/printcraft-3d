using PrintCraft3D.DrawerOrganizer.Features.Drawer;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Tests;

public class DrawerSetTests
{
    public static IEnumerable<object[]> Names => DrawerSets.All.Select(s => new object[] { s.Name });

    [Theory, MemberData(nameof(Names))]
    public void LayoutsFillTheDrawer(string name)
    {
        var set = DrawerSets.All.Single(s => s.Name == name);
        Assert.Equal(set.Rows.Length, set.Plan.Length);
        Assert.All(set.Plan, row => Assert.Equal(set.Columns.Length, row.Length));
        var project = set.Example();
        Assert.True(LayoutRules.IsValid(project, LayoutRules.ExactTolerance));
        // Only gaps are left free, so no cell of the plan belongs to two bins or to none.
        double grown = project.Bins.Sum(b => (b.Width + project.LayoutGap) * (b.Depth + project.LayoutGap));
        Assert.Equal((project.DrawerWidth + project.LayoutGap) * (project.DrawerDepth + project.LayoutGap), grown, 3);
    }

    [Fact]
    public void LayoutReplacesTheBinsAndKeepsTheDrawer()
    {
        var document = TestDocument();
        var (width, depth) = (document.Project.DrawerWidth, document.Project.DrawerDepth);
        var set = DrawerSets.All.First();
        Assert.Equal(PrintCraft3D.Commands.CommandOutcome.Applied, new DrawerSetsFeature().Handle(new UseDrawerSet(set), document).Outcome);
        Assert.Equal((width, depth, 5), (document.Project.DrawerWidth, document.Project.DrawerDepth, document.Project.Bins.Count));
        Assert.Equal(set.Name, document.Project.Template);
        // The plan begins at the back, so the wide tray at its end is at the front.
        Assert.Equal(document.Project.Bins.Min(b => b.Y), document.Project.Bins[^1].Y);
    }

    [Fact]
    public void SmallDrawersKeepTheirBins()
    {
        var document = TestDocument();
        (document.Project.DrawerWidth, document.Project.DrawerDepth, document.Project.Wall) = (25, 25, 3);
        var before = document.Project.Bins;
        Assert.Equal(PrintCraft3D.Commands.CommandOutcome.Rejected, new DrawerSetsFeature().Handle(new UseDrawerSet(DrawerSets.All.Single(s => s.Name == "Small parts")), document).Outcome);
        Assert.Same(before, document.Project.Bins);
    }

    [Fact]
    public void PrinterFitsTurnedBinsAndIsSaved()
    {
        var bed = new PrinterBed(200, 100, 50);
        Assert.True(bed.Fits(new() { Width = 90, Depth = 190, Height = 50 }));
        Assert.False(bed.Fits(new() { Width = 110, Depth = 190, Height = 50 }));
        Assert.False(bed.Fits(new() { Width = 90, Depth = 90, Height = 51 }));
        var project = OrganizerProject.CreateDefault();
        project.Printer = bed;
        Assert.Equal(bed, project.Copy().Printer);
    }

    static PrintCraft3D.DrawerOrganizer.Editing.OrganizerDocument TestDocument() => new(OrganizerProject.CreateDefault());
}
