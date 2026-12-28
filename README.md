# AnWa-Pipe

**English** | [Deutsch](README.de.md)

AnWa-Pipe is a Windows desktop tool in development for designing the PVC-U pipework of a swimming pool. It is meant to plan the technical room in 3D and to produce exact cut lengths, a priced bill of materials, construction drawings and exploded views.

## Status

Planning of the technical room (milestone M3). A room with doors and placeholder devices is planned in 3D and in views from above, the front and the right. Pipe runs between connections get a proposed course that can be moved with the mouse; elbows, tees and thread adapters are placed automatically, and every pipe shows its cut length. The parts library contains 26 parts in 3D with article numbers, prices, shop links and dimensions, and marks dimensions that are not confirmed.

Not included yet: a priced bill of materials, a cutting list and drawings of your own plans. Only 50 mm pipes are planned. Dimensions of devices are assumptions until they are replaced, so do not cut pipes with the calculated lengths before you have measured samples.

## Installation

The MSI `AnWaPipe-Setup-X.Y.Z.msi` from the [releases](https://github.com/anwa/AnWa-Pipe/releases) installs the application for all users into `C:\Program Files\AnWa-Pipe`. It contains .NET. A newer version replaces the installed one, and settings are kept. [SolidCraft](https://github.com/tangency-labs/solidcraft) is only needed to create drawings.

## Build

Requirements: Windows, .NET 11 SDK and the local package feed of the AnWa-Soft design library (see `nuget.config`). Drawings also need [SolidCraft](https://github.com/tangency-labs/solidcraft) in its default installation folder.

```text
dotnet build
dotnet run --project src/AnWaPipe.App
pwsh tools/Build-Installer.ps1
```

The last command writes the installer to `dist\installer`, see [Deployment](docs/DEPLOYMENT.md).

## Documents

The planning documents are in German:

- [Concept](docs/CONCEPT.md): scope, workflow, tolerances, technology and milestones
- [Parts survey](docs/PARTS_SURVEY.md): parts with article numbers, prices, dimensions and links, and the selection for the first library

## Languages

The application is available in German (primary) and English. The language and the light or dark theme are changed in the settings, without a restart.

## License

[MIT](LICENSE). Third-party software is listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
