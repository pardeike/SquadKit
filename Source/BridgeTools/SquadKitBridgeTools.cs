using System;
using System.Linq;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace SquadKit;

public sealed class SquadKitBridgeTools
{
  [Tool("squadkit/get_group_tabs_state", Description = "Read SquadKit multi-colonist tab visibility and aggregate row counts for the current selection.")]
  public static object GetGroupTabsState()
  {
    var selectedColonists = SquadKitSelection.SelectedColonistsForTabs();
    var areaColonists = SquadKitSelection.SelectedAreaAssignableColonists();
    var playing = Current.ProgramState == ProgramState.Playing && Current.Game?.CurrentMap != null;
    var inspectWindow = playing ? MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect : null;
    var currentTabs = inspectWindow?.CurTabs?.ToArray();

    return new
    {
      success = true,
      selectedObjects = playing ? Find.Selector?.NumSelected ?? 0 : 0,
      playing,
      colonistCount = selectedColonists.Count,
      areaAssignableColonistCount = areaColonists.Count,
      shouldShowGroupTabs = SquadKitSelection.ShouldShowGroupTabs(),
      openGroupTab = SquadKitGroupTabMemory.OpenTabName(inspectWindow),
      rememberedGroupTab = SquadKitGroupTabMemory.RememberedTabName,
      currentInspectTabs = currentTabs?.Select(tab => new
      {
        type = tab.GetType().FullName,
        labelKey = tab.labelKey,
        label = SquadKitTabLabelUtility.LabelFor(tab),
        visible = tab.IsVisible,
        hidden = tab.Hidden
      }).ToArray(),
      rows = new
      {
        equipment = BuildGearRows(selectedColonists, SquadKitGearKind.Equipment, includeStackCount: false),
        apparel = BuildGearRows(selectedColonists, SquadKitGearKind.Apparel, includeStackCount: false),
        inventory = BuildGearRows(selectedColonists, SquadKitGearKind.Inventory, includeStackCount: true),
        areas = BuildAreaRows(areaColonists),
        health = BuildHealthRows(selectedColonists)
      }
    };
  }

  [Tool("squadkit/open_group_tab", Description = "Open or close a SquadKit multi-colonist inspect tab for the current selection.")]
  public static object OpenGroupTab(
    [ToolParameter(Description = "Tab state to apply: gears, areas, health, or none.", Required = false, DefaultValue = "gears")] string tab = "gears")
  {
    if (SquadKitSelection.ShouldShowGroupTabs() == false)
    {
      return new
      {
        success = false,
        error = "Select at least two eligible colonists on the current map."
      };
    }

    var inspectWindow = MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect;
    if (string.Equals(tab, "none", StringComparison.OrdinalIgnoreCase))
    {
      SquadKitGroupTabMemory.RememberNone(inspectWindow);
      return new
      {
        success = true,
        tabType = (string)null,
        openedType = (string)null,
        openGroupTab = SquadKitGroupTabMemory.OpenTabName(inspectWindow),
        rememberedGroupTab = SquadKitGroupTabMemory.RememberedTabName
      };
    }

    var type = TabType(tab);
    var opened = InspectPaneUtility.OpenTab(type);

    return new
    {
      success = opened != null,
      tabType = type.FullName,
      openedType = opened?.GetType().FullName,
      openGroupTab = SquadKitGroupTabMemory.OpenTabName(inspectWindow),
      rememberedGroupTab = SquadKitGroupTabMemory.RememberedTabName
    };
  }

  static Type TabType(string tab)
  {
    if (string.Equals(tab, "areas", StringComparison.OrdinalIgnoreCase))
      return typeof(ITab_Pawn_GroupAreas);
    if (string.Equals(tab, "health", StringComparison.OrdinalIgnoreCase))
      return typeof(ITab_Pawn_GroupHealth);
    return typeof(ITab_Pawn_GroupGears);
  }

