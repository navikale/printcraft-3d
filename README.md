<div align="center">

# PrintCraft-3D

**Design bins, boxes, brackets, cases and adapters for your 3D printer, without learning CAD.**

Pick a ready-made design, type in your sizes, and export parts that print and fit.

[**Download for Windows**](../../releases/latest/download/PrintCraft-3D-win-x64.zip) · [Tools](#tools) · [Install](#install) · [Build your own tool](docs/building-tools.md) · [Report an issue](https://github.com/navikale/printcraft-3d/issues)

![A cabinet with bins that tilt out, in PrintCraft-3D](docs/images/tilt-out-bins.png)

</div>

- **Eleven tools**, for drawers, bins, jars, boxes, frames, cabinets, brackets, electronics, hoses, woodworking and cutouts for your tools.
- **Made for printing.** Parts lie so that they need no supports, or a note says which do. Hinges, latches, rails, clips and pegs are part of the design.
- **Tells you what does not work.** Choices that do not go together are greyed out with the reason, and a note lists what did not fit.
- **3D view that you can edit.** Drag knobs and sizes, look at an exploded view, and see how each part lies on the printer.
- **Exports 3MF and STL**, or a ZIP print kit with a guide and a list of screws and magnets to buy.
- **Extensible.** Every tool is a plugin. Add, remove or write one while the app runs.

## Tools

| | Tool | What it makes | Download |
| --- | --- | --- | --- |
| <img src="docs/images/drawer-organizer.png" width="220" alt="Drawer Organizer"> | **[Drawer Organizer](docs/tools.md#drawer-organizer)** | Bins that fill a drawer of any shape, with dividers, lids and inserts | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-DrawerOrganizer.zip) |
| <img src="docs/images/stackable-bins.png" width="220" alt="Stackable Bins"> | **[Stackable Bins](docs/tools.md#stackable-bins)** | Parts bins, lidded boxes, drawer towers and fold-out toolboxes | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-StackableBins.zip) |
| <img src="docs/images/canisters.png" width="220" alt="Canisters and Trays"> | **[Canisters & Trays](docs/tools.md#canisters--trays)** | Screw-top jars, pen holders, desk organizers and trays | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-Canisters.zip) |
| <img src="docs/images/hinged-boxes.png" width="220" alt="Hinged Boxes"> | **[Hinged Boxes](docs/tools.md#hinged-boxes)** | Rugged boxes with hinges, latches, a gasket and battery inserts | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-HingedBoxes.zip) |
| <img src="docs/images/frames.png" width="220" alt="Frames"> | **[Frames](docs/tools.md#frames)** | Frames for photos, clocks, mirrors, signs and displays | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-Frames.zip) |
| <img src="docs/images/tilt-out-bins.png" width="220" alt="Tilt-Out Bins"> | **[Tilt-Out Bins](docs/tools.md#tilt-out-bins)** | Cabinets with bins that tilt out and lock onto each other | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-TiltBins.zip) |
| <img src="docs/images/brackets.png" width="220" alt="Brackets and Holders"> | **[Brackets and Holders](docs/tools.md#brackets-and-holders)** | Angles, clips, clamps, hooks, motor mounts, DIN rail and pegboard holders | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-Brackets.zip) |
| <img src="docs/images/electronics-cases.png" width="220" alt="Electronics Cases"> | **[Electronics Cases](docs/tools.md#electronics-cases)** | Cases for Raspberry Pi, Arduino, ESP32 and your own boards, with openings, vents and a lid | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-ElectronicsCases.zip) |
| <img src="docs/images/hose-adapters.png" width="220" alt="Hose Adapters"> | **[Hose Adapters](docs/tools.md#hose-adapters)** | Adapters for hoses, pipes, vacuum cleaners, fans, faucets and bottles | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-HoseAdapters.zip) |
| <img src="docs/images/woodworking-jigs.png" width="220" alt="Woodworking Jigs"> | **[Woodworking Jigs](docs/tools.md#woodworking-jigs)** | Drill guides, shelf pins, dowel joints, templates for hinges, handles and routers, pocket holes, holders for glue-ups, and a radius gauge | [ZIP](../../releases/download/woodworking-jigs-v1.0.0/PrintCraft-3D-Tool-WoodworkingJigs.zip) |
| <img src="docs/images/shape-tracer.png" width="220" alt="Shape Tracer"> | **[Shape Tracer](docs/tools.md#shape-tracer)** | Cutouts in the true size of your tools, from a photo on a sheet of paper | [ZIP](../../releases/latest/download/PrintCraft-3D-Tool-ShapeTracer.zip) |

**The app comes with all of them.** The separate downloads are for adding a tool that you removed, or for a newer version of one tool.

They share their parts: the same joints, lids, latches, wall patterns, labels, inserts and [mountings](docs/tools.md#mounting) work in all tools where they make sense, including pegboards with round holes, IKEA SKÅDIS and steel tool walls.

## Install

You need Windows 10 or 11, 64 bit. Nothing else has to be installed.

1. Download **[PrintCraft-3D-win-x64.zip](../../releases/latest/download/PrintCraft-3D-win-x64.zip)**.
2. Open its **Properties**, tick **Unblock** if it is there, and choose OK. Otherwise Windows may block the tools in it.
3. Unpack it to a folder of your own, such as `C:\Users\you\Apps\PrintCraft-3D`, and start `PrintCraft-3D.exe`. Keep the `Plugins` folder next to it.

The app is not signed yet, so Windows may say that it protected your PC. Choose **More info > Run anyway** if you downloaded it here. `SHA256SUMS.txt` in the [release](../../releases/latest) has the checksums.

**Update**: choose **Help > Check for updates** in the app. It downloads the latest release from GitHub, checks it and restarts. Or close the app and unpack the new version over the old one. The app never looks for updates by itself. Your settings are kept in `%APPDATA%\PrintCraft-3D`.
**Uninstall**: delete the folder of the app, and `%APPDATA%\PrintCraft-3D` to remove the settings too.

### Add a tool

Open **Tools > Manage tools** and choose **Show tools on GitHub** to install, upgrade or uninstall tools. They have versions of their own, so new ones need no new app, unless the app says so. Or add one from a file:

1. Download the ZIP file of the tool and **Unblock** it as above.
2. Unpack it. It has two DLLs, such as `PrintCraft3D.Brackets.dll` and `PrintCraft3D.Brackets.Core.dll`. Keep them together.
3. In the app, open **Tools > Manage tools** and choose **Add from file**. Pick the DLL without `Core` in its name.

The tool is ready at once, without a restart. The same panel turns tools off and uninstalls them. Tools run with the rights of the app, so only add those from people you trust.

## First steps

1. Pick a tool in the strip at the left.
2. Choose a ready-made design in the first panel.
3. Change its sizes in the panels, or drag them in the 3D view.
4. Read the notes above the 3D view, and check **Print layout**.
5. Export from the **File** menu and open the file in your slicer.

Print one joint, clip or peg first, and adjust the clearance to your printer. [Using PrintCraft-3D](docs/usage.md) has more, and [`docs/samples`](docs/samples) has projects to open ([ZIP](../../releases/latest/download/PrintCraft-3D-Samples.zip)).

> Printed parts are weaker than metal ones. Test brackets, hooks and mounts with more than they have to carry, and do not trust them with anything that could hurt somebody if it fell. Do not put mains voltage into printed cases, and do not use printed adapters for gas, hot exhaust, drinking water or pressure.

## Build it yourself

With the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows:

```powershell
dotnet run --project Presentation/Wpf/PrintCraft3D.Wpf
```

This makes a standalone app in a folder:

```powershell
dotnet publish Presentation/Wpf/PrintCraft3D.Wpf -p:PublishProfile=Standalone -o <folder>
```

## Extend it

A tool is a .NET DLL with one class, and the [SDK](../../releases/latest/download/PrintCraft-3D-SDK.zip) has everything to write one, with an example that builds. It gets docked panels, tabs, menus and themes from the app, and solids, 3MF and STL from the core.

- [Build your own tool](docs/building-tools.md): from the first class to a full tool with undo
- [Architecture](docs/architecture.md): how the projects depend on each other, and how to extend a built-in tool
- [Contributing](CONTRIBUTING.md) and [changelog](CHANGELOG.md)

## Questions and issues

- **Something does not work, or you have an idea?** [Open an issue on GitHub](https://github.com/navikale/printcraft-3d/issues/new). Attach your project file and say which version of the app you use, if it is about a design.
- **Contact**: Navnath Kale on [LinkedIn](https://www.linkedin.com/in/navikale)

## License

[MIT](LICENSE). What you design with PrintCraft-3D is yours.

IKEA and SKÅDIS are trademarks of Inter IKEA Systems B.V. PrintCraft-3D is not affiliated with it.
