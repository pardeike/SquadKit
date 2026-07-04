# SquadKit

SquadKit is a RimWorld 1.6 mod that adds inspect tabs for multiple selected colonists.

When two or more eligible colonists are selected, the inspect pane shows group tabs:

- `Gear`: aggregated mass, comfortable temperature, armor ranges, inventory, equipment, and apparel.
- `Area`: allowed-area counts and group assignment for selected colonists.
- `Health`: group food policy, medical care, and self-tend controls.

The `Gear` tab reuses vanilla-style item icons and action icons. Inventory rows show how many selected colonists carry an item, the total stack count, and vanilla consume/drop actions where those actions are available. Equipment and apparel rows can be dropped for every matching selected colonist.

The `Area` tab uses the same colored area-label boxes as the vanilla allowed-area UI and includes the vanilla Manage areas dialog button.

The `Health` tab uses vanilla labels and selectors for food policy, medicine, and self-tend.

## Build

```bash
dotnet build Source/SquadKit.csproj -c Release
```

The release build writes `1.6/Assemblies/SquadKit.dll`, builds the companion bridge tools, and deploys the mod into the configured RimWorld mod folder when `RIMWORLD_MOD_DIR` is set.

## Requirements

- RimWorld 1.6
- Harmony (`brrainz.harmony`)
