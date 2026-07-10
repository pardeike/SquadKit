using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace SquadKit;

public static class SquadKitSelection
{
  sealed class SelectionSnapshot
  {
    public SelectionSnapshot(int frame)
    {
      Frame = frame;
    }

    public int Frame { get; }
    public int SelectedObjectCount { get; set; }
    public List<Pawn> SelectedPawns { get; } = new List<Pawn>();
    public List<Pawn> ColonistPawns { get; } = new List<Pawn>();
    public List<Pawn> GearPawns { get; } = new List<Pawn>();
    public List<Pawn> AreaPawns { get; } = new List<Pawn>();
    public List<Pawn> HealthPolicyPawns { get; } = new List<Pawn>();
    public bool IsMultiSelection => SelectedObjectCount > 1;
  }

  static SelectionSnapshot cachedSnapshot;

  public static int SelectedObjectCount => Snapshot.SelectedObjectCount;
  public static int SelectedPawnCount => Snapshot.SelectedPawns.Count;
  public static bool IsMultiSelection => Snapshot.IsMultiSelection;

  public static void InvalidateCache()
  {
    cachedSnapshot = null;
  }

  public static List<Pawn> SelectedColonistsForTabs()
  {
    return Snapshot.ColonistPawns;
  }

  public static List<Pawn> SelectedPawnsForGearTab()
  {
    return Snapshot.GearPawns;
  }

  public static List<Pawn> SelectedPawnsForAreaTab()
  {
    return Snapshot.AreaPawns;
  }

  public static List<Pawn> SelectedPawnsForHealthPolicyTab()
  {
    return Snapshot.HealthPolicyPawns;
  }

  public static List<Pawn> SelectedAreaAssignableColonists()
  {
    return SelectedPawnsForAreaTab();
  }

  public static bool ShouldShowGearTab()
  {
    return ShouldShowTabFor(Snapshot.GearPawns);
  }

  public static bool ShouldShowAreaTab()
  {
    return ShouldShowTabFor(Snapshot.AreaPawns);
  }

  public static bool ShouldShowHealthPolicyTab()
  {
    return ShouldShowTabFor(Snapshot.HealthPolicyPawns);
  }

  public static bool ShouldShowGroupTabs()
  {
    return ShouldShowGearTab() || ShouldShowAreaTab() || ShouldShowHealthPolicyTab();
  }

  public static bool SupportsAllowedAreas(Pawn pawn)
  {
    if (pawn?.playerSettings == null || pawn.Destroyed || pawn.Dead)
      return false;
    if (IsSpawnedOnCurrentMap(pawn) == false)
      return false;
    if (pawn.Faction != Faction.OfPlayer)
      return false;
    if (pawn.IsMutant && pawn.mutant?.Def?.respectsAllowedArea == false)
      return false;
    if (pawn.RaceProps?.IsMechanoid == true && pawn.GetOverseer() == null)
      return false;
    return pawn.playerSettings.SupportsAllowedAreas;
  }

  public static bool CanControl(Pawn pawn)
  {
    if (pawn == null || pawn.Destroyed || pawn.Dead)
      return false;
    if (IsSpawnedOnCurrentMap(pawn) == false)
      return false;
    if (pawn.Downed || pawn.InMentalState || pawn.CarriedBy != null)
      return false;
    if (pawn.Faction != Faction.OfPlayer)
      return false;
    return pawn.jobs != null;
  }

  public static bool CanControlColonist(Pawn pawn)
  {
    return CanControl(pawn) && pawn.IsColonistPlayerControlled;
  }

  static SelectionSnapshot Snapshot
  {
    get
    {
      var frame = Time.frameCount;
      if (cachedSnapshot == null || cachedSnapshot.Frame != frame)
        cachedSnapshot = BuildSnapshot(frame);
      return cachedSnapshot;
    }
  }

