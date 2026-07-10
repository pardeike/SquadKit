using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace SquadKit;

public sealed partial class SquadKitBridgeTools
{
  [Tool("squadkit/get_group_tabs_state", Description = "Read SquadKit group-tab visibility and aggregate row counts for the current mixed selection.")]
  public static object GetGroupTabsState()
  {
    var selectedColonists = SquadKitSelection.SelectedColonistsForTabs();
    var gearPawns = SquadKitSelection.SelectedPawnsForGearTab();
    var areaPawns = SquadKitSelection.SelectedPawnsForAreaTab();
    var healthPawns = SquadKitSelection.SelectedPawnsForHealthPolicyTab();
    var playing = Current.ProgramState == ProgramState.Playing && Current.Game?.CurrentMap != null;
    var inspectWindow = playing ? MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect : null;
    var currentTabs = inspectWindow?.CurTabs?.ToArray();
    var openGroupTab = SquadKitGroupTabMemory.OpenTabName(inspectWindow);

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
      openInspectTabType = inspectWindow?.OpenTabType?.FullName,
      openGroupTab,
      rememberedGroupTab = openGroupTab,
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

  [Tool("squadkit/open_group_tab", Description = "Open or close a SquadKit group inspect tab for the current mixed selection.")]
  public static object OpenGroupTab(
    [ToolParameter(Description = "Tab state to apply: gears, areas, health, or none.", Required = false, DefaultValue = "gears")] string tab = "gears")
  {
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
        rememberedGroupTab = SquadKitGroupTabMemory.OpenTabName(inspectWindow)
      };
    }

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

    var type = definition.TabType;
    var opened = InspectPaneUtility.OpenTab(type);
    var openGroupTab = SquadKitGroupTabMemory.OpenTabName(inspectWindow);

