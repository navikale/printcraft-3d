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
dotnet test PrintCraft-3D.sln                             # test everything, which takes a while
```

## Before a pull request

- Read the rules for all tools in [Common features](docs/common-features.md). Use the common joints, mountings, lids and patterns instead of similar new ones.
- Parts print without supports, or a note says which do not.
- What does not fit is reported in a note. Nothing disappears silently.
- Files of earlier versions still open.
- Add tests for new shapes: they are closed, parts do not reach into each other, and joints slide in and hold.
- Add a line to [CHANGELOG.md](CHANGELOG.md).

[Build your own tool](docs/building-tools.md) explains the structure of a tool, and [Architecture](docs/architecture.md) the projects.

## Make a release

Only the owner of the repository can push version tags.

1. Set the version in `Directory.Build.props`, and describe it in `CHANGELOG.md`.
2. Push a tag with that version, such as `v1.1.0`. GitHub builds the downloads and publishes them.

`build/release.ps1 -Version 1.1.0` makes the same files in `dist` on your computer.
