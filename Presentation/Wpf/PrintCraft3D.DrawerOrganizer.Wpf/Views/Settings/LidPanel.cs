using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Lids;
using PrintCraft3D.Geometry;
using PrintCraft3D.ToolViews;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>The lid of the selected bins.</summary>
sealed class LidPanel : SettingsPanel
{
    readonly SettingsForm form;

    public LidPanel(FrameworkElement root, DrawerSession session, IUnitPreferences units) : base(root, session, units)
    {
        form = new(units);
        View = Sections.Pane(InsertPanel.Picker(form, session),
            form.Section("Lid",
                form.Check("With a lid", () => Lid is not null, on => Run(new SetLid(on ? new() : null)), "Lies on the rim. A ridge below it keeps it in place."),
                form.When(() => Lid is not null, form.Length("Lid thickness", () => Lid?.Thickness ?? 0, v => Set(l => l with { Thickness = v }), .2),
                    LidFields.Hinge(form, () => Lid?.Hinge ?? default, v => Set(l => l with { Hinge = v, Flip = l.Flip with { IsUsed = false }, Finish = FlipDesign.Labelled(l.Finish, false) }), side => Session.Active.SelectedBin is { } bin ? Conflicts.Hinge(bin, Project, side) : null,
                        () => Lid?.Flip ?? new(), v => Set(l => l with { Flip = v, Finish = FlipDesign.Labelled(l.Finish, v.IsUsed) }), () => Session.Active.SelectedBin is { } bin ? Conflicts.Flip(bin, Project) : null),
                    form.When(() => Lid?.Hinge is not (null or HingeSide.None), form.Caption("The hinge stays within the bin and takes a strip of its opening, so neighbors can stand close. Put the pins into the lid, and push both into the grooves from above.")),
                    form.When(() => Lid?.Hinge is not (null or HingeSide.None), LidFields.Latch(form, () => Lid?.Latch ?? new(), v => Set(l => l with { Latch = v }), kind => Session.Active.SelectedBin is { } bin ? Conflicts.Latch(bin, Project, kind) : null),
                        form.Caption("Snap ridges and magnets stay within the bin. Spring arms and levers stand out from it, so leave room between this side and its neighbor or the drawer.")),
                    form.Caption("The lid lies on top of the bin, so leave room for it below the top of the drawer. The opening is a hole for the finger."))),
            form.When(() => Lid is not null, form.Section(JointNames.Lid,
                    form.Choice("Lid and bin", () => Lid?.Hold ?? default, v => Set(l => l with { Hold = v }), (LidHold.Loose, "Loose, held by its weight"), (LidHold.PressFit, "Press fit, held by small ribs"))),
                LidFields.Cards(form, () => Lid?.Finish ?? new(), v => Set(l => l with { Finish = v })),
                form.Section("All bins", form.Button("Same lid on all bins", () => Run(new SetLid(Lid, AllBins: true))))));
    }

    public StackPanel View { get; }
    BinLid? Lid => Session.Active.SelectedBin?.Lid;
    void Set(Func<BinLid, BinLid> change) => Run(new SetLid(change(Lid ?? new())));
    protected override void Show(OrganizerDocument document, bool force) => form.Refresh();
}
