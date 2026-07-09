using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

  [Tool("squadkit/open_group_tab", Description = "Open or close a SquadKit multi-colonist inspect tab for the current selection.")]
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
    Pawn_MechanitorTracker cleanupOriginalMechanitor = null;
    Pawn unsupportedPawn = null;
    Pawn animal = null;
    Pawn mech = null;
    var captureCounter = new EvidenceCaptureCounter { Value = 1 };

    try
    {
      var colonists = EnsureColonists(map, 2, fixtures, cleanupThings);
      cleanupOverseer = colonists.FirstOrDefault();
      cleanupOriginalMechanitor = cleanupOverseer?.mechanitor;
      AddEvidenceAssertion(manifest, "found or created at least two spawned player colonists", colonists.Count >= 2, new { found = colonists.Count, colonists = colonists.Select(DescribeThing).ToArray() });
      if (colonists.Count < 2)
      {
        RimBridgeEvidence.Complete(manifest);
        return manifest;
      }

      item = SpawnThingNear(ThingDefOf.Steel, colonists[0].Position, map);
      cleanupThings.Add(item);
      fixtures.Add(DescribeThing(item));

      unsupportedPawn = SpawnUnsupportedPawn(colonists[0], map, fixtures);
      cleanupThings.Add(unsupportedPawn);
      AddEvidenceAssertion(manifest, "spawned unsupported selected pawn fixture", unsupportedPawn != null, unsupportedPawn != null ? DescribeThing(unsupportedPawn) : new { error = "No unsupported pawn could be spawned." });

      animal = SpawnAreaAnimal(colonists[0], map, fixtures);
      if (animal != null)
        cleanupThings.Add(animal);
      AddEvidenceAssertion(manifest, "spawned area-capable colony animal fixture", animal != null, animal != null ? DescribeThing(animal) : new { error = "No area-capable animal could be spawned." });

      mech = SpawnColonyMech(colonists[0], map, fixtures);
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
        AddEvidenceAssertion(manifest, "animal plus item shows Area only", animalAndItem.selectedPawns == 1 && animalAndItem.shouldShowAreaTab && animalAndItem.shouldShowGearTab == false && animalAndItem.shouldShowHealthPolicyTab == false, animalAndItem);

        if (unsupportedPawn != null)
        {
          var animalAndUnsupported = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility animal plus unsupported pawn", animal, unsupportedPawn);
          AddEvidenceAssertion(manifest, "animal plus unsupported pawn hides Area because only one pawn supports it", animalAndUnsupported.selectedPawns == 2 && animalAndUnsupported.areaAssignablePawnCount == 1 && animalAndUnsupported.shouldShowAreaTab == false, animalAndUnsupported);
        }

        var colonistAndAnimal = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "visibility colonist plus animal", colonists[0], animal);
        AddEvidenceAssertion(manifest, "colonist plus animal shows Area and hides Gear Health under coverage rule", colonistAndAnimal.selectedPawns == 2 && colonistAndAnimal.shouldShowAreaTab && colonistAndAnimal.shouldShowGearTab == false && colonistAndAnimal.shouldShowHealthPolicyTab == false, colonistAndAnimal);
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
        var healthToAreaOnly = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition vanilla health to area-only group", colonists[0], animal);
        AddEvidenceAssertion(manifest, "vanilla Health does not fall through to Group Area", healthToAreaOnly.shouldShowAreaTab && healthToAreaOnly.openGroupTab == "none", healthToAreaOnly);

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
        var gearToAreaOnly = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition group gear to area-only group", colonists[0], animal);
        AddEvidenceAssertion(manifest, "Group Gear closes instead of switching to Group Area", gearToAreaOnly.shouldShowAreaTab && gearToAreaOnly.shouldShowGearTab == false && gearToAreaOnly.openGroupTab == "none", gearToAreaOnly);

        OpenGroupTabForSelection(typeof(ITab_Pawn_GroupHealth), colonists[0], colonists[1]);
        var healthToAreaOnlyGroup = await CaptureEvidenceState(ctx, cancellationToken, manifest, captureCounter, captureScreenshots, screenshotPrefix, "transition group health to area-only group", colonists[0], animal);
        AddEvidenceAssertion(manifest, "Group Health closes instead of switching to Group Area", healthToAreaOnlyGroup.shouldShowAreaTab && healthToAreaOnlyGroup.shouldShowHealthPolicyTab == false && healthToAreaOnlyGroup.openGroupTab == "none", healthToAreaOnlyGroup);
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
      CleanupValidationFixtures(cleanupOverseer, cleanupThings.Where(thing => thing != null).ToArray());
      RestoreMechanitorTracker(cleanupOverseer, cleanupOriginalMechanitor);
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
    Pawn animal = null;
    Pawn mech = null;
    Pawn_MechanitorTracker originalMechanitor = null;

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

    originalMechanitor = colonists[0].mechanitor;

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
    }
    finally
    {
      CleanupValidationFixtures(colonists[0], item, animal, mech);
      RestoreMechanitorTracker(colonists[0], originalMechanitor);
    }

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
    public bool shouldShowGearTab { get; set; }
    public bool shouldShowAreaTab { get; set; }
    public bool shouldShowHealthPolicyTab { get; set; }
    public bool shouldShowGroupTabs { get; set; }
    public string openInspectTabType { get; set; }
    public string openGroupTab { get; set; }
    public string rememberedGroupTab { get; set; }
    public string[] visibleGroupTabs { get; set; }
    public object[] selected { get; set; }
    public object[] currentInspectTabs { get; set; }
  }

  static ValidationState CaptureValidationState(string label)
  {
    SquadKitSelection.InvalidateCache();
    var inspectWindow = MainButtonDefOf.Inspect?.TabWindow as MainTabWindow_Inspect;
    var currentTabs = inspectWindow?.CurTabs?.ToArray();
    var openGroupTab = SquadKitGroupTabMemory.OpenTabName(inspectWindow);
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
      openInspectTabType = inspectWindow?.OpenTabType?.FullName,
      openGroupTab = openGroupTab,
      rememberedGroupTab = openGroupTab,
      visibleGroupTabs = currentTabs?
        .Where(SquadKitGroupTabs.IsGroupTab)
        .Select(tab => SquadKitGroupTabs.NameFor(SquadKitGroupTabs.KindFor(tab.GetType())))
        .ToArray(),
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

      RemoveMechFixtureState(overseer, mech);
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
        RemoveMechFixtureState(overseer, pawn);
      }

      thing.Destroy(DestroyMode.Vanish);
    }

    SquadKitSelection.InvalidateCache();
  }

  static void RemoveMechFixtureState(Pawn overseer, Pawn pawn)
  {
    if (pawn == null)
      return;

    overseer?.mechanitor?.ControlledPawns.Remove(pawn);
    if (overseer?.relations?.DirectRelationExists(PawnRelationDefOf.Overseer, pawn) == true)
      overseer.relations.TryRemoveDirectRelation(PawnRelationDefOf.Overseer, pawn);
    if (overseer != null && pawn.relations?.DirectRelationExists(PawnRelationDefOf.Overseer, overseer) == true)
      pawn.relations.TryRemoveDirectRelation(PawnRelationDefOf.Overseer, overseer);
  }

  static void RestoreMechanitorTracker(Pawn overseer, Pawn_MechanitorTracker originalMechanitor)
  {
    if (overseer != null && overseer.mechanitor != originalMechanitor)
      overseer.mechanitor = originalMechanitor;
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
