using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SquadKit;

public static class SquadKitHealthUtility
{
  public static List<Pawn> FoodPolicyPawns(IEnumerable<Pawn> pawns)
  {
    return pawns.Where(CanUseFoodPolicy).ToList();
  }

  public static List<Pawn> MedicalCarePawns(IEnumerable<Pawn> pawns)
  {
    return pawns.Where(CanUseMedicalCare).ToList();
  }

  public static List<Pawn> SelfTendPawns(IEnumerable<Pawn> pawns)
  {
    return pawns.Where(CanUseSelfTend).ToList();
  }

  public static bool CanUseFoodPolicy(Pawn pawn)
  {
    if (pawn?.foodRestriction == null || pawn.foodRestriction.Configurable == false)
      return false;
    if (pawn.DevelopmentalStage.Baby() || pawn.needs?.food == null)
      return false;
    return pawn.IsMutant == false || pawn.mutant?.Def?.disablePolicies == false;
  }

  public static bool CanUseMedicalCare(Pawn pawn)
  {
    if (pawn?.RaceProps?.IsFlesh != true || pawn.playerSettings == null || pawn.Dead)
      return false;
    if (Current.ProgramState != ProgramState.Playing)
      return false;
    if (pawn.IsMutant && pawn.mutant?.Def?.entitledToMedicalCare == false)
      return false;

    var playerPawn = pawn.Faction == Faction.OfPlayer || pawn.HostFaction == Faction.OfPlayer;
    var bed = pawn.InBed() ? pawn.CurrentBed() : null;
    var playerBedPatient = pawn.NonHumanlikeOrWildMan() && bed?.Faction == Faction.OfPlayer;
    return playerPawn || playerBedPatient;
  }

  public static bool CanUseSelfTend(Pawn pawn)
  {
    return Current.ProgramState == ProgramState.Playing
      && pawn != null
      && pawn.IsColonist
      && pawn.Dead == false
      && pawn.DevelopmentalStage.Baby() == false
      && pawn.playerSettings != null;
  }

  public static FoodPolicy MostCommonFoodPolicy(List<Pawn> pawns, out int count)
  {
    var group = pawns
      .Select(pawn => pawn.foodRestriction?.CurrentFoodPolicy)
      .Where(policy => policy != null)
      .GroupBy(policy => policy)
      .OrderByDescending(policyGroup => policyGroup.Count())
      .ThenBy(policyGroup => policyGroup.Key.label)
      .FirstOrDefault();

    count = group?.Count() ?? 0;
    return group?.Key;
  }

  public static MedicalCareCategory MostCommonMedicalCare(List<Pawn> pawns, out int count)
  {
    var group = pawns
      .Where(pawn => pawn.playerSettings != null)
      .GroupBy(pawn => pawn.playerSettings.medCare)
      .OrderByDescending(medicalGroup => medicalGroup.Count())
      .ThenBy(medicalGroup => (int)medicalGroup.Key)
      .FirstOrDefault();

    count = group?.Count() ?? 0;
    return group?.Key ?? MedicalCareCategory.NoMeds;
  }

  public static int SetFoodPolicy(List<Pawn> pawns, FoodPolicy policy)
  {
    if (policy == null)
      return 0;

    var appliedCount = 0;
    foreach (var pawn in pawns)
    {
      if (CanUseFoodPolicy(pawn) == false)
        continue;
      pawn.foodRestriction.CurrentFoodPolicy = policy;
      appliedCount++;
    }
    return appliedCount;
  }

  public static int SetMedicalCare(List<Pawn> pawns, MedicalCareCategory medCare)
  {
    var appliedCount = 0;
    foreach (var pawn in pawns)
    {
      if (CanUseMedicalCare(pawn) == false)
        continue;
      pawn.playerSettings.medCare = medCare;
      appliedCount++;
    }
    return appliedCount;
  }

  public static int SetSelfTend(List<Pawn> pawns, bool selfTend)
  {
    var appliedCount = 0;
    foreach (var pawn in pawns)
    {
      if (CanUseSelfTend(pawn) == false)
        continue;
      pawn.playerSettings.selfTend = selfTend;
      if (selfTend == false)
      {
        appliedCount++;
        continue;
      }

      if (pawn.WorkTypeIsDisabled(WorkTypeDefOf.Doctor))
      {
        pawn.playerSettings.selfTend = false;
        Messages.Message("MessageCannotSelfTendEver".Translate(pawn.LabelShort, pawn), MessageTypeDefOf.RejectInput, historical: false);
        continue;
      }
      else if (pawn.workSettings != null && pawn.workSettings.GetPriority(WorkTypeDefOf.Doctor) == 0)
        Messages.Message("MessageSelfTendUnsatisfied".Translate(pawn.LabelShort, pawn), MessageTypeDefOf.CautionInput, historical: false);

      appliedCount++;
    }
    return appliedCount;
  }
}