  static bool ShouldShowTabFor(IReadOnlyList<Pawn> eligiblePawns)
  {
    var snapshot = Snapshot;
    if (snapshot.IsMultiSelection == false)
      return false;

    var eligibleCount = eligiblePawns?.Count ?? 0;
    if (eligibleCount == 0)
      return false;

    if (eligibleCount == snapshot.SelectedPawns.Count)
      return true;

    return eligibleCount >= 2;
  }

  static SelectionSnapshot BuildSnapshot(int frame)
  {
    var snapshot = new SelectionSnapshot(frame);
    if (Current.ProgramState != ProgramState.Playing || Current.Game?.CurrentMap == null)
      return snapshot;

    var selector = Find.Selector;
    if (selector?.SelectedObjects == null)
      return snapshot;

    snapshot.SelectedObjectCount = selector.NumSelected;

    var seen = new HashSet<Pawn>();
    foreach (var selected in selector.SelectedObjects)
    {
      if (selected is not Pawn pawn || seen.Contains(pawn))
        continue;

      seen.Add(pawn);
      snapshot.SelectedPawns.Add(pawn);

      if (IsEligibleColonist(pawn))
        snapshot.ColonistPawns.Add(pawn);
      if (IsGearEligible(pawn))
        snapshot.GearPawns.Add(pawn);
      if (SupportsAllowedAreas(pawn))
        snapshot.AreaPawns.Add(pawn);
      if (IsHealthPolicyEligible(pawn))
        snapshot.HealthPolicyPawns.Add(pawn);
    }

    return snapshot;
  }

  static bool IsGearEligible(Pawn pawn)
  {
    if (pawn == null || pawn.Destroyed || pawn.Dead)
      return false;
    if (IsEligibleColonist(pawn))
      return true;
    if (IsSpawnedOnCurrentMap(pawn) == false)
      return false;
    if (pawn.Faction != Faction.OfPlayer)
      return false;
    if (IsExcludedFromVanillaGear(pawn))
      return false;
    return HasVisibleGearData(pawn);
  }

  static bool IsHealthPolicyEligible(Pawn pawn)
  {
    if (pawn == null || pawn.Destroyed || pawn.Dead)
      return false;
    if (IsSpawnedOnCurrentMap(pawn) == false)
      return false;
    return SquadKitHealthUtility.CanUseFoodPolicy(pawn)
      || SquadKitHealthUtility.CanUseMedicalCare(pawn)
      || SquadKitHealthUtility.CanUseSelfTend(pawn);
  }

  static bool IsEligibleColonist(Pawn pawn)
  {
    if (pawn == null || pawn.Destroyed || pawn.Dead)
      return false;
    if (pawn.IsColonistPlayerControlled == false)
      return false;
    if (pawn.RaceProps?.Humanlike != true)
      return false;
    if (IsExcludedFromVanillaGear(pawn))
      return false;

    return IsSpawnedOnCurrentMap(pawn);
  }

  static bool IsExcludedFromVanillaGear(Pawn pawn)
  {
    if (pawn?.ageTracker?.CurLifeStage == LifeStageDefOf.HumanlikeBaby)
      return true;
    if (ModsConfig.AnomalyActive && pawn?.RaceProps?.IsAnomalyEntity == true)
      return true;
    if (ModsConfig.OdysseyActive && pawn?.RaceProps?.IsDrone == true)
      return true;
    return false;
  }

  static bool HasVisibleGearData(Pawn pawn)
  {
    return SquadKitGearUtility.ShouldShowInventory(pawn)
      || SquadKitGearUtility.ShouldShowEquipment(pawn)
      || SquadKitGearUtility.ShouldShowApparel(pawn)
      || SquadKitGearUtility.ShouldShowOverallArmor(pawn);
  }

  static bool IsSpawnedOnCurrentMap(Pawn pawn)
  {
    var currentMap = Find.CurrentMap;
    return pawn != null && currentMap != null && pawn.Spawned && pawn.Map == currentMap;
  }
}
