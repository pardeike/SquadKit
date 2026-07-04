# SquadKit Agent Guide

SquadKit is a C# RimWorld 1.6 mod. It adds group-oriented `Gear`, `Area`, and `Health` inspect tabs for multiple selected colonists.

## Working Rules

- Build from the repository root with `dotnet build Source/SquadKit.csproj -c Release`.
- The release build writes the mod assembly to `1.6/Assemblies/SquadKit.dll`.
- Bridge tools live under `Source/BridgeTools/` and release builds write `artifacts/BridgeTools/SquadKit/SquadKit.BridgeTools.dll`, then deploy it to the global sibling `BridgeTools/SquadKit` folder when `RIMWORLD_MOD_DIR` is set.
- Keep runtime content under `1.6/` unless intentionally adding compatibility for another RimWorld version.
- Keep the implementation small and evidence-based: prefer vanilla inspect-pane, Gear tab, allowed-area, and health-policy behavior over custom workflows.
- For UI or visible in-game validation on macOS, prefer the local `regionshot` workflow when screenshots or app/window inspection are needed.
