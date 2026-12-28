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
- Cut lengths have exactly one owner in Core. The 3D view, the bill of materials and the SolidCraft export use its result.
- Product photos, drawings and texts of the shop are not copied into the repository.
