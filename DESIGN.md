# SquadKit Design Notes

Working name: SquadKit

Other candidate names considered:

- Group Gear
- Squad Gear
- Pawn Kit
- Group Tabs
- Field Kit

Reason for current name:

- The mod started from a multi-colonist gear panel idea, but now also covers allowed areas and basic care settings.
- "SquadKit" reads as a compact toolkit for selected pawns and does not lock the mod to only inventory or equipment.

Screenshot reference:

- `/Users/ap/Desktop/Screenshot 2026-07-04 at 17.39.15.png`
- The vanilla single-pawn Gear tab shown there is the visual baseline: dark panel, section headers, horizontal separator lines, item icons on the left, action icons/buttons on the right, and no extra explanation text.

## Problem

RimWorld shows a `Gear` tab when one colonist is selected, but selecting multiple colonists removes pawn inspect tabs. That makes common group actions like consuming carried go-juice, dropping matching gear, or changing allowed areas cumbersome.

SquadKit fills that empty multi-selection inspect area with compact group tabs for selected colonists.

## Current Scope

The tabs appear when at least two eligible colonists are selected.

Eligible pawns are:

- player-controlled colonists
- humanlike
- alive
- on or held by the current map
- not babies, anomaly entities, or Odyssey drones

The visible tab order is:

```text
Gear  Area  Health
```

Implementation detail:

- `Gear` and `Health` reuse vanilla translation keys `TabGear` and `TabHealth`.
- `Area` uses vanilla `AreaLower` and capitalizes it for the inspect tab label.
- No SquadKit-owned keyed translations are currently required.

## Existing Mod Overlap

Found during the initial Workshop search:

- Group Actions: overlaps with group inventory consume/eat actions, but does not provide a full Gear-style information tab.
- MAZ Mass Assign Zone: overlaps with area assignment shortcuts, but is focused on assignment rather than a selected-colonists inspect panel.
- Better Pawn Control: can switch areas, outfits, drugs, and food policies in one action. It is broader policy management, not a selected-pawns Gear-style view.
- InventoryTab and Nice Inventory Tab: add inventory search/info views, but not selected-colonist gear aggregation.
- Gear Up And Go and forks: focus on equipment/drafting movement helpers, not selected-pawn inventory/action aggregation.

Design implication:

- SquadKit should remain a compact summary and action panel for the currently selected colonists.
- It should reuse familiar vanilla UI grammar instead of becoming a separate one-click action toolbar.

## Shared UI Rules

- The tabs use a fixed inspect-tab panel size with scrollable content inside the panel.
- Gear and Area rows use a right-aligned `x / y` count, with spaces around `/` for readability.
- `x` is the number of eligible selected colonists matching the row.
- `y` is the number of eligible selected colonists for that tab or control.
- Content should reuse vanilla labels, icons, buttons, and selectors where practical.
- Item rows do not show the vanilla info button.
- Long labels are truncated instead of resizing rows or overlapping controls.
- Group tab selection is remembered while multi-selection tabs disappear and reappear in the same session. The remembered state can be `none`, `areas`, `gears`, or `health`; it is not persisted to disk.

## Gear Tab

The `Gear` tab is shown for multiple selected colonists and follows the vanilla single-pawn Gear panel style.

Top summary:

```text
Mass carried: total carried / total capacity
Comfortable temperature range: min-low - max-low ~ min-high - max-high
```

Armor section:

```text
Overall armor
Sharp   min% - max%
Blunt   min% - max%
Heat    min% - max%
```

Armor values are computed with vanilla-style effective overall armor logic across body parts and apparel coverage. Each row displays the selected group range.

Section order:

```text
Inventory
Equipment
Apparel
```

### Inventory Rows

Inventory rows group carried things by definition, stuff, and style.

Display:

```text
[icon] [item name x#] ..space.. x / y [consume icon] [drop arrow]
```

Behavior:

- `#` is the total stack count across all selected colonists.
- `x / y` is the number of selected colonists carrying at least one matching item.
- The consume icon appears only when at least one selected colonist can use the item through vanilla `FoodUtility.WillIngestFromInventoryNow`.
- Clicking consume uses vanilla `FoodUtility.IngestFromInventoryNow` for each selected colonist that has and can use a matching item.
- The drop arrow appears for droppable inventory rows and drops matching carried items near each pawn.
- The row tooltip uses the first matching thing tooltip.

Inventory can include more than drugs. Food, drugs, and any other carried inventory things can appear. Only things that vanilla treats as ingestible from inventory get the consume icon.

### Equipment Rows

Equipment rows group equipped weapons/tools by definition, stuff, and style. Belt-layer apparel is included with equipment because vanilla displays utility items in the Gear equipment area.

