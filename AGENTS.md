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

- Run `env -u RIMWORLD_MOD_DIR ./scripts/build-quiet.sh` for the local Release build and all checks. It never deploys.
- Set `RIMWORLD_MOD_DIR` to the RimWorld 1.7 `Mods` directory to also deploy and create the ZIP. A running game stops the deployment.
- The command prints `ok`, or the failed step and the log path.
- `.steam-mods.json` repeats the mod version, the package versions and the image sizes for `modctl validate` in steam-mods. Update it when they change.
- The command builds the gameplay DLL, matching development companion, staged payload, and verified `artifacts/SquadKit.zip`.
  Without `RIMWORLD_MOD_DIR`, it also tests the installer in disposable folders.
- `global.json` pins SDK `10.0.400`.
- The ZIP retains the published flat layout with `About/` and version folders at its root.
- On macOS 1.7, select the outer installation's `Mods` directory, beside `RimWorld.app`.
- Keep `scripts/rimworld_deploy_guard.py` as rendered from the steam-mods template. `scripts/install_payload.py` owns the installation rules.
- For an existing install, validate every file outside `1.7/`, `About/`, and `LoadFolders.xml` against the stage before writing anything.
- If a frozen file is missing, changed, or unexpected, fail without changing the installed mod, ZIP, or companion.
- Keep matching frozen files and directories in place, including inode and modification time. Replace only `1.7/`, `About/`, and `LoadFolders.xml`.
- A fresh install receives the full stage. The matching companion goes into the selected Mods directory's sibling `BridgeTools/SquadKit` folder.
- The public ZIP excludes companions, SDK assemblies, private Harmony, debug symbols, and Finder metadata.
- Public candidate builds can use `-p:BuildBridgeTools=false`. Building never authorizes publication.

## Dependencies and version

The project files own the package versions.
The companion uses published `RimBridgeServer.Sdk` `2.0.0` from NuGet.org.
No local SDK package or feed is required. Keep the SDK excluded from runtime output.

`Directory.Build.targets` excludes generated publicised game references from both projects.
Use the published `Assembly-CSharp.dll` consistently, including with a shared NuGet cache.
Keep the three `FillTab` overrides protected, matching the published base method.

`Directory.Build.props` owns `ModVersion`, currently `1.1.1.0`.
Both projects derive their versions from it. The normal build syncs `About/About.xml` and `About/Manifest.xml` before packaging.

CrossPromotion remains at its newest published version, `1.1.2`. It targets `net472`; only its package-specific `NU1701` warning is suppressed.
Its 1.7 startup behavior still needs the parent's runtime check.
