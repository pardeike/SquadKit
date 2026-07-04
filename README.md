# SquadKit

SquadKit is a RimWorld 1.6 mod for group-oriented colonist tools.

The first planned feature is a Gear-style tab for multiple selected colonists, with aggregated armor, equipment, apparel, and inventory rows. A later Areas tab will make allowed-area assignment easier for selected colonists.

## Build

```bash
dotnet build Source/SquadKit.csproj -c Release
```

The build writes `1.6/Assemblies/SquadKit.dll`.

## Requirements

- RimWorld 1.6
- Harmony (`brrainz.harmony`)
