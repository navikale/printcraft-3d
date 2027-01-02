# Build your own tool

A tool is a .NET 8 DLL with a class that implements `IToolPlugin`. The app finds it in its `Plugins` folder, or adds it while running. All ten built-in tools are made this way, and the app has no reference to any of them.

- [Your first tool](#your-first-tool)
- [Contracts](#contracts)
- [Shapes](#shapes)
- [A full tool with documents and undo](#a-full-tool-with-documents-and-undo)
- [Common features](#common-features)
- [Tests](#tests)
- [Share your tool](#share-your-tool)
- [If it does not load](#if-it-does-not-load)

## Your first tool

You need Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). `SpacerTool` is a complete small tool that you can copy. It asks for three numbers and saves a spacer as an STL file.

**With the source code of PrintCraft-3D**, it is in `examples/SpacerTool`:

```powershell
dotnet build examples/SpacerTool -c Release
```

**Without it**, download `PrintCraft-3D-SDK.zip` from the latest release and unpack it. The same example is inside:

```powershell
cd PrintCraft-3D-SDK/SpacerTool
dotnet build -c Release -p:PrintCraft3DSdk=C:\path\to\PrintCraft-3D-SDK
```

Then open **Tools > Manage tools** in the app, choose **Add from file**, and pick `Example.Spacer.dll` in `bin\Release\net8.0-windows`. The tool appears in the strip at the left at once.

To change it: build again and add the file again. The app replaces the running copy.

The project file has three things that matter:

```xml
<PropertyGroup>
  <TargetFramework>net8.0-windows</TargetFramework>
  <AssemblyName>Example.Spacer</AssemblyName>
  <UseWPF>true</UseWPF>
</PropertyGroup>
<ItemGroup>
  <!-- The app supplies these, so do not copy them: Private="false" -->
  <Reference Include="PrintCraft3D.Sdk" HintPath="...\PrintCraft3D.Sdk.dll" Private="false" />
  <Reference Include="PrintCraft3D.Core" HintPath="...\PrintCraft3D.Core.dll" Private="false" />
</ItemGroup>
```

And this is the smallest possible tool:

```csharp
using System.Windows;
using System.Windows.Controls;
using PrintCraft3D;

public sealed class HelloTool : IToolPlugin
{
    public string Id => "yourname.hello";
    public string Name => "Hello";
    public string Version => "1.0.0";
    public FrameworkElement CreateView() => new TextBlock { Text = "Hello" };
}
```

## Contracts

Begin with `IToolPlugin` and add the others when you need them.

| Contract | Implemented by | What you get |
| --- | --- | --- |
| `IToolPlugin` | plugin | A view, a name and a version. Also `Description`, `Icon` and `FileExtensions`. |
| `IWorkspaceToolPlugin` | plugin | `CreateWorkspace()`, for a tool that has state to save when it closes. |
| `IToolWorkspace` | workspace | The view, a part of the toolbar, a title, and `Close()`. |
| `IDockedWorkspace` | workspace | Docked panels (`ToolPane`), menu entries, the status bar and shortcut keys. |
| `IDocumentWorkspace` | workspace | Tabs, and opening of files with your extensions. |
| `IUnitPreferenceAwareTool` | view | A call when the user switches between millimeters and inches. |

- **Id**: unique and never changed, since settings are remembered by it. Begin it with your name.
- **Icon**: path data in a 24 by 24 square, as in SVG.
- **`Close()`** must save the state, stop timers and drop subscriptions to static events. The app keeps running after a tool is removed.
- **Look**: standard WPF controls follow the theme of the app. Named styles such as `PrimaryButton`, `Card` and `FieldLabel` are in `Theme.xaml`. Use `SetResourceReference` or `DynamicResource`, so that they change with the theme.

## Shapes

`PrintCraft3D.Core` has what is needed to make printable solids, without any user interface.

| Class | For |
| --- | --- |
| `TriangleMesh` | Points and triangles of a part. |
| `Solids` | `Prism`, `Loft`, `Sweep`, `Lathe`, `Bevelled` and others. Solids of one part may reach into each other: slicers join them. |
| `Outlines`, `Shapes`, `Polygons` | 2D outlines as `List<(double X, double Y)>`. |
| `StlWriter`, `ThreeMfWriter`, `DxfWriter` | Files. |

```csharp
var mesh = new TriangleMesh();
Solids.Prism(mesh, Shapes.Circle(0, 0, 6), new[] { Shapes.Circle(0, 0, 2.15) }, (x, y, z) => new(x, y, z), from: 0, to: 8);
using var file = File.Create("spacer.stl");
StlWriter.Write(file, "Spacer", new[] { new MeshPart("Spacer", mesh, 0, 0) });
```

Units are millimeters, and Z is up. A `place` function must keep the orientation: its three arguments are right-handed axes.

## A full tool with documents and undo

The built-in tools share one structure. `PrintCraft3D.Frames.Core` and `PrintCraft3D.Frames.Wpf` are the smallest ones to copy.

```text
PrintCraft3D.YourTool.Core/          plain net8.0, no user interface
  Domain/                          immutable records of a project, ProjectLimits, Conflicts, JSON
  Geometry/                        layout, meshes and the finished model
  Editing/                         document and session
  Features/                        one folder per feature: commands and their handlers
  YourToolModule.cs                puts it all together
Presentation/Wpf/PrintCraft3D.YourTool.Wpf/
  YourToolPlugin.cs                name, icon, file extension
  YourToolWorkspace.cs             panels, menus, tabs
  Views/                           settings panels and 3D preview
Tests/PrintCraft3D.YourTool.Tests/
```

How a change travels:

1. A panel sends a command, such as `session.Execute(new ChangeFrame(...))`.
2. The `CommandDispatcher` finds its handler, which returns an `Applied` or `Rejected` result.
3. The project is brought within `ProjectLimits`, and the step can be undone and is saved.
4. The session raises `Changed`, and the preview builds the model again in the background.

To make a new tool in this repository:

1. Copy the Core, Wpf and Tests projects of a similar tool and rename them. The Wpf project sets `AssemblyName` to `PrintCraft3D.YourTool`.
2. Add them with `dotnet sln PrintCraft-3D.sln add ...`.
3. Add both DLLs as `BundledPlugin` in `Presentation/Wpf/PrintCraft3D.Wpf/PrintCraft3D.Wpf.csproj`, to have the tool built and released with the app.
4. Add the test project to the list in `.github/workflows/ci.yml`.
5. Add `tools/YourTool.props` with its name, version and the oldest version of the app that it runs in, and `tools/YourTool.md` with its changelog.

Release downloads need no change: the script makes one for every tool in the `Plugins` folder. A tool can also come out by itself, as [Contributing](../CONTRIBUTING.md#make-a-release) explains.

## Common features

Tools in this repository share their joints, mountings, lids, patterns, knobs, labels and inserts, so that parts of different tools fit and look alike. The table in [Common features](common-features.md) lists them with their classes. In short:

- Use what is there. For a mounting, that is one line in the panel, `HookFields.Section(...)`, and `WallHook` for the geometry.
- Grey out a choice that does not work, and give the reason. Do not hide it.
- Something new that other tools could use belongs in `PrintCraft3D.Core` or `Presentation/Wpf/Shared`.

Views in `Presentation/Wpf/Shared` are compiled into each tool, and are not part of the SDK. A tool outside of this repository can copy those files, under the MIT license.

## Tests

Tests check the shapes themselves. The helpers are in `Tests/PrintCraft3D.StackableBins.Tests`:

- `MeshCheck.AssertPrintable`: the mesh is closed and its solids hang together.
- `Probe.Interference`: how far two parts reach into each other.
- `Overhang.Of` in the tests of the brackets: finds material that nothing below carries.

```powershell
dotnet test Tests/PrintCraft3D.Brackets.Tests
```

## Share your tool

Put your DLL, and any DLL of your own that it needs, into one ZIP file. Leave out `PrintCraft3D.Sdk.dll` and `PrintCraft3D.Core.dll`. Users unpack it and add the DLL with **Add tool from file**; the app copies the DLLs beside it that the tool needs.

If your tool uses something that came with a certain version of the app, say so in its project file. Older apps then refuse it with a clear message, and keep the version that they have:

```xml
<ItemGroup>
  <AssemblyMetadata Include="PrintCraft3D.MinimumApp" Value="1.2.0" />
</ItemGroup>
```

Later versions of the app run your tool without a new build, until the first number of the version changes: the core and the SDK gain things, but do not lose or change them.

## If it does not load

**Tools** shows the reason below the name of the tool.

| Problem | Likely reason |
| --- | --- |
| It is not in the list | The class is not public, is abstract or has no constructor without parameters. Or the DLL was built without a reference to `PrintCraft3D.Sdk`. |
| "Another loaded tool has the same ID" | Two tools with one `Id`, often an old copy under another file name. |
| "It needs PrintCraft-3D … or later" | The tool is newer than the app. Update the app. |
| A type or method is missing | It was built against a newer version of the SDK. Update the app, or build it again. |
| Two types with the same name do not match | A copy of `PrintCraft3D.Core.dll` or `PrintCraft3D.Sdk.dll` was built in. Set `Private="false"`. |
| "Add from file" refuses an unpacked download | Windows blocks files from the internet. Open **Properties** of the ZIP file, tick **Unblock**, and unpack it again. |

WPF keeps a reference to every assembly it has seen, so the code of a removed tool can stay in memory until the app exits.
