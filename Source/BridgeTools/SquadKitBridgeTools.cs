using System;
using System.Collections.Generic;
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
    var gearPawns = SquadKitSelection.SelectedPawnsForGearTab();
    var areaPawns = SquadKitSelection.SelectedPawnsForAreaTab();
    var healthPawns = SquadKitSelection.SelectedPawnsForHealthPolicyTab();
    var playing = Current.ProgramState == ProgramState.Playing && Current.Game?.CurrentMap != null;
    var inspectWindow = playing ? MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect : null;
    var currentTabs = inspectWindow?.CurTabs?.ToArray();

    return new
    {
      success = true,
      selectedObjects = playing ? Find.Selector?.NumSelected ?? 0 : 0,
      selectedPawns = SquadKitSelection.SelectedPawnCount,
      playing,
      colonistCount = selectedColonists.Count,
      gearPawnCount = gearPawns.Count,
      areaAssignableColonistCount = areaPawns.Count,
      areaAssignablePawnCount = areaPawns.Count,
      healthPolicyPawnCount = healthPawns.Count,
      shouldShowGroupTabs = SquadKitSelection.ShouldShowGroupTabs(),
      shouldShowGearTab = SquadKitSelection.ShouldShowGearTab(),
      shouldShowAreaTab = SquadKitSelection.ShouldShowAreaTab(),
      shouldShowHealthPolicyTab = SquadKitSelection.ShouldShowHealthPolicyTab(),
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
        equipment = BuildGearRows(gearPawns, SquadKitGearKind.Equipment, includeStackCount: false),
        apparel = BuildGearRows(gearPawns, SquadKitGearKind.Apparel, includeStackCount: false),
        inventory = BuildGearRows(gearPawns, SquadKitGearKind.Inventory, includeStackCount: true),
        areas = BuildAreaRows(areaPawns),
        health = BuildHealthRows(healthPawns)
      }
    };
  }

  [Tool("squadkit/open_group_tab", Description = "Open or close a SquadKit multi-colonist inspect tab for the current selection.")]
  public static object OpenGroupTab(
    [ToolParameter(Description = "Tab state to apply: gears, areas, health, or none.", Required = false, DefaultValue = "gears")] string tab = "gears")
  {
    var definition = SquadKitGroupTabs.DefinitionFor(tab) ?? SquadKitGroupTabs.DefinitionFor("gears");
    if (definition?.IsVisible() != true)
    {
      return new
      {
        success = false,
        error = "The requested SquadKit tab is not visible for the current selection.",
        requestedTab = tab,
        shouldShowGroupTabs = SquadKitSelection.ShouldShowGroupTabs(),
        shouldShowGearTab = SquadKitSelection.ShouldShowGearTab(),
        shouldShowAreaTab = SquadKitSelection.ShouldShowAreaTab(),
        shouldShowHealthPolicyTab = SquadKitSelection.ShouldShowHealthPolicyTab()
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

    var type = definition.TabType;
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
    if (pawns.Count == 0)
    {
      return new
      {
        success = false,
        error = "The current map has no eligible spawned colonists.",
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

  [Tool("squadkit/run_extended_pawn_support_validation", Description = "Create controlled mixed selections and validate SquadKit extended pawn tab eligibility in the live map.")]
  public static object RunExtendedPawnSupportValidation()
  {
    if (Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
    {
      return new
      {
        success = false,
        error = "No current playable map is loaded."
      };
    }

    var map = Find.CurrentMap;
    var assertions = new List<object>();
    var snapshots = new List<object>();
    var fixtures = new List<object>();
    var success = true;
    object partialSelfTend = null;
    Thing item = null;
    Pawn animal = null;
    Pawn mech = null;

    var colonists = map.mapPawns.FreeColonistsSpawned
      .Where(pawn => pawn != null && pawn.Destroyed == false && pawn.Dead == false && pawn.IsColonistPlayerControlled)
      .Take(2)
      .ToList();
    AddAssertion(assertions, ref success, "found at least two spawned colonists", colonists.Count >= 2, new { found = colonists.Count });
    if (colonists.Count < 2)
    {
      return new
      {
        success,
        assertions,
        snapshots,
        fixtures
      };
    }

    item = SpawnThingNear(ThingDefOf.Steel, colonists[0].Position, map);
    fixtures.Add(DescribeThing(item));

    SelectObjects(colonists[0], colonists[1]);
    var twoColonists = CaptureValidationState("two colonists");
    snapshots.Add(twoColonists);
    AddAssertion(assertions, ref success, "two colonists show all SquadKit tabs", twoColonists.shouldShowGearTab && twoColonists.shouldShowAreaTab && twoColonists.shouldShowHealthPolicyTab, twoColonists);
    AddAssertion(assertions, ref success, "two colonists use both pawns in each current tab", twoColonists.gearPawnCount == 2 && twoColonists.areaAssignablePawnCount == 2 && twoColonists.healthPolicyPawnCount == 2, twoColonists);

    SelectObjects(colonists[0], item);
    var colonistAndItem = CaptureValidationState("one colonist plus one item");
    snapshots.Add(colonistAndItem);
    AddAssertion(assertions, ref success, "one eligible colonist in a mixed multi-selection still shows all current colonist tabs", colonistAndItem.selectedObjects == 2 && colonistAndItem.gearPawnCount == 1 && colonistAndItem.areaAssignablePawnCount == 1 && colonistAndItem.healthPolicyPawnCount == 1 && colonistAndItem.shouldShowGearTab && colonistAndItem.shouldShowAreaTab && colonistAndItem.shouldShowHealthPolicyTab, colonistAndItem);

    var selfTendPawns = SquadKitHealthUtility.SelfTendPawns(SquadKitSelection.SelectedPawnsForHealthPolicyTab());
    var originalSelfTend = colonists[0].playerSettings?.selfTend == true;
    var selfTendAppliedCount = SquadKitHealthUtility.SetSelfTend(selfTendPawns, selfTend: true);
    SquadKitMessageUtility.ShowPartialActionResult("Set self-tend for", selfTendAppliedCount);
    if (colonists[0].playerSettings != null)
      colonists[0].playerSettings.selfTend = originalSelfTend;
    partialSelfTend = new
    {
      selectedObjects = SquadKitSelection.SelectedObjectCount,
      attemptedPawns = selfTendPawns.Count,
      appliedCount = selfTendAppliedCount,
      expectedPartialMessage = selfTendAppliedCount < SquadKitSelection.SelectedObjectCount
    };
    AddAssertion(assertions, ref success, "mixed-selection self-tend reports a partial action", selfTendAppliedCount < SquadKitSelection.SelectedObjectCount, partialSelfTend);

    animal = SpawnAreaAnimal(colonists[0], map, fixtures);
    AddAssertion(assertions, ref success, "spawned an area-capable colony animal", animal != null, animal != null ? DescribeThing(animal) : new { error = "No candidate animal supported allowed areas." });
    if (animal != null)
    {
      SelectObjects(animal, item);
      var animalAndItem = CaptureValidationState("one area-capable colony animal plus one item");
      snapshots.Add(animalAndItem);
      AddAssertion(assertions, ref success, "animal mixed selection shows Area only", animalAndItem.selectedObjects == 2 && animalAndItem.areaAssignablePawnCount == 1 && animalAndItem.gearPawnCount == 0 && animalAndItem.healthPolicyPawnCount == 0 && animalAndItem.shouldShowAreaTab && animalAndItem.shouldShowGearTab == false && animalAndItem.shouldShowHealthPolicyTab == false, animalAndItem);
    }

    mech = SpawnColonyMech(colonists[0], map, fixtures);
    AddAssertion(assertions, ref success, "spawned an overseen colony mech", mech != null, mech != null ? DescribeThing(mech) : new { error = "No candidate colony mech could be spawned and overseen." });
    if (mech != null)
    {
      SelectObjects(mech, item);
      var mechAndItem = CaptureValidationState("one overseen colony mech plus one item");
      snapshots.Add(mechAndItem);
      AddAssertion(assertions, ref success, "mech mixed selection shows Area and no Health", mechAndItem.selectedObjects == 2 && mechAndItem.areaAssignablePawnCount == 1 && mechAndItem.healthPolicyPawnCount == 0 && mechAndItem.shouldShowAreaTab && mechAndItem.shouldShowHealthPolicyTab == false, mechAndItem);
      AddAssertion(assertions, ref success, "mech Gear visibility follows visible gear data", mechAndItem.gearPawnCount == (HasVisibleGearData(mech) ? 1 : 0), mechAndItem);
    }

    CleanupValidationFixtures(colonists[0], item, animal, mech);

    return new
    {
      success,
      assertions,
      snapshots,
      fixtures,
      partialSelfTend
    };
  }

  sealed class ValidationState
  {
    public string label { get; set; }
    public int selectedObjects { get; set; }
    public int selectedPawns { get; set; }
    public int colonistCount { get; set; }
    public int gearPawnCount { get; set; }
    public int areaAssignablePawnCount { get; set; }
    public int healthPolicyPawnCount { get; set; }
    public bool shouldShowGearTab { get; set; }
    public bool shouldShowAreaTab { get; set; }
    public bool shouldShowHealthPolicyTab { get; set; }
    public bool shouldShowGroupTabs { get; set; }
    public object[] selected { get; set; }
    public object[] currentInspectTabs { get; set; }
  }

  static ValidationState CaptureValidationState(string label)
  {
    SquadKitSelection.InvalidateCache();
    var inspectWindow = MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect;
    var currentTabs = inspectWindow?.CurTabs?.ToArray();
    return new ValidationState
    {
      label = label,
      selectedObjects = SquadKitSelection.SelectedObjectCount,
      selectedPawns = SquadKitSelection.SelectedPawnCount,
      colonistCount = SquadKitSelection.SelectedColonistsForTabs().Count,
      gearPawnCount = SquadKitSelection.SelectedPawnsForGearTab().Count,
      areaAssignablePawnCount = SquadKitSelection.SelectedPawnsForAreaTab().Count,
      healthPolicyPawnCount = SquadKitSelection.SelectedPawnsForHealthPolicyTab().Count,
      shouldShowGearTab = SquadKitSelection.ShouldShowGearTab(),
      shouldShowAreaTab = SquadKitSelection.ShouldShowAreaTab(),
      shouldShowHealthPolicyTab = SquadKitSelection.ShouldShowHealthPolicyTab(),
      shouldShowGroupTabs = SquadKitSelection.ShouldShowGroupTabs(),
      selected = Find.Selector?.SelectedObjects?.OfType<Thing>().Select(DescribeThing).ToArray(),
      currentInspectTabs = currentTabs?.Select(tab => new
      {
        type = tab.GetType().FullName,
        label = SquadKitTabLabelUtility.LabelFor(tab),
        visible = tab.IsVisible
      }).ToArray()
    };
  }

  static void AddAssertion(List<object> assertions, ref bool success, string label, bool passed, object details)
  {
    if (passed == false)
      success = false;
    assertions.Add(new
    {
      label,
      passed,
      details
    });
  }

  static void SelectObjects(params Thing[] things)
  {
    var selector = Find.Selector;
    selector.ClearSelection();
    foreach (var thing in things)
    {
      if (thing?.Destroyed == false)
        selector.Select(thing, playSound: false, forceDesignatorDeselect: false);
    }
    SquadKitSelection.InvalidateCache();
  }

  static Thing SpawnThingNear(ThingDef def, IntVec3 near, Map map)
  {
    var thing = ThingMaker.MakeThing(def);
    thing.stackCount = Math.Min(def.stackLimit, 75);
    return GenSpawn.Spawn(thing, SpawnCellNear(near, map), map, WipeMode.Vanish);
  }

  static Pawn SpawnAreaAnimal(Pawn nearPawn, Map map, List<object> fixtures)
  {
    string[] candidateDefNames =
    [
      "Husky",
      "LabradorRetriever",
      "YorkshireTerrier",
      "Warg",
      "Cougar",
      "Megasloth"
    ];

    foreach (var defName in candidateDefNames)
    {
      var kindDef = DefDatabase<PawnKindDef>.GetNamedSilentFail(defName);
      if (kindDef == null)
        continue;

      var pawn = SpawnPawn(kindDef, Faction.OfPlayer, nearPawn.Position, map);
      fixtures.Add(DescribeThing(pawn));
      if (SquadKitSelection.SupportsAllowedAreas(pawn))
        return pawn;

      pawn.Destroy();
    }
    return null;
  }

  static Pawn SpawnColonyMech(Pawn overseer, Map map, List<object> fixtures)
  {
    if (ModsConfig.BiotechActive == false)
      return null;

    string[] candidateDefNames =
    [
      "Mech_Militor",
      "Mech_Lifter",
      "Mech_Constructoid",
      "Mech_Agrihand",
      "Mech_Cleansweeper"
    ];

    overseer.mechanitor ??= new Pawn_MechanitorTracker(overseer);
    foreach (var defName in candidateDefNames)
    {
      var kindDef = DefDatabase<PawnKindDef>.GetNamedSilentFail(defName);
      if (kindDef == null)
        continue;

      var mech = SpawnPawn(kindDef, Faction.OfPlayer, overseer.Position, map);
      if (overseer.relations.DirectRelationExists(PawnRelationDefOf.Overseer, mech) == false)
        overseer.relations.AddDirectRelation(PawnRelationDefOf.Overseer, mech);
      if (mech.relations.DirectRelationExists(PawnRelationDefOf.Overseer, overseer) == false)
        mech.relations.AddDirectRelation(PawnRelationDefOf.Overseer, overseer);
      if (overseer.mechanitor.ControlledPawns.Contains(mech) == false)
        overseer.mechanitor.ControlledPawns.Add(mech);

      fixtures.Add(DescribeThing(mech));
      if (mech.IsColonyMechPlayerControlled)
        return mech;

      mech.Destroy();
    }
    return null;
  }

  static Pawn SpawnPawn(PawnKindDef kindDef, Faction faction, IntVec3 near, Map map)
  {
    var pawn = PawnGenerator.GeneratePawn(kindDef, faction);
    return GenSpawn.Spawn(pawn, SpawnCellNear(near, map), map, WipeMode.Vanish) as Pawn;
  }

  static void CleanupValidationFixtures(Pawn overseer, params Thing[] things)
  {
    Find.Selector.ClearSelection();
    SquadKitSelection.InvalidateCache();

    foreach (var thing in things)
    {
      if (thing == null || thing.Destroyed)
        continue;

      if (thing is Pawn pawn)
      {
        overseer?.mechanitor?.ControlledPawns.Remove(pawn);
        if (overseer?.relations?.DirectRelationExists(PawnRelationDefOf.Overseer, pawn) == true)
          overseer.relations.TryRemoveDirectRelation(PawnRelationDefOf.Overseer, pawn);
        if (pawn.relations?.DirectRelationExists(PawnRelationDefOf.Overseer, overseer) == true)
          pawn.relations.TryRemoveDirectRelation(PawnRelationDefOf.Overseer, overseer);
      }

      thing.Destroy(DestroyMode.Vanish);
    }

    SquadKitSelection.InvalidateCache();
  }

  static IntVec3 SpawnCellNear(IntVec3 near, Map map)
  {
    return CellFinder.RandomClosewalkCellNear(near, map, 8, cell => cell.Standable(map) && cell.Fogged(map) == false);
  }

  static bool HasVisibleGearData(Pawn pawn)
  {
    return SquadKitGearUtility.ShouldShowInventory(pawn)
      || SquadKitGearUtility.ShouldShowEquipment(pawn)
      || SquadKitGearUtility.ShouldShowApparel(pawn)
      || SquadKitGearUtility.ShouldShowOverallArmor(pawn);
  }

  static object DescribeThing(Thing thing)
  {
    if (thing is Pawn pawn)
    {
      return new
      {
        kind = "pawn",
        thingId = pawn.ThingID,
        label = pawn.LabelShortCap,
        defName = pawn.def?.defName,
        kindDef = pawn.kindDef?.defName,
        faction = pawn.Faction?.Name,
        spawned = pawn.Spawned,
        dead = pawn.Dead,
        humanlike = pawn.RaceProps?.Humanlike == true,
        animal = pawn.RaceProps?.Animal == true,
        mechanoid = pawn.RaceProps?.IsMechanoid == true,
        colonist = pawn.IsColonistPlayerControlled,
        colonyMech = pawn.IsColonyMechPlayerControlled,
        supportsAllowedAreas = SquadKitSelection.SupportsAllowedAreas(pawn),
        visibleGearData = HasVisibleGearData(pawn)
      };
    }

    return new
    {
      kind = "thing",
      thingId = thing?.ThingID,
      label = thing?.LabelCap.ToString(),
      defName = thing?.def?.defName,
      spawned = thing?.Spawned == true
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