  [Tool("squadkit/select_colonists", Description = "Select the first N eligible spawned colonists on the current map for SquadKit tab validation.")]
  public static object SelectColonists(
    [ToolParameter(Description = "Number of eligible colonists to select.", Required = false, DefaultValue = 2)] int count = 2)
  {
    if (Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
    {
      return new
      {
        success = false,
        error = "No current playable map is loaded."
      };
    }

    var limit = Math.Max(1, Math.Min(count, 20));
    var pawns = Find.CurrentMap.mapPawns.FreeColonistsSpawned
      .Where(pawn => pawn != null && pawn.Destroyed == false && pawn.Dead == false && pawn.IsColonistPlayerControlled)
      .Take(limit)
      .ToList();
    if (pawns.Count < 2)
    {
      return new
      {
        success = false,
        error = "The current map has fewer than two eligible spawned colonists.",
        found = pawns.Count
      };
    }

    var selector = Find.Selector;
    selector.ClearSelection();
    foreach (var pawn in pawns)
      selector.Select(pawn, playSound: false, forceDesignatorDeselect: false);

    return new
    {
      success = true,
      requested = limit,
      selectedCount = Find.Selector.NumSelected,
      pawns = pawns.Select(pawn => new
      {
        pawnId = pawn.ThingID,
        label = pawn.LabelShortCap
      }).ToArray()
    };
  }

  static object[] BuildGearRows(System.Collections.Generic.List<Pawn> pawns, SquadKitGearKind kind, bool includeStackCount)
  {
    return SquadKitGearUtility.BuildGroups(pawns, kind)
      .Select(group => new
      {
        label = SquadKitGearUtility.DisplayLabel(group, includeStackCount),
        pawnCount = group.PawnCount,
        totalStackCount = group.TotalStackCount,
        canConsume = kind == SquadKitGearKind.Inventory && SquadKitGearUtility.CanConsumeGroup(group),
        canDrop = SquadKitGearUtility.CanDropGroup(group, kind == SquadKitGearKind.Inventory)
      })
      .ToArray();
  }

  static object[] BuildAreaRows(System.Collections.Generic.List<Pawn> pawns)
  {
    var areas = Find.CurrentMap?.areaManager?.AllAreas
      .Where(area => area.AssignableAsAllowed())
      .Cast<Area>()
      .ToList() ?? new System.Collections.Generic.List<Area>();
    areas.Insert(0, null);

    return areas.Select(area => new
    {
      label = AreaUtility.AreaAllowedLabel_Area(area),
      assignedCount = pawns.Count(pawn => pawn.playerSettings?.AreaRestrictionInPawnCurrentMap == area),
      pawnCount = pawns.Count
    }).ToArray();
  }

  static object BuildHealthRows(System.Collections.Generic.List<Pawn> pawns)
  {
    var foodPawns = SquadKitHealthUtility.FoodPolicyPawns(pawns);
    var medPawns = SquadKitHealthUtility.MedicalCarePawns(pawns);
    var selfTendPawns = SquadKitHealthUtility.SelfTendPawns(pawns);

    var foodPolicy = SquadKitHealthUtility.MostCommonFoodPolicy(foodPawns, out var foodMatchingCount);
    var medCare = SquadKitHealthUtility.MostCommonMedicalCare(medPawns, out var medMatchingCount);
    var selfTendEnabledCount = selfTendPawns.Count(pawn => pawn.playerSettings?.selfTend == true);

    return new
    {
      food = new
      {
        label = "AllowFood".Translate().ToString(),
        value = foodPolicy?.label,
        matchingCount = foodMatchingCount,
        pawnCount = foodPawns.Count
      },
      medicine = new
      {
        label = "AllowMedicine".Translate().ToString(),
        value = medCare.GetLabel().CapitalizeFirst(),
        matchingCount = medMatchingCount,
        pawnCount = medPawns.Count
      },
      selfTend = new
      {
        label = "AllowSelfTend".Translate().ToString(),
        enabledCount = selfTendEnabledCount,
        pawnCount = selfTendPawns.Count,
        pawns = selfTendPawns.Select(pawn => new
        {
          name = pawn.LabelShortCap,
          pawnId = pawn.ThingID,
          selfTend = pawn.playerSettings?.selfTend == true,
          doctorDisabled = pawn.WorkTypeIsDisabled(WorkTypeDefOf.Doctor),
          doctorPriority = pawn.workSettings?.GetPriority(WorkTypeDefOf.Doctor) ?? -1
        }).ToArray()
      }
    };
  }
}
