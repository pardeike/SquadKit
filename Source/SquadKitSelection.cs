using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SquadKit;

public static class SquadKitSelection
{
  public static List<Pawn> SelectedColonistsForTabs()
  {
    var result = new List<Pawn>();
    if (Current.ProgramState != ProgramState.Playing || Current.Game?.CurrentMap == null)
      return result;

    var seen = new HashSet<Pawn>();
    var selector = Find.Selector;
    if (selector?.SelectedObjects == null)
      return result;

    foreach (var selected in selector.SelectedObjects)
    {
      if (selected is not Pawn pawn || seen.Contains(pawn))
        continue;
      if (IsEligibleColonist(pawn) == false)
        continue;
      seen.Add(pawn);
      result.Add(pawn);
    }

    return result;
  }

  public static List<Pawn> SelectedAreaAssignableColonists()
  {
    var result = new List<Pawn>();
    foreach (var pawn in SelectedColonistsForTabs())
    {
      if (SupportsAllowedAreas(pawn))
        result.Add(pawn);
    }
    return result;
  }

  public static bool ShouldShowGroupTabs()
  {
    return SelectedColonistsForTabs().Count >= 2;
  }

  public static bool SupportsAllowedAreas(Pawn pawn)
  {
    if (pawn?.playerSettings == null)
      return false;
    if (pawn.Faction != Faction.OfPlayer)
      return false;
    if (ModsConfig.OdysseyActive && pawn.IsMutant && pawn.mutant?.Def?.respectsAllowedArea == false)
      return false;
    if (pawn.RaceProps?.IsMechanoid == true && pawn.GetOverseer() == null)
      return false;
    return pawn.playerSettings.SupportsAllowedAreas;
  }

  public static bool CanControl(Pawn pawn)
  {
    if (pawn == null || pawn.Destroyed || pawn.Dead)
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

  static bool IsEligibleColonist(Pawn pawn)
  {
    if (pawn == null || pawn.Destroyed || pawn.Dead)
      return false;
    if (pawn.IsColonistPlayerControlled == false)
      return false;
    if (pawn.RaceProps?.Humanlike != true)
      return false;
    if (pawn.ageTracker?.CurLifeStage == LifeStageDefOf.HumanlikeBaby)
      return false;
    if (ModsConfig.AnomalyActive && pawn.RaceProps.IsAnomalyEntity)
      return false;
    if (ModsConfig.OdysseyActive && pawn.RaceProps.IsDrone)
      return false;

    var currentMap = Find.CurrentMap;
    if (currentMap == null)
      return false;
    if (pawn.MapHeld == currentMap)
      return true;
    return pawn.Spawned && pawn.Map == currentMap;
  }
}
