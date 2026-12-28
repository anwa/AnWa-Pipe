# AnWa-Pipe

**English** | [Deutsch](README.de.md)

AnWa-Pipe is a Windows desktop tool in development for designing the PVC-U pipework of a swimming pool. It is meant to plan the technical room in 3D and to produce exact cut lengths, a priced bill of materials, construction drawings and exploded views.

## Status

Technical proof (milestone M1). The application shows one fixed pipe run with real fittings in 3D, calculates the cut lengths and creates an exploded drawing with a parts list as PDF. Planning your own pipework is not possible yet.

## Build

Requirements: Windows, .NET 11 SDK and the local package feed of the AnWa-Soft design library (see `nuget.config`). Drawings also need [SolidCraft](https://github.com/tangency-labs/solidcraft) in its default installation folder.

```text
dotnet build
dotnet run --project src/AnWaPipe.App
dotnet run --project src/AnWaPipe.App -- --language en
```

## Documents

The planning documents are in German:

- [Concept](docs/CONCEPT.md): scope, workflow, tolerances, technology and milestones
- [Parts survey](docs/PARTS_SURVEY.md): parts with article numbers, prices, dimensions and links, and the selection for the first library

## Languages

The application is available in German (primary) and English.
