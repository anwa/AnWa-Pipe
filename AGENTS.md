# Project Rules

## Inherited Rules

This repository lives in a rule hierarchy. Apply these files in addition to the rules below, in this order of increasing precedence:

| Level | File |
|---|---|
| Global | `../../AGENTS.md` |
| Tools | `../AGENTS.md` |

They define language, Git authority, branches, commit format, versioning principles, documentation style, evidence and the shared tool conventions. This file contains only what is specific to this repository and takes precedence over the inherited files.

If the inherited files are not present, for example in a fresh clone: write code, comments and commit messages in English, never commit secrets, and never push, tag or publish without the user's approval.

## Project

AnWa-Pipe is a Windows desktop tool for planning the PVC-U pipework of a swimming pool. Scope, architecture and milestones are in `docs/CONCEPT.md`, the parts and the open dimensions in `docs/PARTS_SURVEY.md`. Read both before starting work.

- Implement one milestone at a time on its branch. Merge into `main` only when the user confirms the milestone is complete; that merge increases the minor version and is tagged.
- Lengths are in millimetres. Shop dimensions are non-binding: a value that is assumed or doubtful is marked as unconfirmed in the data and shown as such to the user.
- Parts are data in `src/AnWaPipe.Core/Data/Parts`; a plain number is a shop value, every other dimension names its source. A new design type needs a template in `PartTemplates`.
- Cut lengths have exactly one owner in Core. The 3D view, the bill of materials, the cutting plan and the SolidCraft export use its result.
- Building by hand is `PlanBuilder`; the window and the MCP server use it for attaching, removing, exchanging, moving and turning parts and for fixing clips. A section can have any direction: use `Direction`, `IsOn` and `PointAt` of the pipe run, not its main axis, to decide where it leads. After a change to it or to `RouteChain`, run `ManualBuildTests` once with `Sequences` raised to 300.
- Devices are turned only with `DeviceTurning`. A device with an `Attitude` is not parallel to the walls: compare it by `Shapes` and `Overlap`, because its `Boxes` are larger than itself.
- Choosing two connections never lays a pipe run with elbows by itself: `PlanBuilder.Link` joins them only in one line and otherwise offers the alignment. Moving with the mouse is `PlanMover` in every view, with its guide lines.
- The page "Cutting and shopping" and all exports show the tables of `PlanReport`; a new list is added there, not in a single export.
- Own parts, prices and measured dimensions of the user are in `UserCatalog`. Code that needs a part for a purpose asks `PartLibrary.Standard`, so that an own part can take its place.
- Devices with their dimensions and sources are `DeviceEntry`; `DeviceEntry.Check` is the only validation, for the window, the import and the MCP server. The instructions in `Data/Prompts` and the skill `.claude/skills/anwa-pipe-library` describe the file format: change them together with it. A test checks their examples.
- The application only uses the network for `PriceUpdate`, and only when the user starts it.
- Product photos, drawings and texts of the shop are not copied into the repository.

## Version

- The single version source is `<Version>` in `Directory.Build.props` (`x.y.z`, without `v`); no other file holds an independent version.

## Checks

Run before every commit that changes code:

```text
dotnet build -warnaserror
dotnet test
dotnet format --verify-no-changes
```

- Tick the finished items of the milestone in `docs/CONCEPT.md` in the same commit as the work.
- Tests that need SolidCraft are skipped by default. Run them with the environment variable `ANWAPIPE_INTEGRATION=1` after every change to `AnWaPipe.Core/SolidCraft`, and look at the drawing.
- After a change to part dimensions or `PartModel`, write the shipped meshes again: `dotnet run --project src/AnWaPipe.ModelBuilder -- models src/AnWaPipe.Core/Data/Models`. A test compares the meshes with the dimensions.

- After a change to `docs/manual/*.md`, write its pages again: `dotnet run --project src/AnWaPipe.ModelBuilder -- manual docs/manual`. A test compares them and checks that the names in bold exist in the application.
- A change of the user interface that the manual describes or shows also changes the manual in both languages. Its pictures show no version number.

## Installer

- `tools/Build-Installer.ps1` is the pinned build recipe: self-contained win-x64 publish, German MSI into `dist\installer\` with SHA-256. Follow `docs/DEPLOYMENT.md` and record each build there.
- WiX stays at version 5; WiX 6 and newer require the Open Source Maintenance Fee. Do not upgrade it without the user's decision.
- PDFsharp-MigraDoc stays at 6.2.4, the last version under the MIT License; 6.5 and newer are AGPL and do not fit the license of this repository.
- The `UpgradeCode` in `Package.wxs` never changes.
- Every version that gets an installer is tagged, also a patch version, because the installer is built from the tag.
- Installing or uninstalling the MSI changes the machine; the user does it. Check the MSI read-only and start the program from an extracted copy (`msiexec /a`).
- After a change to the shipped packages, update `THIRD-PARTY-NOTICES.txt`.

## GitHub Release

- Every minor or major version (`X.Y.0`) gets a GitHub release for its tag, with its `CHANGELOG.md` section, the MSI and the `.sha256` file, as `docs/DEPLOYMENT.md` describes. A patch version gets one only with the user's explicit approval for that version.
- The repository is public and under the MIT License. Before a push, check that it contains no private data and no material of the shop.

## MCP Server

- `AnWaPipe.Mcp` holds the tools for Claude and contains no planning logic of its own; every length, price and check comes from Core. A new function of the planning that Claude should use gets a tool there and a test in `McpTests`.
- The server never replaces an existing file without `overwrite`, and nothing except the protocol is written to the standard output.

## SolidCraft

- `AnWaPipe.Core/SolidCraft` is the only place that calls SolidCraft, always through `solidcraft-cli`.
- Group its parts list by `definition`. Grouped by article number, pipes with different cut lengths become one line.
- SolidCraft assigns new ids in every run; read them from the results, never store them.
