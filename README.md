# AnWa-Pipe

**English** | [Deutsch](README.de.md)

AnWa-Pipe is a Windows desktop tool for designing the PVC-U pipework of a swimming pool. It plans the technical room in 3D and produces exact cut lengths, a priced bill of materials, construction drawings and exploded views.

## Status

Planning, cutting, purchasing, drawings, the pool side, water flow, checks and automatic routing (milestone M8), own parts and price updates (milestone M9), a library with devices (milestone M11), building by hand (milestone M12), slanted pipes and clips at the wall (milestone M13), frame pools and devices of certain makers (milestone M14). A room with doors and placeholder devices is planned in 3D and in views from above, the front and the right. Pipe runs between connections get a proposed course that can be moved with the mouse, or are built part by part; elbows, tees and thread adapters are placed automatically, and every pipe shows its cut length. A corner can have two 45° elbows instead of one 90° elbow, and fittings can be turned to any angle. The library contains devices and 26 parts in 3D with article numbers, prices, shop links and dimensions, and marks dimensions that are not confirmed. Own devices and parts are made from a data sheet, with the help of an AI if you like.

A rectangular or round pool beside the room has a skimmer, inlets and floor drains in its walls and floor. Runs of flexible hose keep their bend radius, are glued or clamped, and pass the room wall through a wall passage.

With the curve of the pump, the tool calculates the flow, the velocity and the loss of head in every pipe run. Hints name collisions, too little free space for maintenance, missing valves and unions, an unusual order of the devices and too fast water. Ball valves, a bypass, an electrode holder with dosing point and the connection of all inlets are added with one click.

On request, the tool lays all pipes of the circuit by itself. It compares several variants by price, glued joints and flow, with a 3D preview, and names what it could not connect. No device moves without your choice; the program names small offsets that cost extra elbows. A new pipe run starts as a preview with several courses, and connections snap to guide lines (milestone M10).

The page for cutting and shopping lists every piece with its length and place, distributes the pieces over the available pipe lengths at the lowest price, marks pieces to measure on site, and creates a priced shopping list as PDF, Excel or CSV. Measured dimensions replace the values of the shop.

Parts of other suppliers are added as own parts, and all plans can use them instead of the included ones. Prices can be updated from the product pages of the shop or fixed in a plan.

The page for drawings creates A3 sheets of the plan as PDF: an overview, dimensioned views of the devices and pipes, and an exploded view with parts list for every pipe run. The 3D model can be saved as STEP and SolidCraft file.

The flow is an estimate with usual loss coefficients; compare it with a pressure gauge or flow meter. The checks do not replace a specialist. Only 50 mm pipes and hoses are planned. Dimensions of devices and some parts are assumptions, so do not cut pipes that are marked as not confirmed before you have measured samples.

## Installation

The MSI `AnWaPipe-Setup-X.Y.Z.msi` from the [releases](https://github.com/anwa/AnWa-Pipe/releases) installs the application for all users into `C:\Program Files\AnWa-Pipe`. It contains .NET. A newer version replaces the installed one, and settings are kept. [SolidCraft](https://github.com/tangency-labs/solidcraft) is only needed to create drawings.

## Planning with Claude

AnWa-Pipe contains an MCP server, so that Claude can create, change, compare, check and export plans. The settings show the command that adds it to Claude Code; run it once in a terminal:

```text
claude mcp add --scope user anwa-pipe -- "C:\Program Files\AnWa-Pipe\AnWa-Pipe.exe" --mcp
```

Other programs that support MCP start `AnWa-Pipe.exe` with the argument `--mcp` and talk to it over standard input and output. The server works on plan files (`.anwapipe`). A plan that is open in the window shows the changes at once, and Undo takes them back; save your own changes first, so that Claude sees them. The server changes plan files and writes the lists and drawings you ask for; it uses no network. What Claude reads from a plan is sent to Claude as part of the conversation.

## Build

Requirements: Windows, .NET 11 SDK and the local package feed of the AnWa-Soft design library (see `nuget.config`). Drawings also need [SolidCraft](https://github.com/tangency-labs/solidcraft) in its default installation folder.

```text
dotnet build
dotnet run --project src/AnWaPipe.App
pwsh tools/Build-Installer.ps1
```

The last command writes the installer to `dist\installer`, see [Deployment](docs/DEPLOYMENT.md).

## Documents

- [Manual](docs/manual/manual.en.md): all functions step by step, in the program with F1

The planning documents are in German:

- [Concept](docs/CONCEPT.md): scope, workflow, tolerances, technology and milestones
- [Parts survey](docs/PARTS_SURVEY.md): parts with article numbers, prices, dimensions and links, and the selection for the first library
- [Measuring list](docs/MEASURING_LIST.md): assumed dimensions of the library and where to measure them

## Languages

The application is available in German (primary) and English. The language and the light or dark theme are changed in the settings, without a restart.

## License

[MIT](LICENSE). Third-party software is listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
