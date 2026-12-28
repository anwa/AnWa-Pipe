# AnWa-Pipe

**English** | [Deutsch](README.de.md)

AnWa-Pipe is a Windows desktop tool in development for designing the PVC-U pipework of a swimming pool. It is meant to plan the technical room in 3D and to produce exact cut lengths, a priced bill of materials, construction drawings and exploded views.

## Status

Planning, cutting, purchasing, drawings, the pool side, water flow and checks (milestone M7). A room with doors and placeholder devices is planned in 3D and in views from above, the front and the right. Pipe runs between connections get a proposed course that can be moved with the mouse; elbows, tees and thread adapters are placed automatically, and every pipe shows its cut length. A corner can have two 45° elbows instead of one 90° elbow. The parts library contains 26 parts in 3D with article numbers, prices, shop links and dimensions, and marks dimensions that are not confirmed.

A rectangular or round pool beside the room has a skimmer, inlets and floor drains in its walls and floor. Runs of flexible hose keep their bend radius, are glued or clamped, and pass the room wall through a wall passage.

With the curve of the pump, the tool calculates the flow, the velocity and the loss of head in every pipe run. Hints name collisions, too little free space for maintenance, missing valves and unions, an unusual order of the devices and too fast water. Ball valves, a bypass, an electrode holder with dosing point and the connection of all inlets are added with one click.

The page for cutting and shopping lists every piece with its length and place, distributes the pieces over the available pipe lengths at the lowest price, marks pieces to measure on site, and creates a priced shopping list as PDF, Excel or CSV. Measured dimensions of your own parts replace the values of the shop.

The page for drawings creates A3 sheets of the plan as PDF: an overview, dimensioned views of the devices and pipes, and an exploded view with parts list for every pipe run. The 3D model can be saved as STEP and SolidCraft file.

The flow is an estimate with usual loss coefficients; compare it with a pressure gauge or flow meter. The checks do not replace a specialist. Only 50 mm pipes and hoses are planned. Dimensions of devices and some parts are assumptions, so do not cut pipes that are marked as not confirmed before you have measured samples.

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
