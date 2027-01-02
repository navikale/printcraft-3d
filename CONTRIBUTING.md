# Contributing

Bug reports, ideas and pull requests are welcome. Report bugs and ideas as [issues](https://github.com/navikale/printcraft-3d/issues).

## Send a change

1. Fork the repository and make a branch in your fork.
2. Make the change, and run the tests of the tools it concerns.
3. Open a pull request to `main`. All tests run on it, after a maintainer has allowed them to.
4. A maintainer reviews and merges it. The maintainers are in [CODEOWNERS](.github/CODEOWNERS).

You may also extend the app in your own fork, or [write a tool](docs/building-tools.md) and share it without a pull request. The [license](LICENSE) allows both. Report security problems [privately](SECURITY.md).

## Build

You need Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet run --project Presentation/Wpf/PrintCraft3D.Wpf   # start the app
dotnet test Tests/PrintCraft3D.Brackets.Tests            # test one tool
dotnet build solutions/PrintCraft-3D.HoseAdapters.sln     # build one tool without the others
dotnet test PrintCraft-3D.sln                             # test everything, which takes a while
```

## Before a pull request

- Read the rules for all tools in [Common features](docs/common-features.md). Use the common joints, mountings, lids and patterns instead of similar new ones.
- Parts print without supports, or a note says which do not.
- What does not fit is reported in a note. Nothing disappears silently.
- Files of earlier versions still open.
- Add tests for new shapes: they are closed, parts do not reach into each other, and joints slide in and hold.
- Add a line to the changelog: that of the tool in [tools](tools), or [CHANGELOG.md](CHANGELOG.md) for the app and its shared parts.

[Build your own tool](docs/building-tools.md) explains the structure of a tool, and [Architecture](docs/architecture.md) the projects.

## Make a release

Only the owner of the repository can push version tags. GitHub builds the downloads of a tag and publishes them.

**A tool** comes out by itself:

1. Raise `Version` in `tools/HoseAdapters.props`, and describe it in `tools/HoseAdapters.md`.
2. If the tool uses something new in `PrintCraft3D.Core` or the SDK, set `MinimumAppVersion` to the version of the app that has it. That one has to be released first.
3. Merge it, and push a tag with the name of the tool and its version, such as `hose-adapters-v1.1.0`.

The tool is built with the core of its `MinimumAppVersion`, so the build fails if that is too low. Apps find it under **Tools > Manage tools**.

**The app** with all its tools:

1. Set the version in `Directory.Build.props`, and describe it in `CHANGELOG.md`.
2. Merge it, and push a tag with that version, such as `v1.2.0`.

`build/release.ps1` makes the files of the app in `dist` on your computer, and `build/release.ps1 -Tool HoseAdapters` those of a tool.
