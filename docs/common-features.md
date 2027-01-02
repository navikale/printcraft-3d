# PrintCraft-3D: rules for all tools

## Common features come first

**Every tool, old or new, uses the common features below. Do not invent a similar option with other names, choices or geometry.** Before adding a setting, look for it here and in `PrintCraft3D.Core/Geometry` and `Presentation/Wpf/Shared`.

| Feature | Core | Settings |
| --- | --- | --- |
| Joint - stacked: loose, rail, rail that clicks, keys, magnets, snap, spring arms, levers, pin | `JointNames`, `SideLink` for play and magnets | a choice with the names of `JointNames` |
| Joint - sides: rail, rail that clicks, keys, magnets (also in a flat wall), screws, clips; left and right, or one side | `SideLink`, `SideRail`, `SideJoint` | `JointFields.SideBySide` |
| Pieces of a part that is too large for the printer: no joint, rail, rail that clicks, keys, magnets | `SeamJoint`, `MeshCut.Within`, `SideLink` for play and magnets | `JointFields.Pieces` |
| Mounting: hooks, keyholes, magnets, screw plates (vertical, horizontal), pegboard (1/4 in, 3/16 in, IKEA SKÅDIS, steel wall, own sizes; curled pegs, hooks, straight pegs, bolts; rows and lean), French cleat | `HookDesign`, `WallHook`, `PegHanger` | `HookFields.Section` |
| Lid: hinges, flip lids, latches | `LidHinge`, `FlipLid`, `LidLatch` | `LidFields.Hinge`, `LidFields.Latch`, `LidFields.NameOf` |
| Top of a lid or a cabinet, edge, seal | `LidFinish`, `LidPlate`, `LidEdge` | `LidFields.Top`, `LidFields.Cards` |
| Wall patterns | `WallPattern`, `WallRelief` | `PatternFields`, with `PatternFields.Holes` for walls with holes |
| Clip for a DIN rail of 35 mm | `DinClip`, `WallHook.Sections` | an extra entry of `HookFields.Section`, "DIN rail of 35 mm, clip" |
| Screw threads | `ScrewThread` | own fields of each tool |
| Grips to turn or pull something | `Relief.Grip` | `LidFields.Grips` |
| Knobs and handles on a front | `DrawerKnob`, `Knobs` | `KnobFields` |
| Labels: insert, raised text, loose letters | `LabelHolder`, `Lettering` | same wording as in the other tools |
| Inserts and what is inside | `InsertDesign`, `InsertBlock` | `InsertCard`, `InsideFields` |
| Ready-made sets, sections, numbers | `Template` of the project or the part: the name of the set that was used | `PresetMenu` (`Mark` and `Show` write that name above the preview), `Sections`, `SettingsForm` |

- All tools list the same choices, in the same order, with the same names. A choice that cannot work with a design is greyed out and says why (a `Conflicts` method that returns the reason). It is not left out or renamed.
- If a tool needs something that only one other tool has, move it to `PrintCraft3D.Core` or `Presentation/Wpf/Shared` and use it from there. Tools do not refer to each other.
- If something is really new, build it as a common feature, offer it in every tool where it makes sense, and add it to the table. What only one tool can have (such as the grip of the tilt-out bins, or the slot rail of the brackets) is an extra entry in the common list.
- Sizes are plain millimeters in all tools, not cells of a grid.

## Parts

- Parts print without supports, or a note tells which do not.
- What is left out because it does not fit is reported in a note. Nothing disappears silently.
- Tests check that parts are printable, that they do not reach into each other, and that joints slide in and hold.
- Files of earlier versions must still open.

## Versions

- Each tool has its version in `tools`. Raise it with every change of the tool, also if only a file in `Presentation/Wpf/Shared` changed that it uses.
- `PrintCraft3D.Core` and the SDK only gain things, so that tools of earlier versions still run. A new parameter of a method is a new overload. `build/compatibility.ps1` checks it.
- A tool that uses something new in the core needs the version of the app that has it: set `MinimumAppVersion`.
