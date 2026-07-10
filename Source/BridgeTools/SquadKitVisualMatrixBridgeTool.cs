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
  [Tool(
    "squadkit/capture_visual_matrix",
    Description = "Create the complete SquadKit mixed-selection matrix, capture every visible group tab as tab-content-only screenshots, and clean up all generated fixtures.",
    ResultDescription = "Returns the 15 matrix cases, rich selection metadata, tab visibility and aggregate data, cropped screenshot paths, scroll coverage, and cleanup status.")]
  public static async Task<VisualMatrixResult> CaptureVisualMatrix(
    IRimBridgeContext ctx,
    CancellationToken cancellationToken,
    [ToolParameter(Description = "Prefix for generated screenshot names.", Required = false, DefaultValue = "squadkit-visual-matrix")] string screenshotPrefix = "squadkit-visual-matrix",
    [ToolParameter(Description = "Logical pixels around each tab scroll viewport. Ten pixels captures the full tab-content area without the selected-pawn pane.", Required = false, DefaultValue = 10)] int clipPadding = 10)
  {
    var result = new VisualMatrixResult
    {
      startedAtUtc = DateTimeOffset.UtcNow,
      screenshotPrefix = SanitizeFileName(screenshotPrefix),
      clipPadding = Math.Max(0, Math.Min(clipPadding, 20)),
      modVersion = typeof(SquadKitBridgeTools).Assembly.GetName().Version?.ToString() ?? string.Empty,
      gameAssemblyVersion = typeof(Pawn).Assembly.GetName().Version?.ToString() ?? string.Empty,
      activeDlc = new VisualDlcState
      {
        royalty = ModsConfig.RoyaltyActive,
        ideology = ModsConfig.IdeologyActive,
        biotech = ModsConfig.BiotechActive,
        anomaly = ModsConfig.AnomalyActive,
        odyssey = ModsConfig.OdysseyActive
      }
    };

    if (Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
    {
      result.errors.Add("No current playable map is loaded.");
      result.completedAtUtc = DateTimeOffset.UtcNow;
      return result;
    }

    var map = Find.CurrentMap;
    result.mapId = map.uniqueID.ToString();
    result.mapLabel = map.Parent?.Label ?? result.mapId;

    var fixtureDescriptions = new List<object>();
    var cleanupThings = new List<Thing>();
    var populationAdaptation = Find.StoryWatcher?.watcherPopAdaptation;
    var originalAdaptDays = populationAdaptation?.AdaptDays;
    Thing item = null;
    Pawn unsupportedPawn = null;
    Pawn emptyAnimal = null;
    Pawn packAnimal = null;
    Pawn baby = null;
    Pawn prisoner = null;
    Pawn ghoul = null;
    Pawn mechOverseer = null;
    Pawn mech = null;
    Pawn anomalyEntity = null;
    Pawn drone = null;

    try
    {
      var colonists = EnsureColonists(map, 2, fixtureDescriptions, cleanupThings);
      if (colonists.Count < 2)
        throw new InvalidOperationException("Could not find or create two spawned player colonists for the visual matrix.");

      item = SpawnThingNear(ThingDefOf.Steel, colonists[0].Position, map);
      cleanupThings.Add(item);
      fixtureDescriptions.Add(DescribeThing(item));

      unsupportedPawn = SpawnUnsupportedPawn(colonists[0], map, fixtureDescriptions);
      AddCleanupThing(cleanupThings, unsupportedPawn);

      emptyAnimal = SpawnAreaAnimal(colonists[0], map, fixtureDescriptions);
      AddCleanupThing(cleanupThings, emptyAnimal);

      packAnimal = SpawnAreaAnimal(colonists[0], map, fixtureDescriptions, carrySteel: true);
      AddCleanupThing(cleanupThings, packAnimal);

      if (ModsConfig.BiotechActive)
      {
        baby = SpawnPlayerBaby(colonists[0], map, fixtureDescriptions);
        AddCleanupThing(cleanupThings, baby);
      }

      prisoner = SpawnColonyPrisoner(colonists[0], map, fixtureDescriptions);
      AddCleanupThing(cleanupThings, prisoner);

      if (ModsConfig.AnomalyActive)
      {
        ghoul = SpawnPlayerGhoul(colonists[0], map, fixtureDescriptions);
        AddCleanupThing(cleanupThings, ghoul);
      }

      mechOverseer = SpawnPawn(PawnKindDefOf.Colonist, Faction.OfPlayer, colonists[0].Position, map);
      if (mechOverseer != null)
      {
        cleanupThings.Add(mechOverseer);
        fixtureDescriptions.Add(DescribeThing(mechOverseer));
        mech = SpawnColonyMech(mechOverseer, map, fixtureDescriptions);
        AddCleanupThing(cleanupThings, mech);
      }

      if (ModsConfig.AnomalyActive)
      {
        anomalyEntity = SpawnExcludedPlayerPawn(
          colonists[0],
          map,
          fixtureDescriptions,
          ["Sightstealer", "Gorehulk", "Devourer", "Chimera"],
          pawn => pawn.RaceProps?.IsAnomalyEntity == true);
        AddCleanupThing(cleanupThings, anomalyEntity);
      }

      if (ModsConfig.OdysseyActive)
      {
        drone = SpawnExcludedPlayerPawn(
          colonists[0],
          map,
          fixtureDescriptions,
          ["Drone_Sentry", "Drone_Hunter", "Drone_Wasp"],
          pawn => pawn.RaceProps?.IsDrone == true);
        AddCleanupThing(cleanupThings, drone);
      }

      var cases = new List<VisualMatrixCaseDefinition>
      {
        new VisualMatrixCaseDefinition(
          "01-two-colonists",
          "Two adult player colonists",
          "Baseline aggregation across two fully eligible player colonists.",
          "Gear, Area, and Health should all include both colonists.",
          colonists[0], colonists[1]),
        new VisualMatrixCaseDefinition(
          "02-colonist-plus-item",
          "One adult colonist plus one map item",
          "A non-pawn object creates a mixed multi-selection without diluting pawn eligibility.",
          "Gear, Area, and Health should each use the one selected colonist.",
          colonists[0], item),
        new VisualMatrixCaseDefinition(
          "03-colonist-plus-unsupported",
          "One colonist plus one unsupported neutral pawn",
          "One eligible pawn among two selected pawns must not create a misleading partial group tab.",
          "No SquadKit tab is expected because each supported set contains fewer than two pawns and does not cover every selected pawn.",
          colonists[0], unsupportedPawn),
        new VisualMatrixCaseDefinition(
          "04-two-colonists-plus-unsupported",
          "Two colonists plus one unsupported neutral pawn",
          "Two supported pawns satisfy the group coverage threshold even when another selected pawn is unsupported.",
          "Gear, Area, and Health should aggregate the two colonists and ignore the neutral pawn.",
          colonists[0], colonists[1], unsupportedPawn),
        new VisualMatrixCaseDefinition(
          "05-empty-animal-plus-item",
          "One player animal without Gear data plus one item",
          "Allowed-area and medical-care support are independent of Gear data.",
          "Area and Health should be visible; Gear should be absent.",
          emptyAnimal, item),
        new VisualMatrixCaseDefinition(
          "06-empty-animal-plus-unsupported",
          "One empty player animal plus one unsupported neutral pawn",
          "A single supported animal among two selected pawns does not satisfy the coverage rule.",
          "No SquadKit tab is expected.",
          emptyAnimal, unsupportedPawn),
        new VisualMatrixCaseDefinition(
          "07-colonist-plus-empty-animal",
          "One colonist plus one empty player animal",
          "Both pawns support Area and Health, while only the colonist has visible Gear data.",
          "Area and Health should include both pawns; Gear should be absent under the coverage rule.",
          colonists[0], emptyAnimal),
        new VisualMatrixCaseDefinition(
          "08-loaded-pack-animal-plus-item",
          "One loaded player pack animal plus one item",
          "Regression evidence for group Gear support on a real player pack animal carrying inventory.",
          "Gear, Area, and Health should be visible; Gear should show Steel x37 with a drop action.",
          packAnimal, item),
        new VisualMatrixCaseDefinition(
          "09-biotech-baby-plus-item",
          "One Biotech baby plus one item",
          "Health eligibility must be independent of the Gear-only baby exclusion.",
          "Health should expose the baby's supported medical-care control; Gear must be absent.",
          baby, item),
        new VisualMatrixCaseDefinition(
          "10-prisoner-plus-item",
          "One colony prisoner plus one item",
          "Hosted medical-care eligibility should work without player-faction Gear or Area eligibility.",
          "Health should be visible and show the prisoner's medical-care control.",
          prisoner, item),
        new VisualMatrixCaseDefinition(
          "11-ghoul-plus-item",
          "One player Ghoul plus one item",
          "Ghoul Health eligibility follows its live medical-care predicate rather than colonist or Gear eligibility.",
          "Every tab exposed by the live predicates is captured; Health should include medical care.",
          ghoul, item),
        new VisualMatrixCaseDefinition(
          "12-overseen-mech-plus-item",
          "One overseen colony mech plus one item",
          "A controlled mech participates in allowed areas while Gear follows its concrete visible data.",
          "Area should be visible, Health absent, and Gear present only if the mech exposes Gear data.",
          mech, item),
        new VisualMatrixCaseDefinition(
          "13-colonist-plus-overseen-mech",
          "One colonist plus one overseen colony mech",
          "This mixed-pawn case exercises eligible-pawn coverage rather than the non-pawn shortcut.",
          "Area should cover both pawns; Health should be absent because only the colonist supports it.",
          colonists[0], mech),
        new VisualMatrixCaseDefinition(
          "14-anomaly-entity-plus-item",
          "One player-faction Anomaly entity plus one item",
          "The explicit vanilla Gear exclusion must not suppress independently supported controls.",
          "Gear must be absent; any Area or Health tab exposed by the live entity predicates is captured.",
          anomalyEntity, item),
        new VisualMatrixCaseDefinition(
          "15-odyssey-drone-plus-item",
          "One player-faction Odyssey drone plus one item",
          "The explicit vanilla Gear exclusion must remain independent from Area and Health predicates.",
          "Gear must be absent; any Area or Health tab exposed by the live drone predicates is captured.",
          drone, item)
      };

      foreach (var definition in cases)
      {
        cancellationToken.ThrowIfCancellationRequested();
        result.cases.Add(await CaptureVisualMatrixCase(
          ctx,
          cancellationToken,
          definition,
          result.screenshotPrefix,
          result.clipPadding));
      }

      result.fixtures = fixtureDescriptions.ToArray();
    }
    catch (OperationCanceledException)
    {
      result.errors.Add("The visual matrix capture was cancelled.");
    }
    catch (Exception ex)
    {
      result.errors.Add(ex.ToString());
    }
    finally
    {
      var fixturePawns = cleanupThings
        .OfType<Pawn>()
        .Where(pawn => pawn != null)
        .Distinct()
        .ToArray();
      CleanupValidationFixtures(mechOverseer, cleanupThings.Where(thing => thing != null).Distinct().ToArray());
      if (populationAdaptation != null && originalAdaptDays.HasValue)
        populationAdaptation.Debug_OffsetAdaptDays(originalAdaptDays.Value - populationAdaptation.AdaptDays);

      var retainedPawns = fixturePawns
        .Where(pawn => pawn.Spawned || Find.WorldPawns?.Contains(pawn) == true)
        .Select(pawn => pawn.ThingID)
        .ToArray();
      result.cleanup = new VisualCleanupResult
      {
        success = retainedPawns.Length == 0,
        fixturePawnCount = fixturePawns.Length,
        retainedPawnIds = retainedPawns,
        populationAdaptationRestored = populationAdaptation == null
          || originalAdaptDays.HasValue == false
          || Math.Abs(populationAdaptation.AdaptDays - originalAdaptDays.Value) < 0.001f
      };
      Find.Selector?.ClearSelection();
      SquadKitSelection.InvalidateCache();
    }

    result.completedAtUtc = DateTimeOffset.UtcNow;
    result.success = result.errors.Count == 0
      && result.cases.Count == 15
      && result.cases.All(matrixCase => matrixCase.success)
      && result.cleanup?.success == true
      && result.cleanup.populationAdaptationRestored;
    return result;
  }

  static async Task<VisualMatrixCase> CaptureVisualMatrixCase(
    IRimBridgeContext ctx,
    CancellationToken cancellationToken,
    VisualMatrixCaseDefinition definition,
    string screenshotPrefix,
    int clipPadding)
  {
    var matrixCase = new VisualMatrixCase
    {
      id = definition.Id,
      title = definition.Title,
      purpose = definition.Purpose,
      expectedBehavior = definition.ExpectedBehavior
    };

    if (definition.Selection.Any(thing => thing == null))
    {
      matrixCase.errors.Add("A required fixture for this matrix case could not be created with the active game content.");
      return matrixCase;
    }

    var selection = definition.Selection.Where(thing => thing != null).ToArray();
    SelectObjects(selection);
    await ctx.Game.NextFrameAsync(cancellationToken);
    await ctx.Game.NextFrameAsync(cancellationToken);

    var state = CaptureValidationState(definition.Title);
    matrixCase.state = state;
    matrixCase.selection = selection.Select(DescribeVisualSelectionThing).ToArray();
    matrixCase.coverage = new VisualCoverage
    {
      selectedObjects = state.selectedObjects,
      selectedPawns = state.selectedPawns,
      gearEligiblePawns = state.gearPawnCount,
      areaEligiblePawns = state.areaAssignablePawnCount,
      healthEligiblePawns = state.healthPolicyPawnCount,
      foodPolicyPawns = state.foodPolicyPawnCount,
      medicalCarePawns = state.medicalCarePawnCount,
      selfTendPawns = state.selfTendPawnCount
    };
    matrixCase.aggregateData = new VisualAggregateData
    {
      inventory = BuildGearRows(SquadKitSelection.SelectedPawnsForGearTab(), SquadKitGearKind.Inventory, includeStackCount: true),
      equipment = BuildGearRows(SquadKitSelection.SelectedPawnsForGearTab(), SquadKitGearKind.Equipment, includeStackCount: false),
      apparel = BuildGearRows(SquadKitSelection.SelectedPawnsForGearTab(), SquadKitGearKind.Apparel, includeStackCount: false),
      areas = BuildAreaRows(SquadKitSelection.SelectedPawnsForAreaTab()),
      health = BuildHealthRows(SquadKitSelection.SelectedPawnsForHealthPolicyTab())
    };

    var tabs = new List<VisualTabDefinition>();
    if (state.shouldShowGearTab)
      tabs.Add(new VisualTabDefinition("gear", "Gear", typeof(ITab_Pawn_GroupGears)));
    if (state.shouldShowAreaTab)
      tabs.Add(new VisualTabDefinition("area", "Area", typeof(ITab_Pawn_GroupAreas)));
    if (state.shouldShowHealthPolicyTab)
      tabs.Add(new VisualTabDefinition("health", "Health", typeof(ITab_Pawn_GroupHealth)));
    matrixCase.visibleTabs = tabs.Select(tab => tab.Title).ToArray();

    foreach (var tab in tabs)
    {
      cancellationToken.ThrowIfCancellationRequested();
      var tabResult = await CaptureVisualMatrixTab(
        ctx,
        cancellationToken,
        definition,
        selection,
        tab,
        screenshotPrefix,
        clipPadding);
      matrixCase.tabs.Add(tabResult);
      if (tabResult.success == false)
        matrixCase.errors.AddRange(tabResult.errors.Select(error => tab.Title + ": " + error));
    }

    matrixCase.success = matrixCase.errors.Count == 0
      && matrixCase.tabs.Count == tabs.Count
      && matrixCase.tabs.All(tab => tab.success);
    return matrixCase;
  }

  static async Task<VisualMatrixTab> CaptureVisualMatrixTab(
    IRimBridgeContext ctx,
    CancellationToken cancellationToken,
    VisualMatrixCaseDefinition definition,
    Thing[] selection,
    VisualTabDefinition tab,
    string screenshotPrefix,
    int clipPadding)
  {
    var result = new VisualMatrixTab
    {
      id = tab.Id,
      title = tab.Title,
      tabType = tab.TabType.FullName
    };

    OpenGroupTabForSelection(tab.TabType, selection);
    await ctx.Game.NextFrameAsync(cancellationToken);
    await ctx.Game.NextFrameAsync(cancellationToken);

    var layoutCall = await ctx.Tools.CallAsync<VisualUiLayoutResponse>(
      "rimworld/get_ui_layout",
      new { timeoutMs = 5000 },
      new RimBridgeToolCallOptions { TimeoutMs = 15000 },
      cancellationToken);
    if (layoutCall.Succeeded() == false || layoutCall.Result == null)
    {
      result.errors.Add("rimworld/get_ui_layout failed: " + FormatToolError(layoutCall));
      return result;
    }

    // RimWorld renders an open InspectTabBase inside a Verse.ImmediateWindow above
    // the Inspect main pane. The semantic inspect_tabs surface owns only the tab
    // strip and lower selection pane, so search the live immediate-window elements
    // and crop the largest scroll viewport belonging to the open SquadKit tab.
    var scrollTarget = layoutCall.Result.surfaces?
      .Where(surface => string.Equals(surface.type, typeof(ImmediateWindow).FullName, StringComparison.Ordinal))
      .SelectMany(surface => surface.elements ?? new List<VisualUiElement>())
      .Where(element => string.Equals(element.kind, "scroll_view", StringComparison.Ordinal)
        && string.Equals(element.source, "widgets.begin_scroll_view", StringComparison.Ordinal)
        && element.scroll != null)
      .OrderByDescending(element => (element.screenRect?.width ?? 0f) * (element.screenRect?.height ?? 0f))
      .FirstOrDefault();
    if (scrollTarget == null || string.IsNullOrWhiteSpace(scrollTarget.targetId))
    {
      result.errors.Add("The open SquadKit tab did not expose its scroll-view UI target, so a safe tab-only crop could not be made.");
      return result;
    }

    result.clipTargetId = scrollTarget.targetId;
    result.viewportWidth = scrollTarget.scroll.viewportRect?.width ?? scrollTarget.screenRect?.width ?? 0f;
    result.viewportHeight = scrollTarget.scroll.viewportRect?.height ?? scrollTarget.screenRect?.height ?? 0f;
    result.contentWidth = scrollTarget.scroll.contentRect?.width ?? result.viewportWidth;
    result.contentHeight = scrollTarget.scroll.contentRect?.height ?? result.viewportHeight;
    result.maxScrollOffsetY = Math.Max(0f, scrollTarget.scroll.maxOffsetY);

    var offsets = BuildVisualScrollOffsets(result.viewportHeight, result.maxScrollOffsetY);
    for (var index = 0; index < offsets.Count; index++)
    {
      var offset = offsets[index];
      var scrollCall = await ctx.Tools.CallAsync<VisualUiScrollResponse>(
        "rimworld/scroll_ui_target",
        new
        {
          targetId = scrollTarget.targetId,
          targetY = offset,
          timeoutMs = 5000
        },
        new RimBridgeToolCallOptions { TimeoutMs = 15000 },
        cancellationToken);
      if (scrollCall.Succeeded() == false)
      {
        result.errors.Add($"Could not position the tab at scroll offset {offset:0.##}: {FormatToolError(scrollCall)}");
        continue;
      }

      await ctx.Game.NextFrameAsync(cancellationToken);
      var fileName = $"{screenshotPrefix}-{definition.Id}-{tab.Id}-{index + 1:00}";
      var screenshotCall = await ctx.Tools.CallAsync<VisualScreenshotResponse>(
        "rimworld/take_screenshot",
        new
        {
          fileName,
          includeTargets = false,
          suppressMessage = true,
          clipTargetId = scrollTarget.targetId,
          clipPadding
        },
        new RimBridgeToolCallOptions { TimeoutMs = 20000 },
        cancellationToken);
      if (screenshotCall.Succeeded() == false || screenshotCall.Result == null)
      {
        result.errors.Add($"Screenshot {index + 1} failed: {FormatToolError(screenshotCall)}");
        continue;
      }

      var capturedOffset = scrollCall.Result?.after?.offsetY ?? offset;
      result.captures.Add(new VisualMatrixCapture
      {
        sequence = index + 1,
        position = offsets.Count == 1 ? "complete" : index == 0 ? "top" : index == offsets.Count - 1 ? "bottom" : "middle",
        path = screenshotCall.Result.path,
        sourcePath = screenshotCall.Result.sourcePath,
        clipped = screenshotCall.Result.clipped,
        clipTargetKind = screenshotCall.Result.clipTargetKind,
        clipTargetLabel = screenshotCall.Result.clipTargetLabel,
        clipPadding = screenshotCall.Result.clipPadding,
        pixelWidth = screenshotCall.Result.clipRect?.width ?? 0,
        pixelHeight = screenshotCall.Result.clipRect?.height ?? 0,
        offsetY = capturedOffset,
        maxOffsetY = result.maxScrollOffsetY,
        viewportHeight = result.viewportHeight,
        contentHeight = result.contentHeight
      });
      if (screenshotCall.Result.clipped == false)
        result.errors.Add($"Screenshot {index + 1} was not clipped to the tab content target.");
    }

    result.success = result.errors.Count == 0
      && result.captures.Count == offsets.Count
      && result.captures.All(capture => capture.clipped);
    return result;
  }

  static List<float> BuildVisualScrollOffsets(float viewportHeight, float maxOffsetY)
  {
    var offsets = new List<float> { 0f };
    if (maxOffsetY <= 0.5f)
      return offsets;

    var step = Math.Max(1f, viewportHeight * 0.85f);
    var next = step;
    while (next < maxOffsetY - 0.5f)
    {
      offsets.Add(next);
      next += step;
    }
    offsets.Add(maxOffsetY);
    return offsets;
  }

  static void AddCleanupThing(List<Thing> cleanupThings, Thing thing)
  {
    if (thing != null)
      cleanupThings.Add(thing);
  }

  static string FormatToolError(IRimBridgeToolCallResult result)
  {
    if (result == null)
      return "No tool result was returned.";
    if (result.Error != null && string.IsNullOrWhiteSpace(result.Error.Message) == false)
      return result.Error.Code + ": " + result.Error.Message;
    return result.Status ?? "Unknown tool failure.";
  }

  static object DescribeVisualSelectionThing(Thing thing)
  {
    if (thing is not Pawn pawn)
    {
      return new
      {
        kind = "thing",
        thingId = thing?.ThingID,
        label = thing?.LabelCap.ToString(),
        defName = thing?.def?.defName,
        stackCount = thing?.stackCount ?? 0,
        spawned = thing?.Spawned == true,
        currentMap = thing?.Map == Find.CurrentMap,
        selectionRole = "Non-pawn object used to form a mixed multi-selection."
      };
    }

    var area = pawn.playerSettings?.AreaRestrictionInPawnCurrentMap;
    var medCare = pawn.playerSettings == null
      ? null
      : pawn.playerSettings.medCare.GetLabel().CapitalizeFirst().ToString();
    var tags = BuildVisualPawnTags(pawn);
    return new
    {
      kind = "pawn",
      thingId = pawn.ThingID,
      label = pawn.LabelShortCap,
      defName = pawn.def?.defName,
      kindDef = pawn.kindDef?.defName,
      faction = pawn.Faction?.Name,
      hostFaction = pawn.HostFaction?.Name,
      tags,
      developmentalStage = pawn.DevelopmentalStage.ToString(),
      biologicalAgeYears = pawn.ageTracker?.AgeBiologicalYearsFloat,
      chronologicalAgeYears = pawn.ageTracker?.AgeChronologicalYearsFloat,
      spawned = pawn.Spawned,
      alive = pawn.Dead == false,
      currentMap = pawn.Map == Find.CurrentMap,
      downed = pawn.Downed,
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
      visibleGearData = HasVisibleGearData(pawn),
      supportsAllowedAreas = SquadKitSelection.SupportsAllowedAreas(pawn),
      canUseFoodPolicy = SquadKitHealthUtility.CanUseFoodPolicy(pawn),
      canUseMedicalCare = SquadKitHealthUtility.CanUseMedicalCare(pawn),
      canUseSelfTend = SquadKitHealthUtility.CanUseSelfTend(pawn),
      includedInGearTab = SquadKitSelection.SelectedPawnsForGearTab().Contains(pawn),
      includedInAreaTab = SquadKitSelection.SelectedPawnsForAreaTab().Contains(pawn),
      includedInHealthTab = SquadKitSelection.SelectedPawnsForHealthPolicyTab().Contains(pawn),
      allowedArea = pawn.playerSettings == null ? null : AreaUtility.AreaAllowedLabel_Area(area).ToString(),
      foodPolicy = pawn.foodRestriction?.CurrentFoodPolicy?.label,
      medicalCare = medCare,
      selfTend = pawn.playerSettings?.selfTend,
      inventory = pawn.inventory?.innerContainer?.Select(item => new
      {
        thingId = item.ThingID,
        label = item.LabelCap.ToString(),
        defName = item.def?.defName,
        stackCount = item.stackCount
      }).ToArray() ?? Array.Empty<object>(),
      equipment = pawn.equipment?.AllEquipmentListForReading?.Select(equipment => new
      {
        thingId = equipment.ThingID,
        label = equipment.LabelCap.ToString(),
        defName = equipment.def?.defName
      }).ToArray() ?? Array.Empty<object>(),
      apparel = pawn.apparel?.WornApparel?.Select(apparel => new
      {
        thingId = apparel.ThingID,
        label = apparel.LabelCap.ToString(),
        defName = apparel.def?.defName
      }).ToArray() ?? Array.Empty<object>()
    };
  }

  static string[] BuildVisualPawnTags(Pawn pawn)
  {
    var tags = new List<string>();
    if (pawn.DevelopmentalStage.Baby())
      tags.Add("baby");
    if (pawn.IsColonistPlayerControlled)
      tags.Add("player colonist");
    if (pawn.IsPrisonerOfColony)
      tags.Add("colony prisoner");
    if (pawn.RaceProps?.Animal == true)
      tags.Add(pawn.RaceProps.packAnimal ? "pack animal" : "animal");
    if (pawn.IsColonyMechPlayerControlled)
      tags.Add("overseen colony mech");
    if (pawn.IsMutant && pawn.mutant?.Def?.defName == "Ghoul")
      tags.Add("Ghoul");
    if (pawn.RaceProps?.IsAnomalyEntity == true)
      tags.Add("Anomaly entity");
    if (pawn.RaceProps?.IsDrone == true)
      tags.Add("Odyssey drone");
    if (pawn.Faction == null && pawn.HostFaction == null)
      tags.Add("unsupported neutral pawn");
    return tags.ToArray();
  }

  sealed class VisualMatrixCaseDefinition
  {
    public VisualMatrixCaseDefinition(string id, string title, string purpose, string expectedBehavior, params Thing[] selection)
    {
      Id = id;
      Title = title;
      Purpose = purpose;
      ExpectedBehavior = expectedBehavior;
      Selection = selection;
    }

    public string Id { get; }
    public string Title { get; }
    public string Purpose { get; }
    public string ExpectedBehavior { get; }
    public Thing[] Selection { get; }
  }

  sealed class VisualTabDefinition
  {
    public VisualTabDefinition(string id, string title, Type tabType)
    {
      Id = id;
      Title = title;
      TabType = tabType;
    }

    public string Id { get; }
    public string Title { get; }
    public Type TabType { get; }
  }

  public sealed class VisualMatrixResult
  {
    public bool success { get; set; }
    public DateTimeOffset startedAtUtc { get; set; }
    public DateTimeOffset completedAtUtc { get; set; }
    public string screenshotPrefix { get; set; }
    public int clipPadding { get; set; }
    public string modVersion { get; set; }
    public string gameAssemblyVersion { get; set; }
    public string mapId { get; set; }
    public string mapLabel { get; set; }
    public VisualDlcState activeDlc { get; set; }
    public List<VisualMatrixCase> cases { get; set; } = new List<VisualMatrixCase>();
    public object[] fixtures { get; set; } = Array.Empty<object>();
    public VisualCleanupResult cleanup { get; set; }
    public List<string> errors { get; set; } = new List<string>();
  }

  public sealed class VisualDlcState
  {
    public bool royalty { get; set; }
    public bool ideology { get; set; }
    public bool biotech { get; set; }
    public bool anomaly { get; set; }
    public bool odyssey { get; set; }
  }

  public sealed class VisualCleanupResult
  {
    public bool success { get; set; }
    public int fixturePawnCount { get; set; }
    public string[] retainedPawnIds { get; set; } = Array.Empty<string>();
    public bool populationAdaptationRestored { get; set; }
  }

  public sealed class VisualMatrixCase
  {
    public bool success { get; set; }
    public string id { get; set; }
    public string title { get; set; }
    public string purpose { get; set; }
    public string expectedBehavior { get; set; }
    public string[] visibleTabs { get; set; } = Array.Empty<string>();
    public object[] selection { get; set; } = Array.Empty<object>();
    public VisualCoverage coverage { get; set; }
    public VisualAggregateData aggregateData { get; set; }
    public object state { get; set; }
    public List<VisualMatrixTab> tabs { get; set; } = new List<VisualMatrixTab>();
    public List<string> errors { get; set; } = new List<string>();
  }

  public sealed class VisualCoverage
  {
    public int selectedObjects { get; set; }
    public int selectedPawns { get; set; }
    public int gearEligiblePawns { get; set; }
    public int areaEligiblePawns { get; set; }
    public int healthEligiblePawns { get; set; }
    public int foodPolicyPawns { get; set; }
    public int medicalCarePawns { get; set; }
    public int selfTendPawns { get; set; }
  }

  public sealed class VisualAggregateData
  {
    public object[] inventory { get; set; } = Array.Empty<object>();
    public object[] equipment { get; set; } = Array.Empty<object>();
    public object[] apparel { get; set; } = Array.Empty<object>();
    public object[] areas { get; set; } = Array.Empty<object>();
    public object health { get; set; }
  }

  public sealed class VisualMatrixTab
  {
    public bool success { get; set; }
    public string id { get; set; }
    public string title { get; set; }
    public string tabType { get; set; }
    public string clipTargetId { get; set; }
    public float viewportWidth { get; set; }
    public float viewportHeight { get; set; }
    public float contentWidth { get; set; }
    public float contentHeight { get; set; }
    public float maxScrollOffsetY { get; set; }
    public List<VisualMatrixCapture> captures { get; set; } = new List<VisualMatrixCapture>();
    public List<string> errors { get; set; } = new List<string>();
  }

  public sealed class VisualMatrixCapture
  {
    public int sequence { get; set; }
    public string position { get; set; }
    public string path { get; set; }
    public string sourcePath { get; set; }
    public bool clipped { get; set; }
    public string clipTargetKind { get; set; }
    public string clipTargetLabel { get; set; }
    public int clipPadding { get; set; }
    public int pixelWidth { get; set; }
    public int pixelHeight { get; set; }
    public float offsetY { get; set; }
    public float maxOffsetY { get; set; }
    public float viewportHeight { get; set; }
    public float contentHeight { get; set; }
  }

  public sealed class VisualUiLayoutResponse
  {
    public bool success { get; set; }
    public List<VisualUiSurface> surfaces { get; set; } = new List<VisualUiSurface>();
  }

  public sealed class VisualUiSurface
  {
    public string type { get; set; }
    public string semanticKind { get; set; }
    public List<VisualUiElement> elements { get; set; } = new List<VisualUiElement>();
  }

  public sealed class VisualUiElement
  {
    public string targetId { get; set; }
    public string kind { get; set; }
    public string source { get; set; }
    public VisualUiRect screenRect { get; set; }
    public VisualUiScroll scroll { get; set; }
  }

  public sealed class VisualUiScroll
  {
    public float offsetY { get; set; }
    public float maxOffsetY { get; set; }
    public bool canScrollY { get; set; }
    public bool atBottom { get; set; }
    public VisualUiRect viewportRect { get; set; }
    public VisualUiRect contentRect { get; set; }
  }

  public sealed class VisualUiRect
  {
    public float x { get; set; }
    public float y { get; set; }
    public float width { get; set; }
    public float height { get; set; }
  }

  public sealed class VisualUiScrollResponse
  {
    public bool success { get; set; }
    public bool changed { get; set; }
    public VisualUiScroll after { get; set; }
  }

  public sealed class VisualScreenshotResponse
  {
    public bool success { get; set; }
    public string path { get; set; }
    public string sourcePath { get; set; }
    public bool clipped { get; set; }
    public string clipTargetKind { get; set; }
    public string clipTargetLabel { get; set; }
    public int clipPadding { get; set; }
    public VisualPixelRect clipRect { get; set; }
  }

  public sealed class VisualPixelRect
  {
    public int x { get; set; }
    public int y { get; set; }
    public int width { get; set; }
    public int height { get; set; }
  }
}