Display:

```text
[icon] [equipment name without quality] ..space.. x / y [drop arrow]
```

Behavior:

- `x / y` is the number of selected colonists with at least one matching equipped item.
- The drop arrow orders each matching controllable colonist to drop matching equipment.
- Biotech bandwidth-loss confirmation is reused when dropping relevant equipment.
- Quest lodger, locked apparel, destroyed-on-drop, and uncontrolled-pawn restrictions are respected defensively.

### Apparel Rows

Apparel rows group worn apparel by definition, stuff, and style, excluding belt-layer apparel.

Display:

```text
[icon] [apparel name without quality] ..space.. x / y [drop arrow]
```

Behavior:

- `x / y` is the number of selected colonists wearing at least one matching apparel item.
- The drop arrow orders each matching controllable colonist to remove matching apparel.
- Locked apparel and other vanilla drop restrictions are respected.

## Area Tab

The `Area` tab lists all assignable allowed areas for the current map, plus the unrestricted option.

Rows:

```text
[area name inside area color box] ..space.. x / y  [Assign]
```

Behavior:

- The area label is drawn inside the same colored box style as vanilla allowed-area selectors.
- The white selected frame is drawn only when every eligible selected colonist is assigned to that area.
- All area boxes use the same width.
- The shared width fits the longest displayed area label, but does not shrink below one third of the table width.
- There is extra spacing between the `x / y` count and the `Assign` button.
- `x / y` is the number of selected area-assignable colonists currently assigned to that area.
- Clicking the area box or `Assign` applies the chosen allowed area to every selected pawn that supports allowed areas.
- Ineligible pawns are skipped defensively.

Footer:

```text
[Manage areas...]
```

The footer opens the vanilla `Dialog_ManageAreas` for the current map.

## Health Tab

The `Health` tab contains group versions of the care controls from the vanilla single-pawn Health overview.

Rows:

```text
Allow food:       [food policy]
Allow medicine:   [medical care selector]
Allow self-tend:  [checkbox]
```

The Health tab intentionally does not show `x / y` counts. Each row is a shared state control:

- a visible selected value means every eligible selected colonist has that value;
- an empty food button means mixed food policies;
- no selected medicine frame means mixed medical care;
- the vanilla partial checkbox means mixed self-tend.

Food policy:

- Uses vanilla `AllowFood`, food restriction labels, food restriction tooltip, and Manage food policies option.
- If every eligible selected colonist uses the same policy, the selector shows that policy.
- If the selected colonists are mixed, the selector shows an empty button instead of implying the most common policy is selected for everyone.
- Choosing a policy applies it to all selected colonists that can use configurable food policies.

Medical care:

- Uses vanilla `AllowMedicine`, medical care selector, medical care icons, and tooltip.
- If every eligible selected colonist uses the same category, vanilla draws the selected frame around that category.
- If the selected colonists are mixed, the vanilla icon row is drawn with no selected frame.
- Changing the selector applies the category to all selected colonists that can use medical care.

Self-tend:

- Uses vanilla `AllowSelfTend` text and vanilla self-tend validation messages.
- The shared-state calculation uses the same visibility eligibility as vanilla's single-pawn self-tend row.
- Mixed self-tend state uses vanilla `MultiCheckboxState.Partial`, which draws the partial checkbox texture.
- Clicking the checkbox uses vanilla multi-checkbox behavior: off turns all visible eligible selected colonists on, while on or partial turns them off.
- When enabling self-tend, vanilla validation can reject individual pawns that can never doctor and leave the shared state mixed.

## Bridge Tools

SquadKit includes companion bridge tools under `Source/BridgeTools/`.

Current tools:

- `squadkit/get_group_tabs_state`: reads tab visibility, selected counts, remembered tab state, and aggregate row data.
- `squadkit/select_colonists`: selects the first N eligible spawned colonists for validation.
- `squadkit/open_group_tab`: opens `gears`, `areas`, `health`, or `none` for the current selection.

Release builds compile the bridge tool assembly to `artifacts/BridgeTools/SquadKit/SquadKit.BridgeTools.dll` and deploy it to the global sibling `BridgeTools/SquadKit` folder when `RIMWORLD_MOD_DIR` is configured.

## Remaining Ideas

These are not required for the current implementation:

- Collapse armor ranges like `17% - 17%` to a single value.
- Add richer disabled tooltips for partial consume/drop eligibility.
- Improve edge cases for prisoners, slaves, caravans, non-humanlike pawns, downed pawns, inaccessible inventories, modded consumables, and modded tabs.
- Add more bulk controls only if they fit the compact inspect-tab grammar.
