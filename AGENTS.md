# SquadKit Agent Guide

SquadKit is a C# RimWorld 1.6 mod. It will add group-oriented tabs for multiple selected colonists, starting with a Gear-style "Gears" tab and later an "Areas" tab.

## Working Rules

- Build from the repository root with `dotnet build Source/SquadKit.csproj -c Release`.
- The release build writes the mod assembly to `1.6/Assemblies/SquadKit.dll`.
- Keep runtime content under `1.6/` unless intentionally adding compatibility for another RimWorld version.
- Keep the first implementation small: selected-pawn tab scaffolding first, then aggregation and actions.
- For UI or visible in-game validation on macOS, prefer the local `regionshot` workflow when screenshots or app/window inspection are needed.
