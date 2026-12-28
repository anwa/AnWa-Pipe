# Deployment

## Build Recipe

The installer is built from the tagged commit in a clean, detached worktree outside the repository. The restore needs the package `AnWaSoft.Design.Wpf` from the local feed in `nuget.config`.

```powershell
git worktree add --detach <scratch>\release-vX.Y.Z vX.Y.Z
cd <scratch>\release-vX.Y.Z
dotnet build -warnaserror
dotnet test
pwsh tools/Build-Installer.ps1
```

The script writes `dist\installer\AnWaPipe-Setup-X.Y.Z.msi` and its `.sha256` file. It does not overwrite an MSI of the same version without `-Force`.

Smoke test: extract the MSI with `msiexec /a <msi> /qn TARGETDIR=<folder>`, which installs nothing, and start `AnWa-Pipe.exe --settings <folder>` from it. The window opens with the expected version, the library shows its parts, the planning shows the example room, and the page "Drawings" saves its drawings as PDF. Started by a hidden process while another window is active, as the setup does it, the window comes to the front.

Then copy the MSI and its `.sha256` file into the git-ignored `dist\installer\` of the repository, compare the SHA-256 and remove the worktree.

The MSI is not signed, so Windows shows an unknown publisher. Settings in `%LOCALAPPDATA%\AnWa-Pipe` stay on uninstall.

## GitHub Release

After the user has approved the push and `main` and the tag are on GitHub, create the release of a version `X.Y.0` with its section of `CHANGELOG.md` as notes. The sections of patch versions since the previous GitHub release that had no release of their own follow, newest first, as third-level headings below the line "Also contains the patch versions since X.Y.Z, which had no release of their own:". The first release names the earlier versions as "Also contains the earlier versions, which had no release of their own:".

```powershell
gh release create vX.Y.Z dist\installer\AnWaPipe-Setup-X.Y.Z.msi dist\installer\AnWaPipe-Setup-X.Y.Z.msi.sha256 --title "AnWa-Pipe X.Y.Z" --notes-file <scratch>\notes-vX.Y.Z.md --verify-tag
```

Check afterwards that the release lists both assets and that the SHA-256 shown by GitHub matches the build record.

## Build Records

| Version | Commit | Date | SDK | MSI SHA-256 | Result |
|---|---|---|---|---|---|
| 0.2.1 | `1a73e3b` | 2026-12-28 | 11.0.101 | `EA36CAED1D1DA65A98A889BCA7CD594085B446086F6E448A1889D884B9A9900E` | Built from the tag in a clean worktree. Build without warnings, 58 tests passed including SolidCraft. MSI properties checked read-only (German, per-machine, 334 files, Start menu shortcut). The program from the extracted MSI starts with version 0.2.1 and shows the library; the drawing button was checked with a build of the same sources before the tag. Not installed by the agent. |
| 0.2.2 | `6dc59a3` | 2026-12-28 | 11.0.101 | `0AC1FEF7DDF2EF5594FC4CAF7AC3080AA7E7D588C7A1B760A2425C4D5B8058AE` | Built from the tag in a clean worktree. Build without warnings, 58 tests passed including SolidCraft. MSI properties checked read-only (version 0.2.2, unchanged UpgradeCode, 334 files). The program from the extracted MSI, started by a service process after input in another active window, opens in front of that window; 0.2.1 opened behind it in the same test. Windows does not give it the keyboard focus in this test. Not installed by the agent, so the start from the last page of the setup is not verified. |
| 0.2.3 | `a7df960` | 2026-12-28 | 11.0.101 | `50145FC062C26FDF67F35BFF8F3C55611702824DFFC7B05D838569810AB7221B` | Built from the tag on the branch `feature/room-planning` in a clean worktree, for the review of milestone M3. Build without warnings, 85 tests passed including SolidCraft. MSI properties checked read-only (version 0.2.3, unchanged UpgradeCode, 334 files, MIT license). The program from the extracted MSI starts with the example room and its six pipe runs without problems. Connecting, dragging, undo, saving and opening were checked with mouse and keyboard on a build of the same sources before the tag. Not installed by the agent. |
| 0.3.0 | `c8ef985` | 2026-12-28 | 11.0.101 | `85DDD4CDEF60045144F5339F753D2E0B79F8EBC98A0CD5B81FCE0084046562E7` | Built from the tag in a clean worktree. Build without warnings, 85 tests passed including SolidCraft. MSI properties checked read-only (version 0.3.0, unchanged UpgradeCode, 334 files). The program from the extracted MSI starts with the example room and its six pipe runs without problems. Same sources as 0.2.3 except for the version and documents. Not installed by the agent. |
| 0.3.1 | `a321599` | 2026-12-28 | 11.0.101 | `A09F089A7EE567271914B663C6548C7674231369185BD53CE209FDBEE51706C5` | Built from the tag in a clean worktree. Build without warnings, 87 tests passed including SolidCraft. MSI properties checked read-only (version 0.3.1, unchanged UpgradeCode, 334 files). The program from the extracted MSI starts with the example room with the new pump and filter and without problems. Not installed by the agent. No GitHub release (patch version). |
| 0.3.2 | `737cd49` | 2026-12-28 | 11.0.101 | `692A619BB8151E6BD2A8C8A849220F3D38D9BF4B1DDE85FBDAEC6C6D41A41799` | Preview of M4, built from the tag in a clean worktree. Build without warnings; 109 tests passed including SolidCraft, run in the repository at the same commit. MSI properties checked read-only (version 0.3.2, unchanged UpgradeCode, 346 files). The program from the extracted MSI shows the shopping list of the example room and saves it as PDF. Not installed by the agent. Not pushed, no GitHub release. |
| 0.4.0 | `6d47bb5` | 2026-12-28 | 11.0.101 | `A1C871DFC115154A136D35015C254ED18E747D2ACAD060A74C38664874AA042C` | Built from the tag in a clean worktree. Build without warnings; 109 tests passed including SolidCraft, run in the repository at the same commit. MSI properties checked read-only (version 0.4.0, unchanged UpgradeCode, 346 files). The program from the extracted MSI starts with the example room without problems and saves its lists as PDF. Same sources as 0.3.2 except for the version and documents. Not installed by the agent. |
| 0.4.1 | `272bda1` | 2026-12-28 | 11.0.101 | `5EEFEABEFA0C58D59790EEDEE7EEC41F20E26A317CB0FD3BDA11FE6854B4AA23` | Preview of M5, built from the tag in a clean worktree. Build without warnings; 130 tests passed including SolidCraft, run in the repository on the same sources before the commit. MSI properties checked read-only (version 0.4.1, unchanged UpgradeCode, 346 files). The program from the extracted MSI saves the 11 drawing sheets of the example room as PDF. Not installed by the agent. Not pushed, no GitHub release. |
| 0.5.0 | `9fdaf0b` | 2026-12-28 | 11.0.101 | `81981C02B8578B6D1077F2C0DB559D74CD1DF50735F4D7D37C65BEDD31B6F791` | Built from the tag in a clean worktree. Build without warnings; 130 tests passed including SolidCraft, run in the repository on the same sources before the commit. MSI properties checked read-only (version 0.5.0, unchanged UpgradeCode, 346 files). The program from the extracted MSI saves the 11 drawing sheets of the example room as PDF. Same sources as 0.4.1 except for the version and documents. Not installed by the agent. |
| 0.5.1 | `0df6b03` | 2026-12-28 | 11.0.101 | `4431F7BE5E116234D56919FAAA712447CAC88B93753636869B3765A7EDD4A2F1` | Preview of M6, built from the tag on the branch `feature/pool-side` in a clean worktree. Build without warnings; 156 tests passed including SolidCraft, run in the repository on the same sources before the commit. MSI properties checked read-only (version 0.5.1, unchanged UpgradeCode, 346 files). The program from the extracted MSI opens the example with pool without problems and saves its drawings as PDF. Not installed by the agent. Not pushed, no GitHub release. |
| 0.6.0 | `25cd525` | 2026-12-28 | 11.0.101 | `5A1BFE480B09305DA5286F2087A3D9BE09E27F1B502577FC2A8E1AB89F0379D9` | Built from the tag in a clean worktree. Build without warnings; 156 tests passed including SolidCraft, run in the repository on the same sources before the commit. MSI properties checked read-only (version 0.6.0, unchanged UpgradeCode, 346 files). The program from the extracted MSI opens the example with pool without problems and saves its drawings as PDF. Same sources as 0.5.1 except for the version and documents. Not installed by the agent. |
| 0.6.1 | `dfcb57b` | 2026-12-28 | 11.0.101 | `85FF4BA912252DBD3CEE986F6AC266734A01160635B10CA133182BA6D4302180` | Preview of M7, built from the tag on the branch `feature/hydraulics` in a clean worktree. Build without warnings; 183 tests passed including SolidCraft, run in the repository on the same sources before the commit. MSI properties checked read-only (version 0.6.1, unchanged UpgradeCode, 346 files). The program from the extracted MSI opens the example with pool and shows its water flow and hints. Not installed by the agent. Not pushed, no GitHub release. |
| 0.7.0 | `b6e6fe0` | 2026-12-28 | 11.0.101 | `16EECFD093DBE5D5E1DC71350719573D11B262CDD4A23C77DE52720BAB6852EE` | Built from the tag in a clean worktree. Build without warnings; 183 tests passed including SolidCraft, run in the repository on the tagged commit. MSI properties checked read-only (version 0.7.0, unchanged UpgradeCode, 346 files). The program from the extracted MSI adds a bypass to the example room and shows its water flow. Same sources as 0.6.1 except for the version and documents. Not installed by the agent. |
| 0.7.1 | `c7bd786` | 2026-12-28 | 11.0.101 | `99ACDEF146C5A3AB4D4BB09E0F113FDFE2F8C6CB840FC1720B36CFF7BC831FC7` | Preview of M8, built from the tag on the branch `feature/automation` in a clean worktree. Build without warnings; 204 tests passed including SolidCraft, run in the repository on the same sources before the commit. MSI properties checked read-only (version 0.7.1, unchanged UpgradeCode, 349 files). The program from the extracted MSI compares variants in the window and through the MCP server. Not installed by the agent. Not pushed, no GitHub release. |
