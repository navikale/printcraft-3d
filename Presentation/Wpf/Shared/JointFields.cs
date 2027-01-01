using System.Windows;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

/// <summary>The settings of joints between neighbors. All tools list the same joints in the same order, and grey out those that do not go with a design.</summary>
static class JointFields
{
    const SideJointKind None = (SideJointKind)(-1), Screws = (SideJointKind)(-2), Clips = (SideJointKind)(-3);
    public const string RailClickNote = "The rail has a bump that drops into a dent at the end of the way. Pull firmly to release it.";

    /// <param name="conflict">Why a kind of joint does not go with the design.</param>
    /// <param name="flat">Why the walls cannot be flat.</param>
    /// <param name="more">What only this tool has.</param>
    public static FrameworkElement SideBySide(SettingsForm form, Func<(SideJoint Sides, SideLink Link)> read, Action<SideJoint, SideLink> write, string caption, Func<SideJointKind, string?> conflict, Func<string?> flat, UIElement? more = null)
    {
        SideJointKind Kind() => read().Sides == SideJoint.None ? None : read().Link.Kind;
        SideLink Link() => read().Link;
        void Set(SideLink link) => write(read().Sides, link);
        string? Conflict(SideJointKind kind) => kind switch
        {
            None => null,
            Screws => "Screws need two walls that touch, and room inside to turn them. They are for bins in a drawer.",
            Clips => "Clips go over two open rims that touch. They are for bins in a drawer.",
            _ => conflict(kind)
        };
        return form.Section(JointNames.Sides,
            form.Choice("Join with neighbors", Kind, v => write(v == None ? SideJoint.None : read().Sides == SideJoint.None ? SideJoint.Both : read().Sides, v == None ? Link() : Link() with { Kind = v }), Conflict,
                (None, JointNames.None), (SideJointKind.Rail, JointNames.Rail), (SideJointKind.RailClick, JointNames.RailClick), (SideJointKind.Keys, JointNames.Keys), (SideJointKind.Magnets, JointNames.Magnets), (Screws, JointNames.Screws), (Clips, JointNames.Clips)),
            form.When(() => Kind() != None,
                form.Choice("Sides", () => read().Sides, v => write(v, Link()), (SideJoint.Both, "Left and right"), (SideJoint.RightOnly, "Right only, for the first in a row"), (SideJoint.LeftOnly, "Left only, for the last in a row")),
                more ?? new System.Windows.Controls.StackPanel(),
                form.When(() => Kind() == SideJointKind.Magnets,
                    Magnets(form, () => (Link().MagnetDiameter, Link().MagnetThickness), (d, t) => Set(Link() with { MagnetDiameter = d, MagnetThickness = t })),
                    FlatWall(form, () => Link().IsFlat, on => Set(Link() with { IsFlat = on }), () => Link().JointWall, v => Set(Link() with { JointWall = v }), "It grows to the outside, so the room inside stays", flat)),
                form.Length("Clearance", () => Link().Play, v => Set(Link() with { Play = v }), .05, "Gap in the joint. Use more if printed parts stick."),
                form.When(() => Link().HasRail, form.Caption("The rail at the right side slides into the slot at the left side of the next one.")),
                form.When(() => Kind() == SideJointKind.RailClick, form.Caption(RailClickNote)),
                form.When(() => Kind() == SideJointKind.Keys, form.Caption("All are alike, and can be put in any order. A key holds two of them together.")),
                form.When(() => Kind() == SideJointKind.Magnets, form.Caption("Glue the magnets in. All those at right sides must show the same pole, and those at left sides the other one.")),
                form.Caption(caption)));
    }

    /// <summary>What holds the pieces of a part together that was cut because it is too large for the printer. The joints are those between neighbors, but nothing stands out.</summary>
    /// <param name="read">Whether the pieces are only glued, the joint, and the number of joints at each cut, or 0 for as many as suit it.</param>
    public static UIElement Pieces(SettingsForm form, Func<(bool IsGlued, SideLink Link, int Count)> read, Action<bool, SideLink, int> write)
    {
        const SideJointKind Glue = (SideJointKind)(-4);
        SideLink Link() => read().Link;
        void Set(SideLink link) => write(read().IsGlued, link, read().Count);
        return Ui.Stack(
            form.Choice("Held together by", () => read().IsGlued ? Glue : Link().Kind, v => write(v == Glue, v == Glue ? Link() : Link() with { Kind = v }, read().Count),
                kind => kind switch { Screws => "Screws need two walls that touch, and room inside to turn them. They are for bins in a drawer.", Clips => "Clips go over two open rims that touch. They are for bins in a drawer.", _ => null },
                (Glue, JointNames.Glue), (SideJointKind.Rail, JointNames.Rail), (SideJointKind.RailClick, JointNames.RailClick), (SideJointKind.Keys, JointNames.Keys), (SideJointKind.Magnets, JointNames.Magnets), (Screws, JointNames.Screws), (Clips, JointNames.Clips)),
            form.When(() => read().IsGlued, form.Caption("The pieces have flat faces. Lay them beside each other, or glue them.")),
            form.When(() => !read().IsGlued,
                form.When(() => Link().Kind == SideJointKind.Magnets, Magnets(form, () => (Link().MagnetDiameter, Link().MagnetThickness), (d, t) => Set(Link() with { MagnetDiameter = d, MagnetThickness = t }))),
                form.Row(form.Length("Clearance", () => Link().Play, v => Set(Link() with { Play = v }), .05, "Gap in the joint. Use more if printed parts stick."), form.Count("Joints per cut", () => read().Count, v => write(false, Link(), v), "0 for as many as suit the length of the cut")),
                form.When(() => Link().HasRail, form.Caption("One piece is lowered onto the rails of the other. The joints are closed above, so they are not seen.")),
                form.When(() => Link().Kind == SideJointKind.RailClick, form.Caption(RailClickNote)),
                form.When(() => Link().Kind == SideJointKind.Keys, form.Caption("The keys are pressed in from below, where they are not seen.")),
                form.When(() => Link().Kind == SideJointKind.Magnets, form.Caption("Glue a magnet into every pocket. Those that face each other must attract."))));
    }

    public static UIElement Magnets(SettingsForm form, Func<(double Diameter, double Thickness)> read, Action<double, double> write) =>
        form.Row(form.Length("Magnet diameter", () => read().Diameter, v => write(v, read().Thickness), .5), form.Length("Magnet thickness", () => read().Thickness, v => write(read().Diameter, v), .5));

    /// <summary>Whether magnets are in the wall itself, and how thick it is there.</summary>
    public static UIElement FlatWall(SettingsForm form, Func<bool> read, Action<bool> write, Func<double> thickness, Action<double> setThickness, string grows, Func<string?> conflict) => Ui.Stack(
        form.Check("Flat wall, nothing stands out", read, write, "The whole wall at the joint gets thick enough for the magnets, instead of a raised block around each of them", conflict),
        form.When(read, form.Length("Wall at the joint", thickness, setThickness, .2, $"At least as thick as the magnet with a thin wall behind it. {grows}.")));
}