    return new
    {
      success = opened != null,
      tabType = type.FullName,
      openedType = opened?.GetType().FullName,
      openGroupTab,
      rememberedGroupTab = openGroupTab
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

  [Tool("squadkit/run_mixed_selection_tab_refinement_evidence", Description = "Run SquadKit mixed-selection tab visibility and open-tab transition validation with live RimWorld screenshots.")]
  public static async Task<RimBridgeEvidenceManifest> RunMixedSelectionTabRefinementEvidence(
    IRimBridgeContext ctx,
    CancellationToken cancellationToken,
    [ToolParameter(Description = "Capture live RimWorld screenshots for evidence.", Required = false, DefaultValue = true)] bool captureScreenshots = true,
    [ToolParameter(Description = "Prefix for screenshot file names.", Required = false, DefaultValue = "squadkit-tabs")] string screenshotPrefix = "squadkit-tabs")
  {
    var manifest = RimBridgeEvidence.CreateManifest("squadkit/mixed_selection_tab_refinement");
    manifest.modVersion = typeof(SquadKitBridgeTools).Assembly.GetName().Version?.ToString() ?? string.Empty;

    if (Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
    {
      manifest.errors.Add(new RimBridgeEvidenceError
      {
        stage = "setup",
        message = "No current playable map is loaded."
      });
      RimBridgeEvidence.Complete(manifest);
      return manifest;
    }

    var map = Find.CurrentMap;
    manifest.environment.mapId = map.uniqueID.ToString();
    manifest.environment.modVersion = manifest.modVersion;

    var fixtures = new List<object>();
    var cleanupThings = new List<Thing>();
    Thing item = null;
    Pawn cleanupOverseer = null;
    Pawn unsupportedPawn = null;
    Pawn animal = null;
    Pawn packAnimal = null;
    Pawn mech = null;
    var captureCounter = new EvidenceCaptureCounter { Value = 1 };
    var populationAdaptation = Find.StoryWatcher?.watcherPopAdaptation;
    var originalAdaptDays = populationAdaptation?.AdaptDays;

    try
    {
      var colonists = EnsureColonists(map, 2, fixtures, cleanupThings);
      AddEvidenceAssertion(manifest, "found or created at least two spawned player colonists", colonists.Count >= 2, new { found = colonists.Count, colonists = colonists.Select(DescribeThing).ToArray() });
      if (colonists.Count < 2)
      {
        RimBridgeEvidence.Complete(manifest);
        return manifest;
      }

      cleanupOverseer = SpawnPawn(PawnKindDefOf.Colonist, Faction.OfPlayer, colonists[0].Position, map);
      if (cleanupOverseer != null)
      {
        cleanupThings.Add(cleanupOverseer);
        fixtures.Add(DescribeThing(cleanupOverseer));
      }
      AddEvidenceAssertion(manifest, "spawned a dedicated mechanitor fixture", cleanupOverseer != null, cleanupOverseer != null ? DescribeThing(cleanupOverseer) : new { error = "No dedicated mechanitor fixture could be spawned." });

      item = SpawnThingNear(ThingDefOf.Steel, colonists[0].Position, map);
      cleanupThings.Add(item);
      fixtures.Add(DescribeThing(item));

      unsupportedPawn = SpawnUnsupportedPawn(colonists[0], map, fixtures);
      cleanupThings.Add(unsupportedPawn);
      AddEvidenceAssertion(manifest, "spawned unsupported selected pawn fixture", unsupportedPawn != null, unsupportedPawn != null ? DescribeThing(unsupportedPawn) : new { error = "No unsupported pawn could be spawned." });

      animal = SpawnAreaAnimal(colonists[0], map, fixtures);
      if (animal != null)
        cleanupThings.Add(animal);
      AddEvidenceAssertion(manifest, "spawned area-capable colony animal without Gear data", animal != null, animal != null ? DescribeThing(animal) : new { error = "No area-capable animal without Gear data could be spawned." });

      packAnimal = SpawnAreaAnimal(colonists[0], map, fixtures, carrySteel: true);
      if (packAnimal != null)
        cleanupThings.Add(packAnimal);
      AddEvidenceAssertion(manifest, "spawned loaded player pack animal fixture", packAnimal != null, packAnimal != null ? DescribeThing(packAnimal) : new { error = "No loaded player pack animal could be spawned." });

      mech = cleanupOverseer == null ? null : SpawnColonyMech(cleanupOverseer, map, fixtures);
      if (mech != null)
        cleanupThings.Add(mech);
      AddEvidenceAssertion(manifest, "spawned overseen colony mech fixture", mech != null, mech != null ? DescribeThing(mech) : new { error = "No overseen colony mech could be spawned." });

      var twoColonists = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility two colonists", colonists[0], colonists[1]);
      AddEvidenceAssertion(manifest, "two colonists show Gear Area and Health", twoColonists.shouldShowGearTab && twoColonists.shouldShowAreaTab && twoColonists.shouldShowHealthPolicyTab, twoColonists);

      var colonistAndItem = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility colonist plus item", colonists[0], item);
      AddEvidenceAssertion(manifest, "colonist plus item keeps applicable group tabs", colonistAndItem.selectedObjects == 2 && colonistAndItem.selectedPawns == 1 && colonistAndItem.shouldShowGearTab && colonistAndItem.shouldShowAreaTab && colonistAndItem.shouldShowHealthPolicyTab, colonistAndItem);

      if (unsupportedPawn != null)
      {
        var colonistAndUnsupported = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility colonist plus unsupported pawn", colonists[0], unsupportedPawn);
        AddEvidenceAssertion(manifest, "colonist plus unsupported pawn hides SquadKit tabs", colonistAndUnsupported.selectedPawns == 2 && colonistAndUnsupported.shouldShowGroupTabs == false, colonistAndUnsupported);

        var twoColonistsAndUnsupported = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility two colonists plus unsupported pawn", colonists[0], colonists[1], unsupportedPawn);
        AddEvidenceAssertion(manifest, "two colonists plus unsupported pawn keeps colonist-supported tabs", twoColonistsAndUnsupported.selectedPawns == 3 && twoColonistsAndUnsupported.gearPawnCount == 2 && twoColonistsAndUnsupported.areaAssignablePawnCount == 2 && twoColonistsAndUnsupported.healthPolicyPawnCount == 2 && twoColonistsAndUnsupported.shouldShowGearTab && twoColonistsAndUnsupported.shouldShowAreaTab && twoColonistsAndUnsupported.shouldShowHealthPolicyTab, twoColonistsAndUnsupported);
      }

      if (animal != null)
      {
        var animalAndItem = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility animal plus item", animal, item);
        AddEvidenceAssertion(manifest, "animal plus item shows Area and medical-care Health", animalAndItem.selectedPawns == 1 && animalAndItem.areaAssignablePawnCount == 1 && animalAndItem.healthPolicyPawnCount == 1 && animalAndItem.medicalCarePawnCount == 1 && animalAndItem.shouldShowAreaTab && animalAndItem.shouldShowGearTab == false && animalAndItem.shouldShowHealthPolicyTab, animalAndItem);

        if (unsupportedPawn != null)
        {
          var animalAndUnsupported = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility animal plus unsupported pawn", animal, unsupportedPawn);
          AddEvidenceAssertion(manifest, "animal plus unsupported pawn hides Area because only one pawn supports it", animalAndUnsupported.selectedPawns == 2 && animalAndUnsupported.areaAssignablePawnCount == 1 && animalAndUnsupported.shouldShowAreaTab == false, animalAndUnsupported);
        }

        var colonistAndAnimal = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility colonist plus animal", colonists[0], animal);
        AddEvidenceAssertion(manifest, "colonist plus animal shows Area and Health while Gear follows coverage", colonistAndAnimal.selectedPawns == 2 && colonistAndAnimal.areaAssignablePawnCount == 2 && colonistAndAnimal.healthPolicyPawnCount == 2 && colonistAndAnimal.shouldShowAreaTab && colonistAndAnimal.shouldShowGearTab == false && colonistAndAnimal.shouldShowHealthPolicyTab, colonistAndAnimal);
      }

      if (packAnimal != null)
      {
        var packAnimalAndItem = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility loaded pack animal plus item", packAnimal, item);
        var steelGroup = SquadKitGearUtility.BuildGroups(SquadKitSelection.SelectedPawnsForGearTab(), SquadKitGearKind.Inventory)
          .FirstOrDefault(group => group.FirstThing?.def == ThingDefOf.Steel);
        AddEvidenceAssertion(manifest, "loaded pack animal plus item shows Gear Area and Health", packAnimalAndItem.selectedPawns == 1 && packAnimalAndItem.gearPawnCount == 1 && packAnimalAndItem.areaAssignablePawnCount == 1 && packAnimalAndItem.healthPolicyPawnCount == 1 && packAnimalAndItem.medicalCarePawnCount == 1 && packAnimalAndItem.shouldShowGearTab && packAnimalAndItem.shouldShowAreaTab && packAnimalAndItem.shouldShowHealthPolicyTab, packAnimalAndItem);
        AddEvidenceAssertion(manifest, "loaded pack animal steel is aggregated and droppable", steelGroup?.PawnCount == 1 && steelGroup.TotalStackCount == 37 && SquadKitGearUtility.CanDropGroup(steelGroup, inventory: true), new { state = packAnimalAndItem, steel = steelGroup == null ? null : new { steelGroup.PawnCount, steelGroup.TotalStackCount, canDrop = SquadKitGearUtility.CanDropGroup(steelGroup, inventory: true) } });
      }

      if (mech != null)
      {
        var mechAndItem = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility mech plus item", mech, item);
        AddEvidenceAssertion(manifest, "mech plus item shows Area and hides Health", mechAndItem.selectedPawns == 1 && mechAndItem.shouldShowAreaTab && mechAndItem.shouldShowHealthPolicyTab == false, mechAndItem);
        AddEvidenceAssertion(manifest, "mech plus item Gear follows visible gear data", mechAndItem.shouldShowGearTab == HasVisibleGearData(mech), mechAndItem);

        var colonistAndMech = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility colonist plus mech", colonists[0], mech);
        AddEvidenceAssertion(manifest, "colonist plus mech Area and Health coverage", colonistAndMech.selectedPawns == 2 && colonistAndMech.shouldShowAreaTab && colonistAndMech.shouldShowHealthPolicyTab == false, colonistAndMech);
        AddEvidenceAssertion(manifest, "colonist plus mech Gear coverage", colonistAndMech.shouldShowGearTab == (colonistAndMech.gearPawnCount == colonistAndMech.selectedPawns || colonistAndMech.gearPawnCount >= 2), colonistAndMech);
      }

      await OpenSingleTabThenSelect(ctx, cancellationToken, typeof(RimWorld.ITab_Pawn_Gear), colonists[0], colonists[0], colonists[1]);
      var gearToGroup = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition vanilla gear to group gear", colonists[0], colonists[1]);
      AddEvidenceAssertion(manifest, "vanilla Gear maps to Group Gear", gearToGroup.openGroupTab == "gears", gearToGroup);

      OpenGroupTabForSelection(typeof(ITab_Pawn_GroupGears), colonists[0], colonists[1]);
      var groupGearOpen = CaptureValidationState("group gear open setup");
      AddEvidenceAssertion(manifest, "Group Gear opens for setup", groupGearOpen.openGroupTab == "gears", groupGearOpen);
      var groupGearToSingle = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition group gear to vanilla gear", colonists[0]);
      AddEvidenceAssertion(manifest, "Group Gear maps back to vanilla Gear", groupGearToSingle.openInspectTabType == typeof(RimWorld.ITab_Pawn_Gear).FullName && groupGearToSingle.openGroupTab == "none", groupGearToSingle);

      await OpenSingleTabThenSelect(ctx, cancellationToken, typeof(RimWorld.ITab_Pawn_Health), colonists[0], colonists[0], colonists[1]);
      var healthToGroup = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition vanilla health to group health", colonists[0], colonists[1]);
      AddEvidenceAssertion(manifest, "vanilla Health maps to Group Health", healthToGroup.openGroupTab == "health", healthToGroup);

      OpenGroupTabForSelection(typeof(ITab_Pawn_GroupHealth), colonists[0], colonists[1]);
      var groupHealthOpen = CaptureValidationState("group health open setup");
      AddEvidenceAssertion(manifest, "Group Health opens for setup", groupHealthOpen.openGroupTab == "health", groupHealthOpen);
      var groupHealthToSingle = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition group health to vanilla health", colonists[0]);
      AddEvidenceAssertion(manifest, "Group Health maps back to vanilla Health", groupHealthToSingle.openInspectTabType == typeof(RimWorld.ITab_Pawn_Health).FullName && groupHealthToSingle.openGroupTab == "none", groupHealthToSingle);

      if (unsupportedPawn != null)
      {
        await OpenSingleTabThenSelect(ctx, cancellationToken, typeof(RimWorld.ITab_Pawn_Health), colonists[0], colonists[0], unsupportedPawn);
        var healthToUnsupported = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition vanilla health to unsupported mixed selection", colonists[0], unsupportedPawn);
        AddEvidenceAssertion(manifest, "vanilla Health does not open SquadKit tabs for colonist plus unsupported pawn", healthToUnsupported.shouldShowGroupTabs == false && healthToUnsupported.openGroupTab == "none", healthToUnsupported);
      }

      if (animal != null)
      {
        await OpenSingleTabThenSelect(ctx, cancellationToken, typeof(RimWorld.ITab_Pawn_Health), colonists[0], colonists[0], animal);
        var healthToAnimal = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition vanilla health to animal-supported group", colonists[0], animal);
        AddEvidenceAssertion(manifest, "vanilla Health maps to Group Health for colonist plus animal", healthToAnimal.shouldShowAreaTab && healthToAnimal.shouldShowHealthPolicyTab && healthToAnimal.openGroupTab == "health", healthToAnimal);

        OpenGroupTabForSelection(typeof(ITab_Pawn_GroupAreas), colonists[0], animal);
        var areaOpen = CaptureValidationState("group area open setup");
        AddEvidenceAssertion(manifest, "Group Area opens for setup", areaOpen.openGroupTab == "areas", areaOpen);
        var areaToAnotherGroup = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition group area to another compatible group", colonists[0], colonists[1]);
        AddEvidenceAssertion(manifest, "Group Area persists across compatible groups", areaToAnotherGroup.openGroupTab == "areas", areaToAnotherGroup);

        OpenGroupTabForSelection(typeof(ITab_Pawn_GroupAreas), colonists[0], animal);
        var areaToSingle = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition group area to single pawn", colonists[0]);
        AddEvidenceAssertion(manifest, "Group Area closes on single pawn", areaToSingle.openGroupTab == "none", areaToSingle);

        OpenGroupTabForSelection(typeof(ITab_Pawn_GroupAreas), colonists[0], animal);
        Find.Selector.ClearSelection();
        SquadKitSelection.InvalidateCache();
        var deselected = CaptureValidationState("deselected");
        AddEvidenceAssertion(manifest, "deselect clears SquadKit open tab", deselected.openGroupTab == "none", deselected);
        var afterDeselectGroup = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition after deselect to valid group", colonists[0], colonists[1]);
        AddEvidenceAssertion(manifest, "reselecting valid group after deselect does not auto-open SquadKit tab", afterDeselectGroup.shouldShowGroupTabs && afterDeselectGroup.openGroupTab == "none", afterDeselectGroup);

        OpenGroupTabForSelection(typeof(ITab_Pawn_GroupGears), colonists[0], colonists[1]);
        var gearToAreaHealth = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition group gear to area-health group", colonists[0], animal);
        AddEvidenceAssertion(manifest, "Group Gear closes instead of switching to another visible group tab", gearToAreaHealth.shouldShowAreaTab && gearToAreaHealth.shouldShowHealthPolicyTab && gearToAreaHealth.shouldShowGearTab == false && gearToAreaHealth.openGroupTab == "none", gearToAreaHealth);

        OpenGroupTabForSelection(typeof(ITab_Pawn_GroupHealth), colonists[0], colonists[1]);
        var healthToAnimalGroup = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition group health to another health-compatible group", colonists[0], animal);
        AddEvidenceAssertion(manifest, "Group Health persists across another Health-compatible group", healthToAnimalGroup.shouldShowAreaTab && healthToAnimalGroup.shouldShowHealthPolicyTab && healthToAnimalGroup.openGroupTab == "health", healthToAnimalGroup);
      }

      manifest.environment.details = new
      {
        fixtures,
        captureCount = manifest.captures.Count,
        selectedMap = map.Parent?.Label ?? map.uniqueID.ToString()
      };
    }
    catch (Exception ex)
    {
      manifest.errors.Add(new RimBridgeEvidenceError
      {
        stage = "validation",
        message = ex.Message,
        details = ex.ToString()
      });
    }
    finally
    {
      var cleanupPawns = cleanupThings.OfType<Pawn>().Where(pawn => pawn != null).ToArray();
      CleanupValidationFixtures(cleanupOverseer, cleanupThings.Where(thing => thing != null).ToArray());
      if (populationAdaptation != null && originalAdaptDays.HasValue)
        populationAdaptation.Debug_OffsetAdaptDays(originalAdaptDays.Value - populationAdaptation.AdaptDays);
      var retainedPawns = cleanupPawns.Where(pawn => pawn.Spawned || Find.WorldPawns?.Contains(pawn) == true).Select(pawn => pawn.ThingID).ToArray();
      AddEvidenceAssertion(manifest, "validation pawns are removed from maps and WorldPawns", retainedPawns.Length == 0, new { fixturePawnCount = cleanupPawns.Length, retainedPawns });
    }

    RimBridgeEvidence.Complete(manifest);
    return manifest;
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
    Pawn baby = null;
    Pawn prisoner = null;
    Pawn ghoul = null;
    Pawn animal = null;
    Pawn mechOverseer = null;
    Pawn mech = null;
    Pawn anomalyEntity = null;
    Pawn drone = null;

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

    var populationAdaptation = Find.StoryWatcher?.watcherPopAdaptation;
    var originalAdaptDays = populationAdaptation?.AdaptDays;

    try
    {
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
      var selfTendAppliedCount = 0;
      try
      {
        selfTendAppliedCount = SquadKitHealthUtility.SetSelfTend(selfTendPawns, selfTend: true);
        SquadKitMessageUtility.ShowPartialActionResult("Set self-tend for", selfTendAppliedCount);
      }
      finally
      {
        if (colonists[0].playerSettings != null)
          colonists[0].playerSettings.selfTend = originalSelfTend;
      }
      partialSelfTend = new
      {
        selectedObjects = SquadKitSelection.SelectedObjectCount,
        attemptedPawns = selfTendPawns.Count,
        appliedCount = selfTendAppliedCount,
        expectedPartialMessage = selfTendAppliedCount < SquadKitSelection.SelectedObjectCount
      };
      AddAssertion(assertions, ref success, "mixed-selection self-tend reports a partial action", selfTendAppliedCount < SquadKitSelection.SelectedObjectCount, partialSelfTend);

      if (ModsConfig.BiotechActive)
      {
        baby = SpawnPlayerBaby(colonists[0], map, fixtures);
        AddAssertion(assertions, ref success, "spawned a player baby with otherwise-visible Gear data", baby != null && baby.DevelopmentalStage.Baby() && HasVisibleGearData(baby), baby != null ? DescribeThing(baby) : new { error = "No player baby could be spawned." });
        if (baby != null)
        {
          SelectObjects(baby, item);
          var babyAndItem = CaptureValidationState("one player baby plus one item");
          snapshots.Add(babyAndItem);
          AddAssertion(assertions, ref success, "baby Gear remains excluded while medical-care Health is visible", babyAndItem.selectedObjects == 2 && babyAndItem.selectedPawns == 1 && babyAndItem.colonistCount == 0 && babyAndItem.gearPawnCount == 0 && babyAndItem.healthPolicyPawnCount == 1 && babyAndItem.foodPolicyPawnCount == 0 && babyAndItem.medicalCarePawnCount == 1 && babyAndItem.selfTendPawnCount == 0 && babyAndItem.shouldShowGearTab == false && babyAndItem.shouldShowHealthPolicyTab, babyAndItem);
        }
      }

      prisoner = SpawnColonyPrisoner(colonists[0], map, fixtures);
      AddAssertion(assertions, ref success, "spawned a colony prisoner eligible for vanilla medical care", prisoner != null && prisoner.IsPrisonerOfColony && prisoner.HostFaction == Faction.OfPlayer && SquadKitHealthUtility.CanUseMedicalCare(prisoner), prisoner != null ? DescribeThing(prisoner) : new { error = "No colony prisoner could be spawned." });
      if (prisoner != null)
      {
        SelectObjects(prisoner, item);
        var prisonerAndItem = CaptureValidationState("one colony prisoner plus one item");
        snapshots.Add(prisonerAndItem);
        AddAssertion(assertions, ref success, "colony prisoner shows Health without player-faction Gear", prisonerAndItem.selectedObjects == 2 && prisonerAndItem.selectedPawns == 1 && prisonerAndItem.colonistCount == 0 && prisonerAndItem.gearPawnCount == 0 && prisonerAndItem.healthPolicyPawnCount == 1 && prisonerAndItem.medicalCarePawnCount == 1 && prisonerAndItem.shouldShowGearTab == false && prisonerAndItem.shouldShowHealthPolicyTab, prisonerAndItem);
      }

      if (ModsConfig.AnomalyActive)
      {
        ghoul = SpawnPlayerGhoul(colonists[0], map, fixtures);
        AddAssertion(assertions, ref success, "spawned a player Ghoul eligible for vanilla medical care", ghoul != null && ghoul.IsMutant && ghoul.mutant?.Def?.defName == "Ghoul" && SquadKitHealthUtility.CanUseMedicalCare(ghoul), ghoul != null ? DescribeThing(ghoul) : new { error = "No player Ghoul could be spawned." });
        if (ghoul != null)
        {
          SelectObjects(ghoul, item);
          var ghoulAndItem = CaptureValidationState("one player Ghoul plus one item");
          snapshots.Add(ghoulAndItem);
          AddAssertion(assertions, ref success, "player Ghoul Health follows medical-care eligibility instead of colonist eligibility", ghoulAndItem.selectedObjects == 2 && ghoulAndItem.selectedPawns == 1 && ghoulAndItem.colonistCount == 0 && ghoulAndItem.healthPolicyPawnCount == 1 && ghoulAndItem.medicalCarePawnCount == 1 && ghoulAndItem.shouldShowHealthPolicyTab, ghoulAndItem);
        }
      }

      animal = SpawnAreaAnimal(colonists[0], map, fixtures, carrySteel: true);
      AddAssertion(assertions, ref success, "spawned an area-capable player animal carrying steel", animal != null && HasVisibleGearData(animal) && SquadKitHealthUtility.CanUseMedicalCare(animal), animal != null ? DescribeThing(animal) : new { error = "No loaded area-capable player animal could be spawned." });
      if (animal != null)
      {
        SelectObjects(animal, item);
        var animalAndItem = CaptureValidationState("one loaded player animal plus one item");
        snapshots.Add(animalAndItem);
        var steelGroup = SquadKitGearUtility.BuildGroups(SquadKitSelection.SelectedPawnsForGearTab(), SquadKitGearKind.Inventory)
          .FirstOrDefault(group => group.FirstThing?.def == ThingDefOf.Steel);
        AddAssertion(assertions, ref success, "loaded player animal shows Gear Area and medical-care Health", animalAndItem.selectedObjects == 2 && animalAndItem.areaAssignablePawnCount == 1 && animalAndItem.gearPawnCount == 1 && animalAndItem.healthPolicyPawnCount == 1 && animalAndItem.medicalCarePawnCount == 1 && animalAndItem.shouldShowAreaTab && animalAndItem.shouldShowGearTab && animalAndItem.shouldShowHealthPolicyTab, animalAndItem);
        AddAssertion(assertions, ref success, "loaded player animal steel is aggregated and droppable", steelGroup?.PawnCount == 1 && steelGroup.TotalStackCount == 37 && SquadKitGearUtility.CanDropGroup(steelGroup, inventory: true), new { state = animalAndItem, steel = steelGroup == null ? null : new { steelGroup.PawnCount, steelGroup.TotalStackCount, canDrop = SquadKitGearUtility.CanDropGroup(steelGroup, inventory: true) } });
      }

      mechOverseer = SpawnPawn(PawnKindDefOf.Colonist, Faction.OfPlayer, colonists[0].Position, map);
      if (mechOverseer != null)
        fixtures.Add(DescribeThing(mechOverseer));
      AddAssertion(assertions, ref success, "spawned a dedicated mechanitor fixture", mechOverseer != null, mechOverseer != null ? DescribeThing(mechOverseer) : new { error = "No dedicated mechanitor fixture could be spawned." });

      mech = mechOverseer == null ? null : SpawnColonyMech(mechOverseer, map, fixtures);
      AddAssertion(assertions, ref success, "spawned an overseen colony mech", mech != null, mech != null ? DescribeThing(mech) : new { error = "No candidate colony mech could be spawned and overseen." });
      if (mech != null)
      {
        SelectObjects(mech, item);
        var mechAndItem = CaptureValidationState("one overseen colony mech plus one item");
        snapshots.Add(mechAndItem);
        AddAssertion(assertions, ref success, "mech mixed selection shows Area and no Health", mechAndItem.selectedObjects == 2 && mechAndItem.areaAssignablePawnCount == 1 && mechAndItem.healthPolicyPawnCount == 0 && mechAndItem.shouldShowAreaTab && mechAndItem.shouldShowHealthPolicyTab == false, mechAndItem);
        AddAssertion(assertions, ref success, "mech Gear visibility follows visible gear data", mechAndItem.gearPawnCount == (HasVisibleGearData(mech) ? 1 : 0), mechAndItem);
      }

      if (ModsConfig.AnomalyActive)
      {
        anomalyEntity = SpawnExcludedPlayerPawn(colonists[0], map, fixtures, ["Sightstealer", "Gorehulk", "Devourer", "Chimera"], pawn => pawn.RaceProps?.IsAnomalyEntity == true);
        AddAssertion(assertions, ref success, "spawned a player-faction Anomaly entity with visible Gear data", anomalyEntity != null, anomalyEntity != null ? DescribeThing(anomalyEntity) : new { error = "No visible-Gear Anomaly entity fixture could be spawned." });
        if (anomalyEntity != null)
          AssertGearExclusionWithIndependentHealth(assertions, snapshots, ref success, anomalyEntity, item, "Anomaly entity");
      }

      if (ModsConfig.OdysseyActive)
      {
        drone = SpawnExcludedPlayerPawn(colonists[0], map, fixtures, ["Drone_Sentry", "Drone_Hunter", "Drone_Wasp"], pawn => pawn.RaceProps?.IsDrone == true);
        AddAssertion(assertions, ref success, "spawned a player-faction Odyssey drone with visible Gear data", drone != null, drone != null ? DescribeThing(drone) : new { error = "No visible-Gear Odyssey drone fixture could be spawned." });
        if (drone != null)
          AssertGearExclusionWithIndependentHealth(assertions, snapshots, ref success, drone, item, "Odyssey drone");
      }
    }
    finally
    {
      CleanupValidationFixtures(mechOverseer, item, baby, prisoner, ghoul, animal, mechOverseer, mech, anomalyEntity, drone);
      if (populationAdaptation != null && originalAdaptDays.HasValue)
        populationAdaptation.Debug_OffsetAdaptDays(originalAdaptDays.Value - populationAdaptation.AdaptDays);
    }

    var fixturePawns = new[] { baby, prisoner, ghoul, animal, mechOverseer, mech, anomalyEntity, drone }
      .Where(pawn => pawn != null)
      .ToArray();
    var retainedFixturePawns = fixturePawns
      .Where(pawn => pawn.Spawned || Find.WorldPawns?.Contains(pawn) == true)
      .Select(pawn => pawn.ThingID)
      .ToArray();
    AddAssertion(assertions, ref success, "validation pawns are removed from maps and WorldPawns", retainedFixturePawns.Length == 0, new { fixturePawnCount = fixturePawns.Length, retainedFixturePawns });

    return new
    {
      success,
      assertions,
      snapshots,
      fixtures,
      partialSelfTend
    };
  }

  sealed class EvidenceCaptureCounter
  {
    public int Value { get; set; }
  }

  static async Task<ValidationState> CaptureEvidenceState(
    IRimBridgeContext ctx,
    CancellationToken cancellationToken,
    RimBridgeEvidenceManifest manifest,
    EvidenceCaptureCounter captureCounter,
    bool captureScreenshots,
    string screenshotPrefix,
    string label,
    params Thing[] things)
  {
    SelectObjects(things);
    await ctx.Game.NextFrameAsync(cancellationToken);

    var state = CaptureValidationState(label);
    await ctx.Game.NextFrameAsync(cancellationToken);

    if (captureScreenshots)
    {
      var fileName = $"{screenshotPrefix}-{captureCounter.Value:00}-{SanitizeFileName(label)}";
      captureCounter.Value++;
      var shot = await ctx.Tools.CallAsync(
        "rimworld/take_screenshot",
        new
        {
          fileName,
          includeTargets = true,
          suppressMessage = true
        },
        new RimBridgeToolCallOptions { TimeoutMs = 15000 },
        cancellationToken);
      manifest.assertions.Add(RimBridgeEvidence.ToolSucceeded($"screenshot {label}", shot));
      manifest.captures.Add(new RimBridgeEvidenceCapture
      {
        success = shot.Succeeded(),
        label = label,
        kind = "full_screen",
        path = shot.TryReadResult<string>(out var path, "path") ? path : string.Empty,
        capturedAtUtc = DateTimeOffset.UtcNow,
        details = new
        {
          state,
          screenshot = shot.Result
        }
      });
    }

    return state;
  }

  static void AddEvidenceAssertion(RimBridgeEvidenceManifest manifest, string name, bool passed, object details)
  {
    manifest.assertions.Add(RimBridgeEvidence.IsTrue(name, passed, details: details));
  }

  static List<Pawn> EnsureColonists(Map map, int count, List<object> fixtures, List<Thing> cleanupThings)
  {
    var colonists = map.mapPawns.FreeColonistsSpawned
      .Where(pawn => pawn != null && pawn.Destroyed == false && pawn.Dead == false && pawn.IsColonistPlayerControlled)
      .Take(count)
      .ToList();

    while (colonists.Count < count)
    {
      var near = colonists.FirstOrDefault()?.Position ?? map.Center;
      var pawn = SpawnPawn(PawnKindDefOf.Colonist, Faction.OfPlayer, near, map);
      if (pawn == null)
        break;

      cleanupThings.Add(pawn);
      fixtures.Add(DescribeThing(pawn));
      colonists.Add(pawn);
    }

    return colonists;
  }

  static Pawn SpawnUnsupportedPawn(Pawn nearPawn, Map map, List<object> fixtures)
  {
    var pawn = SpawnPawn(PawnKindDefOf.Colonist, null, nearPawn.Position, map);
    if (pawn != null)
      fixtures.Add(DescribeThing(pawn));
    return pawn;
  }

  static async Task OpenSingleTabThenSelect(IRimBridgeContext ctx, CancellationToken cancellationToken, Type vanillaTabType, Pawn singlePawn, params Thing[] nextSelection)
  {
    SelectObjects(singlePawn);
    _ = (MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect)?.CurTabs?.ToArray();
    InspectPaneUtility.OpenTab(vanillaTabType);
    await ctx.Game.NextFrameAsync(cancellationToken);

    SelectObjects(nextSelection);
    await ctx.Game.NextFrameAsync(cancellationToken);
  }

  static void OpenGroupTabForSelection(Type groupTabType, params Thing[] things)
  {
    SelectObjects(things);
    _ = (MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect)?.CurTabs?.ToArray();
    InspectPaneUtility.OpenTab(groupTabType);
    _ = (MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect)?.CurTabs?.ToArray();
  }

  static string SanitizeFileName(string label)
  {
    var chars = label
      .ToLowerInvariant()
      .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
      .ToArray();
    var text = new string(chars).Trim('-');
    while (text.Contains("--"))
      text = text.Replace("--", "-");
    return string.IsNullOrEmpty(text) ? "capture" : text;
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
    public int foodPolicyPawnCount { get; set; }
    public int medicalCarePawnCount { get; set; }
    public int selfTendPawnCount { get; set; }
    public bool shouldShowGearTab { get; set; }
    public bool shouldShowAreaTab { get; set; }
    public bool shouldShowHealthPolicyTab { get; set; }
    public bool shouldShowGroupTabs { get; set; }
    public string openInspectTabType { get; set; }
    public string openGroupTab { get; set; }
    public string rememberedGroupTab { get; set; }
    public string[] visibleGroupTabs { get; set; }
    public object[] inventoryRows { get; set; }
    public object[] selected { get; set; }
    public object[] currentInspectTabs { get; set; }
  }

  static ValidationState CaptureValidationState(string label)
  {
    SquadKitSelection.InvalidateCache();
    var inspectWindow = MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect;
    var currentTabs = inspectWindow?.CurTabs?.ToArray();
    var openGroupTab = SquadKitGroupTabMemory.OpenTabName(inspectWindow);
    var gearPawns = SquadKitSelection.SelectedPawnsForGearTab();
    var healthPawns = SquadKitSelection.SelectedPawnsForHealthPolicyTab();
    return new ValidationState
    {
      label = label,
      selectedObjects = SquadKitSelection.SelectedObjectCount,
      selectedPawns = SquadKitSelection.SelectedPawnCount,
      colonistCount = SquadKitSelection.SelectedColonistsForTabs().Count,
      gearPawnCount = gearPawns.Count,
      areaAssignablePawnCount = SquadKitSelection.SelectedPawnsForAreaTab().Count,
      healthPolicyPawnCount = healthPawns.Count,
      foodPolicyPawnCount = SquadKitHealthUtility.FoodPolicyPawns(healthPawns).Count,
      medicalCarePawnCount = SquadKitHealthUtility.MedicalCarePawns(healthPawns).Count,
      selfTendPawnCount = SquadKitHealthUtility.SelfTendPawns(healthPawns).Count,
      shouldShowGearTab = SquadKitSelection.ShouldShowGearTab(),
      shouldShowAreaTab = SquadKitSelection.ShouldShowAreaTab(),
      shouldShowHealthPolicyTab = SquadKitSelection.ShouldShowHealthPolicyTab(),
      shouldShowGroupTabs = SquadKitSelection.ShouldShowGroupTabs(),
      openInspectTabType = inspectWindow?.OpenTabType?.FullName,
      openGroupTab = openGroupTab,
      rememberedGroupTab = openGroupTab,
      visibleGroupTabs = currentTabs?
        .Where(SquadKitGroupTabs.IsGroupTab)
        .Select(tab => SquadKitGroupTabs.NameFor(SquadKitGroupTabs.KindFor(tab.GetType())))
        .ToArray(),
      inventoryRows = BuildGearRows(gearPawns, SquadKitGearKind.Inventory, includeStackCount: true),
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

  static Pawn SpawnPlayerBaby(Pawn nearPawn, Map map, List<object> fixtures)
  {
    if (ModsConfig.BiotechActive == false)
      return null;

    var request = new PawnGenerationRequest(
      PawnKindDefOf.Colonist,
      Faction.OfPlayer,
      forceGenerateNewPawn: true,
      allowDowned: true,
      canGeneratePawnRelations: false,
      allowFood: false,
      allowAddictions: false,
      fixedBiologicalAge: 1f,
      fixedChronologicalAge: 1f,
      developmentalStages: DevelopmentalStage.Baby,
      forceNoGear: true);
    var pawn = GenSpawn.Spawn(PawnGenerator.GeneratePawn(request), SpawnCellNear(nearPawn.Position, map), map, WipeMode.Vanish) as Pawn;
    if (pawn != null)
      fixtures.Add(DescribeThing(pawn));
    return pawn;
  }

  static Pawn SpawnColonyPrisoner(Pawn nearPawn, Map map, List<object> fixtures)
  {
    var faction = Find.FactionManager.FirstFactionOfDef(FactionDefOf.Pirate)
      ?? Find.FactionManager.FirstFactionOfDef(FactionDefOf.OutlanderRough)
      ?? Faction.OfAncientsHostile;
    var pawn = SpawnPawn(PawnKindDefOf.Colonist, faction, nearPawn.Position, map);
    pawn?.guest?.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
    if (pawn?.IsPrisonerOfColony == true)
    {
      fixtures.Add(DescribeThing(pawn));
      return pawn;
    }

    DestroyAndDiscardFixturePawn(pawn);
    return null;
  }

  static Pawn SpawnPlayerGhoul(Pawn nearPawn, Map map, List<object> fixtures)
  {
    if (ModsConfig.AnomalyActive == false)
      return null;

    var kindDef = DefDatabase<PawnKindDef>.GetNamedSilentFail("Ghoul");
    if (kindDef == null)
      return null;

    var pawn = SpawnPawn(kindDef, Faction.OfPlayer, nearPawn.Position, map);
    if (pawn != null)
      fixtures.Add(DescribeThing(pawn));
    return pawn;
  }

  static Pawn SpawnExcludedPlayerPawn(Pawn nearPawn, Map map, List<object> fixtures, string[] candidateDefNames, Func<Pawn, bool> exclusionPredicate)
  {
    foreach (var defName in candidateDefNames)
    {
      var kindDef = DefDatabase<PawnKindDef>.GetNamedSilentFail(defName);
      if (kindDef == null)
        continue;

      var pawn = SpawnPawn(kindDef, Faction.OfPlayer, nearPawn.Position, map);
      var hasVisibleGearData = HasVisibleGearData(pawn) || TryAddInventoryThing(pawn, ThingDefOf.Steel, 11);
      if (pawn?.Faction == Faction.OfPlayer && exclusionPredicate(pawn) && hasVisibleGearData && HasVisibleGearData(pawn))
      {
        fixtures.Add(DescribeThing(pawn));
        return pawn;
      }

      DestroyAndDiscardFixturePawn(pawn);
    }
    return null;
  }

  static void AssertGearExclusionWithIndependentHealth(List<object> assertions, List<object> snapshots, ref bool success, Pawn pawn, Thing item, string label)
  {
    var canUseHealthControl = SquadKitHealthUtility.CanUseFoodPolicy(pawn)
      || SquadKitHealthUtility.CanUseMedicalCare(pawn)
      || SquadKitHealthUtility.CanUseSelfTend(pawn);
    SelectObjects(pawn, item);
    var state = CaptureValidationState($"one player-faction {label} plus one item");
    snapshots.Add(state);
    AddAssertion(assertions, ref success, $"{label} remains explicitly excluded from Gear", state.selectedObjects == 2 && state.selectedPawns == 1 && state.gearPawnCount == 0 && state.shouldShowGearTab == false, state);
    AddAssertion(assertions, ref success, $"{label} Health follows its own control predicates", state.healthPolicyPawnCount == (canUseHealthControl ? 1 : 0) && state.shouldShowHealthPolicyTab == canUseHealthControl, state);
  }

  static Pawn SpawnAreaAnimal(Pawn nearPawn, Map map, List<object> fixtures, bool carrySteel = false)
  {
    string[] candidateDefNames = carrySteel
      ? ["Muffalo", "Bison", "Dromedary", "Yak", "Horse", "Donkey", "Elephant", "Alpaca", "Mastodon"]
      : ["Husky", "LabradorRetriever", "YorkshireTerrier", "Warg", "Cougar", "Megasloth"];

    foreach (var defName in candidateDefNames)
    {
      var kindDef = DefDatabase<PawnKindDef>.GetNamedSilentFail(defName);
      if (kindDef == null)
        continue;

      var pawn = SpawnPawn(kindDef, Faction.OfPlayer, nearPawn.Position, map);
      var hasExpectedGearData = carrySteel
        ? TryAddInventoryThing(pawn, ThingDefOf.Steel, 37)
        : HasVisibleGearData(pawn) == false;
      var hasExpectedRace = carrySteel == false || pawn.RaceProps?.packAnimal == true;
      if (SquadKitSelection.SupportsAllowedAreas(pawn) && hasExpectedRace && hasExpectedGearData)
      {
        fixtures.Add(DescribeThing(pawn));
        return pawn;
      }

      DestroyAndDiscardFixturePawn(pawn);
    }
    return null;
  }

  static bool TryAddInventoryThing(Pawn pawn, ThingDef def, int stackCount)
  {
    if (pawn?.inventory?.innerContainer == null || def == null)
      return false;

    var thing = ThingMaker.MakeThing(def);
    thing.stackCount = Math.Min(def.stackLimit, stackCount);
    if (pawn.inventory.innerContainer.TryAdd(thing, canMergeWithExistingStacks: false))
      return true;

    thing.Destroy();
    return false;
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

      var mech = GenerateFixturePawn(kindDef, Faction.OfPlayer);
      if (overseer.relations.DirectRelationExists(PawnRelationDefOf.Overseer, mech) == false)
        overseer.relations.AddDirectRelation(PawnRelationDefOf.Overseer, mech);
      if (mech.relations.DirectRelationExists(PawnRelationDefOf.Overseer, overseer) == false)
        mech.relations.AddDirectRelation(PawnRelationDefOf.Overseer, overseer);
      if (overseer.mechanitor.ControlledPawns.Contains(mech) == false)
        overseer.mechanitor.ControlledPawns.Add(mech);
      if (overseer.mechanitor.GetControlGroup(mech) == null)
        overseer.mechanitor.AssignPawnControlGroup(mech);

      GenSpawn.Spawn(mech, SpawnCellNear(overseer.Position, map), map, WipeMode.Vanish);

      fixtures.Add(DescribeThing(mech));
      if (mech.IsColonyMechPlayerControlled)
        return mech;

      RemoveMechFixtureState(overseer, mech);
      DestroyAndDiscardFixturePawn(mech);
    }
    return null;
  }

  static Pawn SpawnPawn(PawnKindDef kindDef, Faction faction, IntVec3 near, Map map)
  {
    var pawn = GenerateFixturePawn(kindDef, faction);
    return GenSpawn.Spawn(pawn, SpawnCellNear(near, map), map, WipeMode.Vanish) as Pawn;
  }

  static Pawn GenerateFixturePawn(PawnKindDef kindDef, Faction faction)
  {
    var request = new PawnGenerationRequest(
      kindDef,
      faction,
      forceGenerateNewPawn: true,
      canGeneratePawnRelations: false,
      allowFood: false,
      allowAddictions: false,
      forceNoGear: true);
    return PawnGenerator.GeneratePawn(request);
  }

  static void DestroyAndDiscardFixturePawn(Pawn pawn)
  {
    if (pawn == null)
      return;
    if (pawn.Destroyed == false)
      pawn.Destroy(DestroyMode.Vanish);
    if (Find.WorldPawns?.Contains(pawn) == true)
      Find.WorldPawns.RemoveAndDiscardPawnViaGC(pawn);
  }

  static void CleanupValidationFixtures(Pawn overseer, params Thing[] things)
  {
    Find.Selector.ClearSelection();
    SquadKitSelection.InvalidateCache();

    foreach (var pawn in things.OfType<Pawn>())
      RemoveMechFixtureState(overseer, pawn);

    foreach (var thing in things)
    {
      if (thing == null)
        continue;

      if (thing is Pawn pawn)
      {
        DestroyAndDiscardFixturePawn(pawn);
        continue;
      }

      if (thing.Destroyed == false)
        thing.Destroy(DestroyMode.Vanish);
    }

    SquadKitSelection.InvalidateCache();
  }

  static void RemoveMechFixtureState(Pawn overseer, Pawn pawn)
  {
    if (pawn == null)
      return;

    overseer?.mechanitor?.GetControlGroup(pawn)?.TryUnassign(pawn);
    overseer?.mechanitor?.ControlledPawns.Remove(pawn);
    if (overseer?.relations?.DirectRelationExists(PawnRelationDefOf.Overseer, pawn) == true)
      overseer.relations.TryRemoveDirectRelation(PawnRelationDefOf.Overseer, pawn);
    if (overseer != null && pawn.relations?.DirectRelationExists(PawnRelationDefOf.Overseer, overseer) == true)
      pawn.relations.TryRemoveDirectRelation(PawnRelationDefOf.Overseer, overseer);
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
        hostFaction = pawn.HostFaction?.Name,
        spawned = pawn.Spawned,
        dead = pawn.Dead,
        humanlike = pawn.RaceProps?.Humanlike == true,
        animal = pawn.RaceProps?.Animal == true,
        packAnimal = pawn.RaceProps?.packAnimal == true,
        mechanoid = pawn.RaceProps?.IsMechanoid == true,
        anomalyEntity = pawn.RaceProps?.IsAnomalyEntity == true,
        drone = pawn.RaceProps?.IsDrone == true,
        mutant = pawn.IsMutant,
        mutantDef = pawn.mutant?.Def?.defName,
        prisoner = pawn.IsPrisonerOfColony,
        colonist = pawn.IsColonistPlayerControlled,
        colonyMech = pawn.IsColonyMechPlayerControlled,
        supportsAllowedAreas = SquadKitSelection.SupportsAllowedAreas(pawn),
        visibleGearData = HasVisibleGearData(pawn),
        canUseFoodPolicy = SquadKitHealthUtility.CanUseFoodPolicy(pawn),
        canUseMedicalCare = SquadKitHealthUtility.CanUseMedicalCare(pawn),
        canUseSelfTend = SquadKitHealthUtility.CanUseSelfTend(pawn)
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
