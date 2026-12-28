# AnWa-Pipe

**English** | [Deutsch](README.de.md)

AnWa-Pipe is a Windows desktop tool in development for designing the PVC-U pipework of a swimming pool. It is meant to plan the technical room in 3D and to produce exact cut lengths, a priced bill of materials, construction drawings and exploded views.

## Status

Parts library (milestone M2). The application shows 26 parts in 3D with article numbers, prices, shop links and dimensions, and marks dimensions that are not confirmed. A fixed example pipe run shows the calculated cut lengths and an exploded drawing with a parts list as PDF. Planning your own pipework is not possible yet.

## Installation

The MSI `AnWaPipe-Setup-X.Y.Z.msi` installs the application for all users into `C:\Program Files\AnWa-Pipe`. It contains .NET. A newer version replaces the installed one, and settings are kept. [SolidCraft](https://github.com/tangency-labs/solidcraft) is only needed to create drawings.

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
