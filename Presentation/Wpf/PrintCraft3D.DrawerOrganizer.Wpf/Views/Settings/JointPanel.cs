using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Clips;
using PrintCraft3D.DrawerOrganizer.Features.Drawer;
using PrintCraft3D.DrawerOrganizer.Features.Lids;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;
using PrintCraft3D.ToolViews;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>The base rings of all bins, what joins neighboring bins, and the printer.</summary>
sealed class JointPanel : SettingsPanel
{
    const BinJointKind None = (BinJointKind)(-1);
    [Part] StackPanel JointHost = null!;
    readonly SettingsForm form;
    readonly TextBlock count;

    public JointPanel(FrameworkElement root, DrawerSession session, IUnitPreferences units) : base(root, session, units)
    {
        form = new(units);
        bool Is(BinJointKind kind) => Project.Clips?.Kind == kind;
        count = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, PropertyRow.Gap) }.Styled("Caption");
        JointHost.Children.Add(Ui.Stack(
            form.Section("Base ring",
                form.Check("Ring around the bottom", () => Project.BaseRing is not null, on => Run(new SetBaseRing(on ? 2.4 : null)), "A separate part of every bin, for a second color or a soft foot"),
                form.When(() => Project.BaseRing is not null,
                    form.Length("Ring height", () => Project.BaseRing?.Height ?? 0, v => Run(new SetBaseRing(v)), .2),
                    form.Caption("The ring is set into the edge of the floor, which gets as thick as it needs."))),
            form.Section(JointNames.Sides,
                form.Choice("Join with neighbors", () => Project.Clips?.Kind ?? None, v => Run(new SetClips(v == None ? null : Joint with { Kind = v })), v => v == None ? null : Conflicts.Joint(Project, v),
                    (None, JointNames.None), (BinJointKind.Rails, JointNames.Rail), (BinJointKind.RailClick, JointNames.RailClick), (BinJointKind.Keys, JointNames.Keys), (BinJointKind.Magnets, JointNames.Magnets), (BinJointKind.Screws, JointNames.Screws), (BinJointKind.Clips, JointNames.Clips)),
                form.When(() => Project.Clips is not null,
                    form.When(() => Is(BinJointKind.Clips), form.Row(form.Length("Clip length", () => Joint.Length, v => Set(Joint with { Length = v })), form.Length("Reach into bins", () => Joint.Reach, v => Set(Joint with { Reach = v }))),
                        form.Caption("For neighbors of equal height. Clips stand above the rims, so leave room below the top of the drawer.")),
                    form.When(() => Is(BinJointKind.Magnets), JointFields.Magnets(form, () => (Joint.MagnetDiameter, Joint.MagnetThickness), (d, t) => Set(Joint with { MagnetDiameter = d, MagnetThickness = t })),
                        JointFields.FlatWall(form, () => Joint.IsFlat, on => Set(Joint with { IsFlat = on }), () => Joint.JointWall, v => Set(Joint with { JointWall = v }), "It grows to the inside, since the drawer sets the outside", () => null),
                        form.Check("On all sides, even without a neighbor", () => Joint.HasMagnetsAllAround, on => Set(Joint with { HasMagnetsAllAround = on }), "Walls that face the drawer get magnets too, which hold on to a steel drawer or to magnets in it")),
                    form.When(() => Is(BinJointKind.Keys), form.Length("Slot depth", () => Joint.SlotDepth, v => Set(Joint with { SlotDepth = v }), tip: "From the rim downwards")),
                    form.When(() => Is(BinJointKind.Screws), form.Length("Screw diameter", () => Joint.Screw, v => Set(Joint with { Screw = v }), .5, "3 mm for M3. Print kits list the lengths to buy.")),
                    form.When(() => Joint.HasRail || Is(BinJointKind.Keys) || Is(BinJointKind.Magnets), form.Length("Clearance", () => Joint.Play, v => Set(Joint with { Play = v }), .05, "Gap in the joint. Use more if printed parts stick.")),
                    form.When(() => Is(BinJointKind.RailClick), form.Caption(JointFields.RailClickNote)),
                    form.When(() => Joint.HasRail, form.Caption("A rail at the right side or the back slides into the wall of the next bin from above. Put the bins in from the right to the left, and from the back to the front.")),
                    form.When(() => Is(BinJointKind.Keys), form.Caption("Push a key into both slots from above. It ends below the rims, so nothing stands out.")),
                    form.When(() => Is(BinJointKind.Magnets), form.Caption("Glue the magnets in. All those at right sides and backs must show the same pole, and the others the other one. A small gap between the bins holds best.")),
                    count)),
            HookFields.Section(form, () => Session.Active.SelectedBin?.Hooks ?? new(), v => Run(new SetHooks(v)), v =>
            {
                if (Session.Active.SelectedBin is not { } bin) return "Select a bin first.";
                var tried = bin.Clone();
                tried.Hooks = v;
                return Conflicts.Hooks(tried, Project, bin);
            }, form.When(() => Session.Active.SelectedBin?.Hooks is not null, form.Caption("For the selected bins. Hooks go over the wall of the drawer, or hang a bin elsewhere, as the other mountings do."), form.Button("Same mounting on all bins", () => Run(new SetHooks(Session.Active.SelectedBin?.Hooks, AllBins: true))))),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Project.Printer.Width, v => Run(new SetPrinter(Project.Printer with { Width = v }))), form.Length("Depth", () => Project.Printer.Depth, v => Run(new SetPrinter(Project.Printer with { Depth = v })))),
                form.Length("Print height", () => Project.Printer.Height, v => Run(new SetPrinter(Project.Printer with { Height = v }))),
                form.Caption("Bins that do not fit are reported above the preview."))));
    }

    WallClips Joint => Project.Clips ?? new();
    void Set(WallClips joint) => Run(new SetClips(joint));

    protected override void Show(OrganizerDocument document, bool force)
    {
        form.Refresh();
        if (Project.Clips is null) return;
        if (BinJoints.Magnets(Project) is > 0 and var magnets)
        {
            count.Text = $"{magnets} magnets are needed for all bins.";
            return;
        }
        int places = ClipPlaces.Find(Project).Count;
        count.Text = places > 0 ? $"{places} joints, wherever neighbors share enough of a straight wall." : "There is no place for a joint. Neighbors must share a straight wall with nothing in the way.";
    }
}
