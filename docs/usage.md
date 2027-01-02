# Using PrintCraft-3D

![The window of PrintCraft-3D](images/brackets.png)

The window has menus and document tabs at the top, a toolbar below them, panels docked around the 3D view, and a status bar with messages at the bottom.

## From an idea to a print

1. Pick a tool in the strip at the far left, or start a project with **+**.
2. Begin with a ready-made design from the menu in the first panel. Each has a picture.
3. Change sizes in the panels, or drag the knobs and sizes in the 3D view.
4. Read the notes above the 3D view. They tell what did not fit, what to buy, and how to print and assemble it.
5. Look at **Print layout**, which shows how each part lies on the printer.
6. Set the size of your printer in the section **Printer**. Parts that are too large are reported, and some tools cut them into joined pieces.
7. Export from the **File** menu: a 3MF with all parts, one part as STL, or a ZIP print kit with a guide.
8. Look at the file in your slicer before printing. Print one part of a joint or a clip first and adjust the clearance to your printer.

What each tool can do is in [Built-in tools](tools.md).

## Window

- **Views**: every tool has an exploded view, and can show only what is selected.
- **Move things inside**: drag a divider, a group of cells or a wall between compartments in the 3D view to another place, or click it to select it. The plates of a round insert turn around its middle, in steps of 5°. It also works in **Exploded**, for what a lid covers. The free space on both sides of a divider is written beside it. Cells keep their distance from each other and change places where there is no room; Ctrl turns off even steps and Esc cancels. Look into a stack with **Selected only**, **Open lids** or **Open drawers**. **Arrange side by side again** under Insert puts cells back in order.
- **Panels**: panels that share a place have their tabs in the title bar. Drag the title or tab of a panel to the left or right side, or choose the side in its menu. Drag the edge of a panel to resize it. The pin hides a panel at the edge of the window, where a click on its tab slides it out.
- **Conflicts**: options that do not go with the rest of a design are greyed out, with the reason in their tooltip or below them.
- **Sections**: the first panel of every tool holds the whole design: ready-made sets, arrangement, size, shape, walls, joints, base ring and printer. The others belong to the selected item: its own look, its lid and its insert. Click a title to open or close a section. The app remembers which are open. A right-click on a panel, or its menu, has **Expand all** and **Collapse all**.
- **Fields**: names are at the left and values at the right, with the unit in the field. Drag a name to the left or right to change its number, ten times as fast with Shift. Rest the pointer on the ⓘ in a title to read about the section. Short fields share a line, so a wider panel is a shorter one.
- Closed panels come back from the **View** menu, which can also reset the layout. The layout of each tool is remembered.
- **Themes**: choose Midnight, Gothic, Dark or Light under **View > Theme**, or let the app follow Windows. Gothic has raised cards and buttons, and switches in black and blood red, with the same layout as the others. **View > Accent color** gives any theme another color for selections, buttons and marks: red, orange, amber, green, teal, blue, purple, pink, gray, or that of Windows.
- **Version**: **Help > About PrintCraft-3D** shows the version of the app and of its tools, and copies them for a report. **Help > Check for updates** installs the latest release and opens your designs again.

## Files and tabs

The strip on the far left has an icon for each installed tool. The tabs hold the open files of all tools side by side, and selecting one switches to its tool. What was open comes back at the next start.

- **+** starts a new project in any tool or opens files. Files go to the tool that knows their extension; to choose the tool yourself, pick it in the file type list of the dialog.
- Files can also be dropped on the window, or given on the command line.
- Ctrl+N, Ctrl+O, Ctrl+S and Ctrl+W start, open, save and close a file. Ctrl+Z and Ctrl+Y undo and redo. Ctrl+Tab goes to the next tab.

Projects are JSON files, and each tool has its own extension:

| Tool | Extension |
| --- | --- |
| Drawer Organizer | `.scproj` |
| Stackable Bins | `.scstack` |
| Canisters & Trays | `.sccan` |
| Hinged Boxes | `.scbox` |
| Frames | `.scframe` |
| Tilt-Out Bins | `.sctilt` |
| Brackets and Holders | `.scbracket` |
| Electronics Cases | `.sccase` |
| Hose Adapters | `.scadapter` |
| Woodworking Jigs | `.scjig` |
| Shape Tracer | `.sctrace` |

## Add and remove tools

Open **Tools** at the bottom left, or **Tools > Manage tools**, to add, open, upgrade, or uninstall tools without restarting.

- **Show tools on GitHub** looks up the newest version of each tool, which of yours are older, and the tools that you do not have. **Install** and **Upgrade** download a tool and check it first. Tools have versions of their own and come out without a new app. If one needs something that only a newer app has, it says so and offers to update the app.
- **Add from file** copies a DLL, and any private DLLs next to it that it needs, into the `Plugins` folder and loads it. A DLL dropped into that folder is picked up the next time the panel opens.
- **Turn off** closes the tool and keeps it off across restarts. Its open projects come back when you turn it on again.
- **Uninstall** deletes the DLL of the tool, and private DLLs no other tool needs, from the `Plugins` folder. An update of the app does not bring it back.

Tools run with the same rights as the app, so only add tools from people you trust.

## Where settings are kept

Settings, the panel layout and unsaved work are in `%APPDATA%\PrintCraft-3D`. Set the environment variable `PRINTCRAFT3D_DATA` to use another folder, for example on a USB stick.
