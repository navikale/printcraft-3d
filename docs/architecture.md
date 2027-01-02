# Architecture

## Projects

Dependencies point downwards only: a tool refers to the SDK and the core, never to another tool or to the app. The Core projects target plain `net8.0` and contain no UI code.

| Project | Contents |
| --- | --- |
| `PrintCraft3D.Core/` | Shared by all tools: command pipeline, undo history, units and preferences, geometry, mesh writers, plugin catalog. |
| `PrintCraft3D.DrawerOrganizer.Core/` | The drawer organizer itself: domain, layout rules, geometry, editing session, and one folder per feature in `Features/`. |
| `Presentation/Wpf/PrintCraft3D.Wpf/` | The WPF app: window, menus, docking of panels, themes, Tools panel. It has no reference to any tool. Builds `PrintCraft-3D.exe`. |
| `Presentation/Wpf/PrintCraft3D.DrawerOrganizer.Wpf/` | WPF views and settings panels of the drawer organizer, and adapters in `Infrastructure/`. Builds the plugin `PrintCraft3D.DrawerOrganizer.dll`. |
| `Presentation/Wpf/PrintCraft3D.Sdk/` | WPF plugin contracts, docked panels, menu entries, and the themed message dialog. |
| `PrintCraft3D.StackableBins.Core/` | The stackable bins tool: domain, geometry, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.StackableBins.Wpf/` | Its WPF views. Builds the plugin `PrintCraft3D.StackableBins.dll`. |
| `PrintCraft3D.Canisters.Core/` | The canister and tray tool: domain, geometry, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.Canisters.Wpf/` | Its WPF views. Builds the plugin `PrintCraft3D.Canisters.dll`. |
| `PrintCraft3D.HingedBoxes.Core/` | The hinged box tool: domain, geometry, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.HingedBoxes.Wpf/` | Its WPF views. Builds the plugin `PrintCraft3D.HingedBoxes.dll`. |
| `PrintCraft3D.Frames.Core/` | The frame tool: domain, geometry, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.Frames.Wpf/` | Its WPF views. Builds the plugin `PrintCraft3D.Frames.dll`. |
| `PrintCraft3D.TiltBins.Core/` | The tool for tilt-out bins: domain, geometry, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.TiltBins.Wpf/` | Its WPF views. Builds the plugin `PrintCraft3D.TiltBins.dll`. |
| `PrintCraft3D.Brackets.Core/` | The tool for brackets and holders: domain, geometry, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.Brackets.Wpf/` | Its WPF views. Builds the plugin `PrintCraft3D.Brackets.dll`. |
| `PrintCraft3D.ElectronicsCases.Core/` | The tool for cases of circuit boards: domain with the known boards, geometry, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.ElectronicsCases.Wpf/` | Its WPF views. Builds the plugin `PrintCraft3D.ElectronicsCases.dll`. |
| `PrintCraft3D.HoseAdapters.Core/` | The tool for hose and pipe adapters: domain with the known threads, geometry, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.HoseAdapters.Wpf/` | Its WPF views. Builds the plugin `PrintCraft3D.HoseAdapters.dll`. |
| `PrintCraft3D.WoodworkingJigs.Core/` | The tool for jigs: domain, layout of plates, holes and router templates, geometry, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.WoodworkingJigs.Wpf/` | Its WPF views. Builds the plugin `PrintCraft3D.WoodworkingJigs.dll`. |
| `PrintCraft3D.ShapeTracer.Core/` | The shape tracer: finding paper and tools in photos, fitting of shapes, editing session, features. |
| `Presentation/Wpf/PrintCraft3D.ShapeTracer.Wpf/` | Its WPF views and the reading of photos. Builds the plugin `PrintCraft3D.ShapeTracer.dll`. |
| `tools/` | Name, version, least version of the app and changelog of each tool. Both DLLs of a tool are built with it. |
| `solutions/` | A solution for a single tool, with its projects, the core and the SDK. `PrintCraft-3D.sln` has everything. |
| `docs/common-features.md` | Rules for all tools: the common features that each of them uses, instead of similar ones of its own. |
| `Presentation/Wpf/Shared/` | Views of the common features and other helpers. Each tool compiles them for itself. |
| `Tests/PrintCraft3D.Canisters.Tests/` | Tests that joints close, hold and open, that parts are printable and fit, and of the session. |
| `Tests/PrintCraft3D.Frames.Tests/` | Tests that contents fit into frames, that parts do not run into each other and are printable, and of the session. |
| `Tests/PrintCraft3D.HingedBoxes.Tests/` | Tests that boxes open, close and hold, that inserts fit, that parts are printable, and of the session. |
| `Tests/PrintCraft3D.TiltBins.Tests/` | Tests that bins slide in, turn freely and stop, that units lock onto each other, that parts are printable, and of the session. |
| `Tests/PrintCraft3D.Brackets.Tests/` | Tests that every holder goes with every mounting or tells why not, that parts print without supports, that screws can be reached, and of the session. |
| `Tests/PrintCraft3D.ElectronicsCases.Tests/` | Tests that boards go into their cases and reach the openings, that lids close, that every mounting works or tells why not, that parts are printable, and of the session. |
| `Tests/PrintCraft3D.HoseAdapters.Tests/` | Tests that ends fit what was measured, that threads go into each other and hold, that every end goes with every other without supports, and of the session. |
| `Tests/PrintCraft3D.WoodworkingJigs.Tests/` | Tests that holes are where they were asked for, that templates give the cut that was typed, that long jigs are cut into closed pieces, and of the session. |
| `Tests/PrintCraft3D.ShapeTracer.Tests/` | Tests that things in made-up photos get their true size, that cutouts are printable and fit other tools, and of the session. |
| `Tests/PrintCraft3D.StackableBins.Tests/` | Tests that bins are printable and fit each other, and of the session. |
| `Tests/PrintCraft3D.DrawerOrganizer.Tests/` | Tests of outlines, layouts, meshes and outline import. Run them with `dotnet test`. |

`Theme.xaml` in the WPF app holds type, control sizes, and motion for the app and all tools. The colors are in one file per theme in `Themes/`, all with the same keys. Refer to them with `DynamicResource` or `SetResourceReference`, so they change with the theme. The theme is loaded after `Theme.xaml`, so it can also replace the shapes there, such as `ControlRadius` or `CheckBoxTemplate`; `Gothic.xaml` does. To add a theme, add its file and list it in `AppThemes`. `Accents` gives `Accent`, `AccentSurface` and the other keys that show the accent the hue that is chosen under **View > Accent color**, and keeps their brightness. List keys that do so in one theme only as `Tinted` in `AppThemes`.

## Extending the drawer organizer

Everything below is registered in `DrawerOrganizerModule`, the only place that knows every slice.

- **Feature**: add a folder under `Features/` with a command, its `ICommandHandler`, and an `IFeature` that registers them, then list the feature in the module. Undo, normalizing, and autosave come from the pipeline.
- **Export format**: implement `IProjectExporter` and add it to `Exporters`. The File menu entry is generated from its `ExportFormat`.
- **Bin or drawer shape**: add a `ShapeKind`, its outline in `FootprintShape`, and its name in `ShapePanel`. Layout, meshes and exports work from the outline.
- **Resize mode or bin structure**: implement `IBinResizer` or `IBinMesher`.
- **Rule around every command** (logging, validation): implement `ICommandBehavior`.

## Another user interface

Add its projects in a folder next to `Wpf`, for example `Presentation/Avalonia/`. Nothing in the Core projects or in `Presentation/Wpf` has to change. Reference `PrintCraft3D.DrawerOrganizer.Core`, create a `DrawerOrganizerModule` with a `DrawerOrganizerPorts`, and drive `module.Session`: call `Execute`, the `Begin…`/`Continue…`/`CompleteGesture` methods, and redraw on its events. The ports to supply are `IUserInteraction` (messages and questions) and `IRegionOperations` (2D polygon booleans). The current `IRegionOperations` adapter uses WPF geometry, so a non-Windows UI needs its own, for example over a polygon clipping library.
