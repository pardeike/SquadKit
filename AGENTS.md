# SquadKit agent guide

SquadKit adds Gear, Area, and Health inspect tabs for mixed pawn selections.
The active gameplay and companion projects target RimWorld 1.7, `net10.0`, and AnyCPU.

## Scope and frozen content

- This machine is authoritative. Work in this checkout. Do not contact or modify the older apstudio workspace.
- Preserve unrelated changes and other agents' repositories.
- Preserve `1.6/`, `Originals/`, and the released shared payload. Never rebuild the 1.6 DLL during active development.
- Build active gameplay output into `1.7/Assemblies/SquadKit.dll`.
- Keep vanilla inspect-pane behavior. Limit port edits to required API changes.
- The parent owns runtime acceptance: start a new game without errors and record failed startup patches.
- Local compilation and disposable installation checks do not establish runtime behavior.

## Build and installation

- Run `./scripts/build-quiet.sh -c Release -p:RIMWORLD_MOD_DIR=` for local verification without installation.
- The command builds the gameplay DLL, matching development companion, staged payload, and verified `artifacts/SquadKit.zip`.
- `global.json` pins SDK `10.0.400`. Full output stays in ignored `artifacts/logs/`; complete success prints exactly `ok`.
- The ZIP retains the published flat layout with `About/` and version folders at its root.
- For normal installation, set `RIMWORLD_MOD_DIR` explicitly and run `./scripts/build-quiet.sh -c Release`.
- On macOS 1.7, select the outer installation's `Mods` directory, beside `RimWorld.app`.
- Installation uses a global lock and refuses a running game.
- For an existing install, validate every file outside `1.7/`, `About/`, and `LoadFolders.xml` against the stage before writing anything.
- If a frozen file is missing, changed, or unexpected, fail without changing the installed mod, ZIP, or companion.
- Keep matching frozen files and directories in place, including inode and modification time. Replace only `1.7/`, `About/`, and `LoadFolders.xml`.
- A fresh install receives the full stage. The matching companion goes into the selected Mods directory's sibling `BridgeTools/SquadKit` folder.
- The public ZIP excludes companions, SDK assemblies, private Harmony, debug symbols, and Finder metadata.
- Run `./scripts/build-quiet.sh --test-install` after a local build for focused disposable installation checks.
- Public candidate builds can use `-p:BuildBridgeTools=false`. Building never authorizes publication.

## Dependencies and version

The 2026-10-31 public resolver selected `Krafs.Rimworld.Ref` `1.7.4990-unstable` and `Lib.Harmony.Ref` `3.0.0-rc.4`.
The companion uses published `RimBridgeServer.Sdk` `2.0.0` from NuGet.org.
No local SDK package or feed is required. Keep the SDK excluded from runtime output.

`Directory.Build.targets` excludes generated publicised game references from both projects.
Use the published `Assembly-CSharp.dll` consistently, including with a shared NuGet cache.
Keep the three `FillTab` overrides protected, matching the published base method.

`Directory.Build.props` owns `ModVersion`, currently `1.1.1.0`.
Both projects derive their versions from it. The normal build syncs `About/About.xml` and `About/Manifest.xml` before packaging.

CrossPromotion remains at its newest published version, `1.1.2`. It targets `net472`; only its package-specific `NU1701` warning is suppressed.
Its 1.7 startup behavior still needs the parent's runtime check.
