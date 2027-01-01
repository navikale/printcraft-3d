using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Inserts;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.Geometry;
using PrintCraft3D.ToolViews;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>What is inside of the selected bins: partitions, or a loose insert.</summary>
sealed class InsertPanel : SettingsPanel
{
    readonly SettingsForm form;

    public InsertPanel(FrameworkElement root, DrawerSession session, IUnitPreferences units) : base(root, session, units)
    {
        form = new(units);
        View = Sections.Pane(Picker(form, session),
            InsertCard.Create(form, () => Insert, v => Run(new SetInsert(v)), () => Session.Active.SelectedBin is { } bin ? Conflicts.Insert(bin, Project) : null, () => Session.Container,
                new(() => SetInside.Of(Session.Active.SelectedBin), v => Run(new SetInside(v)), v => v == InsideKind.Block && Session.Active.SelectedBin is { } bin ? Conflicts.InsertInstead(bin, Project) : null, new[] { InsideKind.Empty, InsideKind.Fixed, InsideKind.Block }, Dividers()), Session.Inside, () => Project.SelectedBin),
            form.When(() => Insert.IsUsed, form.Section("All bins", form.Button("Same insert in all bins", () => Run(new SetInsert(Insert, AllBins: true))))));
        session.GestureMoved += () => { if (session.Gesture is PartitionDragGesture) Refresh(); };
    }

    public StackPanel View { get; }
    InsertDesign Insert => Session.Active.SelectedBin?.Insert ?? new();
    BinPartition? Divider => Session.Active.SelectedPartition;
    protected override void Show(OrganizerDocument document, bool force) => form.Refresh();

    /// <summary>Begins a panel that belongs to the selected bin.</summary>
    public static Expander Picker(SettingsForm form, DrawerSession session) => form.Card("Selected bin", form.Picker("Selected bin", () => session.Active.Project.Bins.Select(b => b.Name).ToList(), () => session.Active.Project.SelectedBin, index =>
    {
        session.SelectPartition(-1);
        session.SelectBin(index);
    }), form.When(() => session.Active.SelectedBins.Count > 1, form.Status("Changes go to all selected bins.")));

    UIElement[] Dividers()
    {
        List<BinPartition> All() => Session.Active.SelectedBin?.Partitions ?? new();
        int Cells(PartitionOrientation orientation) => 1 + All().Where(p => p.Orientation == orientation).Select(p => Math.Round(p.Offset, 1)).Distinct().Count();
        return new[]
        {
            DividerFields.Grid(form, () => (Cells(PartitionOrientation.Vertical), Cells(PartitionOrientation.Horizontal)), (columns, rows) => Run(new DivideBin(columns, rows)),
                form.Length("Thickness", () => All().FirstOrDefault()?.EffectiveThickness(Project) ?? 0, v => Run(new SetAllPartitions(Thickness: v)), .1),
                form.Length("Height", () => All().FirstOrDefault()?.Height ?? 0, v => Run(new SetAllPartitions(Height: v)), tip: "Above the floor")),
            form.More("Single dividers",
                form.Row(form.Button("Add front-back", () => Run(new AddPartition(PartitionOrientation.Vertical))), form.Button("Add left-right", () => Run(new AddPartition(PartitionOrientation.Horizontal)))),
                form.Picker("Divider", () => All().Select((p, i) => $"{i + 1}  ·  {(p.Orientation == PartitionOrientation.Vertical ? "Front to back" : "Left to right")}  ·  {Units.Format(p.Offset)}").ToList(), () => Session.Active.SelectedPartitionIndex, Session.SelectPartition),
                form.When(() => Divider is null, form.Status("Pick a divider to change it, or drag it in the top view or in 3D.")),
                form.When(() => Divider is not null,
                    form.Row(form.Length("Position", () => Divider?.Offset ?? 0, v => Run(new SetPartitionSize(Offset: v)), tip: "From the inside of the left or front wall"), form.Length("Length", () => Divider?.Length ?? 0, v => Run(new SetPartitionSize(Length: v)))),
                    form.Row(form.Length("Own height", () => Divider?.Height ?? 0, v => Run(new SetPartitionSize(Height: v)), tip: "Above the floor"), form.Length("Own thickness", () => Divider?.EffectiveThickness(Project) ?? 0, v => Run(new SetPartitionSize(Thickness: v)), .1)),
                    form.Choice("Direction", () => Divider?.Orientation ?? default, v => Run(new TurnPartition(v)), (PartitionOrientation.Vertical, "Front to back"), (PartitionOrientation.Horizontal, "Left to right")),
                    form.Button("Delete divider", () => Run(new DeletePartition()), isDangerous: true)))
        };
    }
}
