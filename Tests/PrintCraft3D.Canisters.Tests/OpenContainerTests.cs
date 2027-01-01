using PrintCraft3D.StackableBins.Tests;
namespace PrintCraft3D.Canisters.Tests;

/// <summary>Containers without neck and lid, and what goes into them.</summary>
public class OpenContainerTests
{
    static readonly CanisterFrame Box = new() { Shape = BodyShape.Rectangle, Length = 160, Size = 120, CornerRadius = 16, IsOpen = true };
    static readonly WallPattern Plain = new() { Kind = PatternKind.None };

    static CanisterModel Build(CanisterFrame frame, CanisterDesign design)
    {
        var model = Check.Build(new() { Frame = frame, Canisters = new[] { design } });
        foreach (var part in model.Parts) Check.AssertClosed(part.Printed, part.Name);
        return model;
    }

    static double HeightAt(TriangleMesh mesh, Func<V3, bool> where) => mesh.Vertices.Where(where).Max(v => v.Z);

    [Fact]
    public void One_choice_sets_what_is_inside()
    {
        var kinds = new[] { InsideKind.Empty, InsideKind.Fixed, InsideKind.Loose, InsideKind.Block };
        foreach (var from in kinds)
            foreach (var to in kinds)
            {
                var design = new CanisterDesign().With(from);
                Assert.Null(Conflicts.Inside(Box, design, to));
                Assert.Equal(to, design.With(to).Inside(Box));
            }
        Assert.Equal((3, 2), (new CanisterDesign { Dividers = new() { Columns = 3, Rows = 2 } }.With(InsideKind.Loose).Dividers is var d ? (d.Columns, d.Rows) : default));
        Assert.NotNull(Conflicts.Inside(Box with { IsOpen = false }, new(), InsideKind.Fixed));
        Assert.Null(Conflicts.Inside(Box with { IsOpen = false }, new(), InsideKind.Block));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 30)]
    public void Dividers_go_where_they_are_dragged(bool isLoose, double lean)
    {
        var grid = new DividerGrid { Columns = 3, Rows = 2, IsSeparate = isLoose };
        var model = Build(Box, new() { Height = 90, Lean = lean, Pattern = Plain, Dividers = grid, Inner = lean > 0 ? new() : new() { Side = InnerSide.Right, Width = 50, Dividers = new() { Rows = 3 } } });
        Assert.Equal(lean > 0 ? 3 : 5, model.Inside.Count);
        var design = model.Project.Canisters[0];
        foreach (var item in model.Inside)
        {
            double z = item.Low + (item.Top - item.Low) / 2, x = item.Area.X + item.Area.Width * .4, y = item.Area.Y + item.Area.Height * .4;
            Assert.True(item.Contains(new(x, y - item.Lean(z), z)));
            Assert.Contains(model.Parts, p => new Probe(p.Assembled).IsSolid(x + .011, y - item.Lean(z) + .013, z));
            foreach (double by in new[] { -8, 300.0 })
            {
                var step = item.Follow(by, by, 1);
                var after = Build(Box, design.With(step));
                Assert.Contains(after.Inside, q => q.Id == step.Id && Math.Abs(item.Id.IsAcross ? q.Area.Y - step.Area.Y : q.Area.X - step.Area.X) < .2);
            }
        }
    }

    [Fact]
    public void Cells_in_a_round_canister_can_be_dragged()
    {
        var frame = new CanisterFrame { Size = 120 };
        var design = new CanisterDesign { Height = 80, Pattern = Plain, Insert = new() { IsUsed = true, Sections = new InsertSection[] { new() { Diameter = 15, Count = 3 }, new() { Diameter = 10, Count = 2 } } } };
        var model = Check.Build(new() { Frame = frame, Canisters = new[] { design, design } });
        foreach (var item in model.Inside)
        {
            var step = item.Follow(4, -300, 0);
            var after = Check.Build(model.Project with { Canisters = model.Project.Canisters.Select((c, i) => i == step.Id.Owner ? c.With(step) : c).ToArray() });
            Assert.Contains(after.Inside, q => q.Id == step.Id && Math.Abs(q.Area.X - step.Area.X) + Math.Abs(q.Area.Y - step.Area.Y) < .3);
        }
    }

    [Fact]
    public void The_rim_rises_from_the_front_to_the_back()
    {
        var mesh = Build(Box, new() { Height = 100, FrontHeight = 40, RimLevel = 15, Pattern = Plain }).Parts.Single().Assembled;
        Assert.Equal(40, HeightAt(mesh, v => v.Y < -50), 1);
        Assert.Equal(100, HeightAt(mesh, v => v.Y > 50), 1);
        Assert.InRange(HeightAt(mesh, v => Math.Abs(v.Y) < 4), 65, 75);
        Assert.Equal((160, 120), (Math.Round(mesh.Vertices.Max(v => v.X) * 2), Math.Round(mesh.Vertices.Max(v => v.Y) * 2)));
    }

    [Fact]
    public void Leaning_walls_curve_forward_and_their_opening_is_flat()
    {
        var model = Build(Box with { Size = 100 }, new() { Height = 130, FrontHeight = 42, Lean = 50, Pattern = Plain });
        var mesh = model.Parts.Single().Assembled;
        double back = mesh.Vertices.Where(v => v.Z > 129).Average(v => v.Y);
        Assert.Equal(0, back, 0);
        // The ends of the rim, at the middle of the front and the back, and all of it in between
        var layout = new OpenLayout(model.Project.Frame, model.Project.Canisters[0]);
        (double Y, double Z) At(double y) => (y - OpenLayout.LeanAt(layout.Design, layout.Rim(y)), layout.Rim(y));
        var (from, to) = (At(-50), At(50));
        for (double y = -50; y <= 50; y += 5)
        {
            var q = At(y);
            Assert.Equal(from.Z + (q.Y - from.Y) / (to.Y - from.Y) * (to.Z - from.Z), q.Z, 3);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Loose_parts_fit_and_fixed_dividers_reach_the_walls(bool isLevel)
    {
        var model = Build(Box, new()
        {
            Height = 90, FrontHeight = 45, RimLevel = 10, Dividers = new() { Columns = 2, Rows = 3, IsSeparate = true }, Pattern = Plain,
            Inner = new() { Side = InnerSide.Right, Width = 60, IsLevel = isLevel, HasLid = true, Dividers = new() { Columns = 2, Rows = 2, IsSeparate = true } }
        });
        Assert.Equal(isLevel ? 5 : 4, model.Parts.Count);
        for (int a = 0; a < model.Parts.Count; a++)
            for (int b = a + 1; b < model.Parts.Count; b++)
            {
                double shared = Check.Shared(model.Parts[a].Assembled, model.Parts[b].Assembled, _ => 60);
                Assert.True(shared < .02, $"{model.Parts[a].Name} and {model.Parts[b].Name} share {shared:0.###} mm.");
            }
        var frame = model.Project.Frame;
        var fixedOnes = Build(Box, new() { Height = 60, Dividers = new() { Columns = 3 }, Pattern = Plain }).Parts.Single();
        Assert.Equal(3, fixedOnes.Assembled.SolidStarts.Count + 1);
        var plate = fixedOnes.Assembled.Vertices.Skip(fixedOnes.Assembled.SolidStarts[0]).ToList();
        Assert.True(plate.Max(v => v.Y) > frame.Size / 2 - frame.Wall && plate.Max(v => v.Y) < frame.Size / 2);
    }

    [Theory]
    [InlineData(LidTop.Stripes, "", false, 24)]
    [InlineData(LidTop.Rings, "", false, 24)]
    [InlineData(LidTop.Plain, "ox", false, 24)]
    [InlineData(LidTop.Diamonds, "", true, 0)]
    public void The_lid_of_an_inner_bin_can_have_any_finish(LidTop top, string text, bool hasHoles, double opening)
    {
        var model = Build(Box, new() { Height = 90, Pattern = Plain, Inner = new() { Side = InnerSide.Right, Width = 60, IsLevel = true, HasLid = true, LidThickness = 3, LidFinish = new() { Top = top, Text = text, HasHoles = hasHoles, OpeningLength = opening } } });
        var lid = model.Parts.Single(p => p.Kind == PartKind.Lid);
        PrintCraft3D.StackableBins.Tests.MeshCheck.AssertPrintable(lid.Printed, lid.Name);
        foreach (var other in model.Parts.Where(p => p != lid)) Assert.True(Check.Shared(lid.Assembled, other.Assembled, _ => 60) < .02);
    }

    [Fact]
    public void The_insert_fits_around_its_tube()
    {
        var model = Build(new() { Size = 100, IsOpen = true }, new() { Height = 88, Compartments = 6, CoreWidth = 42 });
        Assert.Equal(2, model.Parts.Count);
        Assert.True(Check.Shared(model.Parts[0].Assembled, model.Parts[1].Assembled, _ => 48) < .02);
        Assert.DoesNotContain(model.Parts[1].Assembled.Vertices, v => Math.Sqrt(v.X * v.X + v.Y * v.Y) < 19);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Letters_are_cut_as_deep_as_set_and_leave_the_wall(bool isOpen)
    {
        CanisterPart Of(string label) => Check.Build(new()
        {
            Frame = Box with { IsOpen = isOpen, IsStack = false }, Lid = new() { IsUsed = false }, Canisters = new[] { new CanisterDesign { Height = 60, Label = label, LabelStyle = LabelStyle.Engraved, LabelDepth = 1, LabelHeight = 20, Pattern = Plain } }
        }).Parts.Single();
        var part = Of("Tea");
        Check.AssertClosed(part.Printed, "Tea");
        var front = part.Assembled.Vertices.Where(v => Math.Abs(v.X) < 45 && v.Z is > 15 and < 45 && v.Y < -57.5).ToList();
        Assert.Equal(-60, front.Min(v => v.Y), 3);
        Assert.Equal(-59, front.Max(v => v.Y), 3);
        // The wall behind the letters is as thick as without them.
        Assert.Equal(-57, part.Assembled.Vertices.Where(v => Math.Abs(v.X) < 45 && v.Z is > 15 and < 45 && v.Y is > -57.4 and < 0).Min(v => v.Y), 3);
    }

    [Fact]
    public void Labels_can_be_turned_and_moved_and_fill_the_front()
    {
        CanisterPart Of(CanisterDesign d) => Build(Box, d with { Height = 80, Label = "Tea", LabelHeight = 10, Pattern = Plain }).Parts.Single();
        (double Left, double Right, double Low, double High, double Front) Letters(CanisterPart p)
        {
            var v = p.Assembled.Vertices.Skip(p.TextStart).ToList();
            return (v.Min(q => q.X), v.Max(q => q.X), v.Min(q => q.Z), v.Max(q => q.Z), v.Min(q => q.Y));
        }
        var flat = Letters(Of(new()));
        Assert.True(flat.Right - flat.Left > flat.High - flat.Low && Math.Abs(flat.Left + flat.Right) < .01);
        var upright = Letters(Of(new() { IsLabelUpright = true, LabelAcross = 30, LabelUp = -10 }));
        Assert.Equal(10, upright.Right - upright.Left, 2);
        Assert.True(upright.High - upright.Low > 20);
        Assert.Equal((30, 30), (Math.Round((upright.Left + upright.Right) / 2, 2), Math.Round((upright.High + upright.Low) / 2, 2)));
        var block = Letters(Of(new() { LabelStyle = LabelStyle.Block, LabelDepth = 8 }));
        Assert.Equal((-80, 80, 0, 80, -68), (Math.Round(block.Left, 2), Math.Round(block.Right, 2), Math.Round(block.Low, 2), Math.Round(block.High, 2), Math.Round(block.Front, 2)));
    }

    [Fact]
    public void A_tab_holds_on_to_the_back()
    {
        var part = Build(Box, new() { Height = 80, TabLength = 90, Pattern = Plain }).Parts.Single();
        Assert.Equal(150, part.Assembled.Vertices.Max(v => v.Y), 3);
        Assert.All(part.Assembled.Vertices.Where(v => v.Y > 61), v => Assert.InRange(v.Z, 76, 80));
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(2, 5)]
    [InlineData(4, 3.5)]
    public void Screws_hold_the_container_on_a_wall(int screws, double diameter)
    {
        var model = Build(Box, new() { Height = 80, FrontHeight = 50, TabLength = 90, ScrewHoles = screws, ScrewDiameter = diameter, Pattern = Plain });
        var (design, mesh) = (model.Project.Canisters[0], model.Parts.Single().Assembled);
        Assert.Equal((screws, 0), (design.ScrewHoles, design.TabLength));
        Assert.Equal(60, mesh.Vertices.Max(v => v.Y), 6);
        Assert.True(mesh.Vertices.Max(v => v.Z) >= 80 + MountPlate.Height(diameter));
        // Edges of the holes on the wall, which are as wide as the screw needs
        var edge = mesh.Vertices.Where(v => Math.Abs(v.Y - 60) < 1e-6 && v.Z > 84 && Math.Abs(v.X) < 58).ToList();
        double low = edge.Min(v => v.Z), high = edge.Where(v => v.Z < 80 + MountPlate.Height(diameter) - 2).Max(v => v.Z);
        Assert.Equal(MountPlate.Hole(diameter), high - low, 1);
        Assert.Equal(0, Build(Box with { Shape = BodyShape.Round }, new() { ScrewHoles = 2 }).Project.Canisters[0].ScrewHoles);
    }

    [Theory]
    [InlineData(BodyShape.Rectangle, 0)]
    [InlineData(BodyShape.Round, 0)]
    [InlineData(BodyShape.Oval, 0)]
    [InlineData(BodyShape.Polygon, 0)]
    [InlineData(BodyShape.Fluted, 0)]
    [InlineData(BodyShape.Rectangle, 30)]
    public void An_inserted_label_slides_into_its_holder_from_above(BodyShape shape, double lean)
    {
        foreach (bool isOpen in new[] { true, false })
            foreach (bool isUpright in new[] { false, true })
                foreach (double across in new[] { 0, 12.0 })
                {
                    if (!isOpen && lean > 0) continue;
                    bool isStraight = isUpright == across > 0;
                    var design = new CanisterDesign { Name = "Tea", Height = 90, Lean = lean, IsLabelStraight = isStraight, LabelStyle = LabelStyle.Insert, LabelWidth = 30, LabelHeight = 12, IsLabelUpright = isUpright, LabelAcross = across, LabelUp = 5, Pattern = new() { Kind = PatternKind.Ribs, Size = 5, Bottom = 0, Top = 0, IsRaised = across > 0 } };
                    var model = Check.Build(new() { Frame = Box with { Shape = shape, Size = 100, IsOpen = isOpen, IsStack = false }, Canisters = new[] { design }, Lid = new() { IsUsed = false } });
                    Assert.DoesNotContain(model.Canisters[0].Notes, n => n.Contains("holder"));
                    var (body, plate) = (model.Parts.Single(p => p.Kind == PartKind.Canister), model.Parts.Single(p => p.Kind == PartKind.LabelInsert));
                    Check.AssertClosed(body.Printed, "Canister");
                    Check.AssertClosed(plate.Printed, "Label");
                    if (lean == 0 && isStraight) Assert.Equal((isUpright ? 12 : 30, isUpright ? 30 : 12), (Math.Round(plate.Size.X), Math.Round(plate.Size.Y)));
                    Assert.True(plate.TextStart < plate.Printed.Vertices.Count);
                    foreach (double up in new[] { 0, 4, 10 }) Assert.True(Check.Shared(body.Assembled, CanisterModelBuilder.Moved(plate.Assembled, 0, 0, up), _ => 60) < 1, $"{shape}, open {isOpen}, upright {isUpright}, {across}, {up} mm up");
                }
    }

    [Theory]
    [InlineData(BodyShape.Rectangle, LabelStyle.Block, 8)]
    [InlineData(BodyShape.Rectangle, LabelStyle.Raised, 1)]
    [InlineData(BodyShape.Round, LabelStyle.Raised, 1)]
    public void Letters_can_be_printed_flat_as_their_own_part(BodyShape shape, LabelStyle style, double depth)
    {
        CanisterModel Of(bool isLoose) => Build(Box with { Shape = shape }, new() { Height = 60, Label = "Coo", LabelStyle = style, LabelDepth = depth, HasLooseLetters = isLoose, Pattern = Plain });
        var (joined, loose) = (Of(false).Parts.Single(), Of(true));
        var (body, letters) = (loose.Parts.Single(p => p.Kind == PartKind.Canister), loose.Parts.Single(p => p.Kind == PartKind.Letters));
        Assert.Equal(depth, letters.Size.Z, 6);
        Assert.Equal(joined.TextStart, body.Assembled.Vertices.Count);
        Assert.Equal(joined.Assembled.Vertices.Skip(joined.TextStart).Min(v => v.Y), letters.Assembled.Vertices.Min(v => v.Y), 6);
        // A front that is not flat keeps its block letters.
        var curved = Build(Box, new() { Height = 60, Form = BodyForm.Barrel, Label = "Coo", LabelStyle = LabelStyle.Block, HasLooseLetters = true, Pattern = Plain });
        Assert.Contains("not flat", Assert.Single(curved.Canisters[0].Notes));
        Assert.Single(curved.Parts);
    }

    [Fact]
    public void A_pattern_goes_around_the_opening_of_a_lid()
    {
        foreach (var top in Enum.GetValues<LidTop>())
        {
            var lid = Check.Build(new() { Frame = Box with { IsOpen = false, IsStack = false, HasShapedNeck = true, Joint = JointKind.Slip }, Lid = new() { Top = top, OpeningLength = 80, OpeningWidth = 30, Thickness = 3 }, Canisters = new[] { new CanisterDesign() } }).Parts.Single(p => p.Kind == PartKind.Lid).Assembled;
            Check.AssertClosed(lid, $"Lid, {top}");
            double high = lid.Vertices.Max(v => v.Z);
            Assert.Equal(top == LidTop.Plain, !lid.Vertices.Any(v => v.Z < high - .3 && v.Z > high - .9 && Math.Abs(v.X) < 60 && Math.Abs(v.Y) < 45));
            Assert.DoesNotContain(lid.Vertices, v => Math.Abs(v.X) < 20 && Math.Abs(v.Y) < 14.5);
        }
    }

    [Fact]
    public void A_lid_can_have_an_opening()
    {
        var project = new CanisterProject { Frame = Box with { IsOpen = false, IsStack = false, HasShapedNeck = true, Joint = JointKind.Slip }, Canisters = new[] { new CanisterDesign { Height = 60, Pattern = Plain } } };
        double Volume(double length)
        {
            var lid = Check.Build(project with { Lid = new() { Top = LidTop.Plain, Grip = LidGrip.Smooth, OpeningLength = length, OpeningWidth = 30, Thickness = 3 } }).Parts.Single(p => p.Kind == PartKind.Lid);
            Check.AssertClosed(lid.Printed, "Lid");
            return CanisterModelBuilder.Volume(lid.Printed);
        }
        Assert.Equal(3 * 40 * 30, Volume(40) - Volume(80), 10.0);
    }

    [Theory]
    [InlineData(FootMount.Peg)]
    [InlineData(FootMount.Screw)]
    [InlineData(FootMount.Bought)]
    public void Feet_carry_the_container_and_fit_its_floor(FootMount mount)
    {
        foreach (var (shape, count) in new[] { (BodyShape.Rectangle, 4), (BodyShape.Rectangle, 6), (BodyShape.Round, 3), (BodyShape.Oval, 5), (BodyShape.Polygon, 6), (BodyShape.Fluted, 4) })
        {
            var model = Build(new() { Shape = shape, Length = 200, Size = 120, CornerRadius = 60, IsOpen = true }, new() { Height = 30, Pattern = Plain, Feet = new() { Count = count, Width = 20, Height = 15, Mount = mount } });
            var (tray, feet, frame, design) = (model.Parts.Single(p => p.Kind == PartKind.Canister), model.Parts.Where(p => p.Kind == PartKind.Foot).ToList(), model.Project.Frame, model.Project.Canisters[0]);
            Assert.Equal((count, 20), (design.Feet.Count, design.Feet.Width));
            Assert.Equal(mount == FootMount.Bought ? 0 : count, feet.Count);
            Assert.Equal(feet.Count > 0 ? 15 : 0, tray.Assembled.Vertices.Min(v => v.Z), 6);
            Assert.Equal(feet.Count > 0 ? 45 : 30, model.Height, 6);
            // Euler's formula counts the holes through the floor.
            int holes = 1 - (tray.Assembled.Vertices.Count - tray.Assembled.Faces.Count / 2) / 2;
            Assert.Equal(mount == FootMount.Peg ? 0 : count, holes);
            foreach (var foot in feet)
            {
                Assert.True(Check.Shared(tray.Assembled, foot.Assembled, _ => 50) < .02, $"{shape} {mount}");
                // Below the container on every side
                Assert.All(foot.Assembled.Vertices, v => Assert.True(Math.Sqrt(v.X * v.X + v.Y * v.Y) < Body.Outline(frame, Math.Atan2(v.Y, v.X), 0, frame.CornerRadius)));
                Assert.Equal(mount == FootMount.Peg ? 18 : 15, foot.Size.Z, 6);
            }
            // The pegs reach into the floor, and leave some of it above them.
            var layout = new OpenLayout(frame, design);
            if (mount == FootMount.Peg) Assert.True(layout.Floor - Feet.SocketDepth >= 1 && Feet.SocketDepth > Feet.PegLength);
        }
    }

    [Fact]
    public void Ends_can_be_fully_round()
    {
        var model = Build(Box with { Length = 240, Size = 110, CornerRadius = 80 }, new() { Height = 30, Pattern = Plain });
        Assert.Equal(55, model.Project.Frame.CornerRadius, 6);
        Assert.All(model.Parts.Single().Assembled.Vertices.Where(v => v.X > 66 && v.Z is > 5 and < 20 && v.X * v.X / 14400 + v.Y * v.Y / 3025 > .95), v => Assert.InRange(Math.Sqrt((v.X - 65) * (v.X - 65) + v.Y * v.Y), 52, 55.001));
        Assert.Equal(50, ProjectLimits.Apply(new() { Frame = Box with { IsOpen = false, Size = 100, CornerRadius = 80 } }).Frame.CornerRadius, 6);
    }

    [Fact]
    public void Feet_shrink_to_the_room_there_is_and_stay_as_they_are_then()
    {
        var project = ProjectLimits.Apply(new() { Frame = Box with { Size = 40, Length = 60 }, Canisters = new[] { new CanisterDesign { Height = 30, Feet = new() { Count = 8, Width = 60, Inset = 30 } } } });
        var feet = project.Canisters[0].Feet;
        Assert.True(feet.Count >= 4 && feet.Width < 20, $"{feet}");
        Assert.Equal(CanisterJson.Serialize(project), CanisterJson.Serialize(ProjectLimits.Apply(project)));
    }

    [Fact]
    public void Dividers_over_screws_are_told()
    {
        CanisterDesign Of(bool isLoose) => new() { Height = 40, Pattern = Plain, Dividers = new() { Columns = 2, IsSeparate = isLoose }, Feet = new() { Count = 6, Width = 16, Mount = FootMount.Screw } };
        Assert.Contains(Build(Box, Of(false)).Canisters[0].Notes, n => n.Contains("divider stands over"));
        Assert.DoesNotContain(Build(Box, Of(true)).Canisters[0].Notes, n => n.Contains("divider stands over"));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(true, 30)]
    public void Plates_of_a_round_insert_turn_to_where_they_are_dragged(bool isOpen, double core)
    {
        var frame = new CanisterFrame { Shape = BodyShape.Round, Size = 90, IsOpen = isOpen };
        var model = Build(frame, new() { Height = 70, Compartments = 5, CoreWidth = core, Pattern = Plain });
        Assert.Equal(5, model.Inside.Count);
        foreach (var item in model.Inside)
            foreach (var (x, y) in new[] { (12.0, 0.0), (0, -9), (-300, 40), (20, 300) })
            {
                // It follows the place where it is held.
                var step = item.Held!(item.Area.X + item.Area.Width / 2, item.Area.Y + item.Area.Height / 2).Follow(x, y, 0);
                var design = model.Project.Canisters[0].With(step);
                var after = Build(frame, design);
                var moved = after.Inside.Single(q => q.Id == step.Id);
                Assert.True(moved.Shape!.Zip(step.Shape!).All(q => Math.Abs(q.First.X - q.Second.X) + Math.Abs(q.First.Y - q.Second.Y) < .2));
                foreach (var other in model.Inside.Where(q => q.Id != item.Id)) Assert.Equal(other.Area, after.Inside.Single(q => q.Id == other.Id).Area);
                // The mesh really has a plate there, and neighbors keep their distance.
                var middle = (X: moved.Shape!.Average(q => q.X), Y: moved.Shape!.Average(q => q.Y));
                Assert.Contains(after.Parts, p => p.Kind == PartKind.Insert && new Probe(p.Assembled).IsSolid(middle.X + .013, middle.Y + .017, moved.Low + 10));
                double Angle(int i) => design.PlateAt(i) * 360;
                for (int i = 0; i < 5; i++) Assert.True(Math.Abs(Math.IEEERemainder(Angle(i) - Angle((i + 1) % 5), 360)) > 6);
                Assert.Equal(design.PlatesAt, System.Text.Json.JsonSerializer.Deserialize<CanisterDesign>(System.Text.Json.JsonSerializer.Serialize(design))!.PlatesAt is var read && read!.Values.Zip(design.PlatesAt!.Values).All(q => Math.Abs(q.First - q.Second) < 1e-5) ? design.PlatesAt : null);
            }
        // Another number of plates is spread evenly again.
        var changed = model.Project.Canisters[0].With(model.Inside[0].Follow(10, 0, 0)) with { Compartments = 4 };
        Assert.Equal(.125, changed.PlateAt(0));
    }
}
