# SquadKit

SquadKit is a RimWorld 1.6 mod that adds group inspect tabs for mixed selections of pawns and objects.

Each tab follows the same kind of eligibility as its vanilla single-pawn control, so a mixed selection shows only the group tabs that apply:

- `Gear`: aggregated mass, comfortable temperature, armor ranges, inventory, equipment, and apparel for eligible player pawns, including carried inventory on pack animals.
- `Area`: allowed-area counts and group assignment for selected pawns that support allowed areas.
- `Health`: group food policy, medical care, and self-tend controls for each pawn that exposes the corresponding vanilla control.

The `Gear` tab reuses vanilla-style item icons and action icons. Inventory rows show how many eligible selected pawns carry an item, the total stack count, and vanilla consume/drop actions where those actions are available. Player pack-animal inventory can be viewed and dropped; consume, equipment, and apparel actions retain vanilla colonist-control restrictions.

The `Area` tab uses the same colored area-label boxes as the vanilla allowed-area UI and includes the vanilla Manage areas dialog button.

The `Health` tab uses vanilla labels and selectors for food policy, medicine, and self-tend. Medical-care grouping therefore also works for supported babies, player animals, colony prisoners, Ghouls, and compatible modded pawns.

## Build

```bash
dotnet build Source/SquadKit.csproj -c Release
```

The release build writes `1.6/Assemblies/SquadKit.dll`, builds the companion bridge tools, and deploys the mod into the configured RimWorld mod folder when `RIMWORLD_MOD_DIR` is set.

## Requirements

- RimWorld 1.6
- Harmony (`brrainz.harmony`)
