using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace SquadKit;

public enum SquadKitGearKind
{
  Equipment,
  Apparel,
  Inventory
}

public sealed class SquadKitThingGroup
{
  readonly Dictionary<Pawn, List<Thing>> thingsByPawn = new Dictionary<Pawn, List<Thing>>();

  public SquadKitThingGroup(SquadKitThingKey key, SquadKitGearKind kind, Thing firstThing)
  {
    Key = key;
    Kind = kind;
    FirstThing = firstThing;
  }

  public SquadKitThingKey Key { get; }
  public SquadKitGearKind Kind { get; }
  public Thing FirstThing { get; }
  public int PawnCount => thingsByPawn.Count;
  public int TotalStackCount { get; private set; }

  public IEnumerable<KeyValuePair<Pawn, List<Thing>>> ThingsByPawn => thingsByPawn;

  public void Add(Pawn pawn, Thing thing)
  {
    if (pawn == null || thing == null || thing.Destroyed)
      return;
    if (thingsByPawn.TryGetValue(pawn, out var things) == false)
    {
      things = new List<Thing>();
      thingsByPawn[pawn] = things;
    }
    things.Add(thing);
    TotalStackCount += Math.Max(thing.stackCount, 1);
  }
}

public sealed class SquadKitThingKey : IEquatable<SquadKitThingKey>
{
  readonly ThingDef def;
  readonly ThingDef stuff;
  readonly ThingStyleDef styleDef;

  SquadKitThingKey(Thing thing)
  {
    def = thing.def;
    stuff = thing.Stuff;
    styleDef = thing.StyleDef;
  }

  public static SquadKitThingKey For(Thing thing)
  {
    return new SquadKitThingKey(thing);
  }

  public bool Equals(SquadKitThingKey other)
  {
    if (other == null)
      return false;
    return def == other.def && stuff == other.stuff && styleDef == other.styleDef;
  }

  public override bool Equals(object obj)
  {
    return Equals(obj as SquadKitThingKey);
  }

  public override int GetHashCode()
  {
    unchecked
    {
      var hash = def?.GetHashCode() ?? 0;
      hash = (hash * 397) ^ (stuff?.GetHashCode() ?? 0);
      hash = (hash * 397) ^ (styleDef?.GetHashCode() ?? 0);
      return hash;
    }
  }
}

public static class SquadKitGearUtility
{
  public static readonly Color ThingLabelColor = new Color(0.9f, 0.9f, 0.9f, 1f);
  public static readonly Color HighlightColor = new Color(0.5f, 0.5f, 0.5f, 1f);

  public const float ThingIconSize = 28f;
  public const float ThingRowHeight = 28f;
  public const float ThingLeftX = 36f;
  public const float StandardLineHeight = 22f;
  public const float CountColumnWidth = 58f;
  public const float InitialTabHeight = 450f;
  const float MinimumTabHeight = 250f;

  public static string CountLabel(int value, int total)
  {
    return value + " / " + total;
  }

  public static void UpdateScrollableTabHeight(ref Vector2 size, ref float scrollViewHeight, ref Vector2 scrollPosition, float contentHeight, float viewportHeight)
  {
    var availableHeight = UI.screenHeight - 35f - 165f - 30f;
    size.y = Mathf.Max(MinimumTabHeight, Mathf.Min(InitialTabHeight, availableHeight));
    scrollViewHeight = Mathf.Max(contentHeight + 20f, viewportHeight);
    scrollPosition.y = Mathf.Clamp(scrollPosition.y, 0f, Mathf.Max(0f, scrollViewHeight - viewportHeight));
  }

  public static List<SquadKitThingGroup> BuildGroups(IEnumerable<Pawn> pawns, SquadKitGearKind kind)
  {
    var groups = new Dictionary<SquadKitThingKey, SquadKitThingGroup>();
    foreach (var pawn in pawns)
    {
      foreach (var thing in ThingsFor(pawn, kind))
      {
        if (thing == null || thing.Destroyed)
          continue;
        var key = SquadKitThingKey.For(thing);
        if (groups.TryGetValue(key, out var group) == false)
        {
          group = new SquadKitThingGroup(key, kind, thing);
          groups[key] = group;
        }
        group.Add(pawn, thing);
      }
    }

    return groups.Values
      .OrderByDescending(ApparelSortOrder)
      .ThenBy(group => DisplayLabel(group, includeStackCount: false))
      .ToList();
  }

  public static string DisplayLabel(SquadKitThingGroup group, bool includeStackCount)
  {
    if (group?.FirstThing == null)
      return string.Empty;

    var label = GenLabel.ThingLabel(group.FirstThing, 1, includeHp: false, includeQuality: false).CapitalizeFirst();
    if (includeStackCount)
      label += " x" + group.TotalStackCount;
    return label;
  }

  public static float OverallArmor(Pawn pawn, StatDef stat)
  {
    if (pawn?.RaceProps?.body?.AllParts == null)
      return Mathf.Clamp(pawn?.GetStatValue(stat) ?? 0f, 0f, 2f);

    var armor = 0f;
    var naturalArmor = Mathf.Clamp01(pawn.GetStatValue(stat) / 2f);
    var apparel = pawn.apparel?.WornApparel;
    var parts = pawn.RaceProps.body.AllParts;
    for (var i = 0; i < parts.Count; i++)
    {
      var unprotected = 1f - naturalArmor;
      if (apparel != null)
      {
        for (var j = 0; j < apparel.Count; j++)
        {
          var item = apparel[j];
          if (item?.def?.apparel != null && item.def.apparel.CoversBodyPart(parts[i]))
          {
            var apparelArmor = Mathf.Clamp01(item.GetStatValue(stat) / 2f);
            unprotected *= 1f - apparelArmor;
          }
        }
      }
      armor += parts[i].coverageAbs * (1f - unprotected);
    }
    return Mathf.Clamp(armor * 2f, 0f, 2f);
  }

  public static bool ShouldShowOverallArmor(Pawn pawn)
  {
    if (pawn?.RaceProps == null)
      return false;
    if (pawn.RaceProps.Humanlike)
      return true;
    if (ShouldShowApparel(pawn))
      return true;
    return pawn.GetStatValue(StatDefOf.ArmorRating_Sharp) > 0f
      || pawn.GetStatValue(StatDefOf.ArmorRating_Blunt) > 0f
      || pawn.GetStatValue(StatDefOf.ArmorRating_Heat) > 0f;
  }

  public static bool ShouldShowInventory(Pawn pawn)
  {
    if (pawn?.inventory?.innerContainer == null)
      return false;
    if (pawn.RaceProps?.Humanlike != true)
      return pawn.inventory.innerContainer.Any;
    return true;
  }

  public static bool ShouldShowApparel(Pawn pawn)
  {
    if (pawn?.apparel == null)
      return false;
    if (pawn.RaceProps?.Humanlike != true)
      return pawn.apparel.WornApparel.Any();
    return true;
  }

  public static bool ShouldShowEquipment(Pawn pawn)
  {
    return pawn?.equipment != null;
  }

  public static bool CanDropGroup(SquadKitThingGroup group, bool inventory)
  {
    return group?.ThingsByPawn.Any(pair => pair.Value.Any(thing => CanDrop(pair.Key, thing, inventory))) == true;
  }

  public static void DropGroup(SquadKitThingGroup group, bool inventory)
  {
    if (group == null)
      return;

    Action dropAction = () => DropGroupNow(group, inventory);
    if (inventory == false && ModsConfig.BiotechActive)
    {
      foreach (var pair in group.ThingsByPawn)
      {
        foreach (var thing in pair.Value)
        {
          if (CanDrop(pair.Key, thing, inventory) && MechanitorUtility.TryConfirmBandwidthLossFromDroppingThing(pair.Key, thing, dropAction))
            return;
        }
      }
    }
    dropAction();
  }

  public static bool CanConsumeGroup(SquadKitThingGroup group)
  {
    return group?.ThingsByPawn.Any(pair => pair.Value.Any(thing => CanConsume(pair.Key, thing))) == true;
  }

  public static void ConsumeGroup(SquadKitThingGroup group)
  {
    if (group == null)
      return;

    var didAnything = false;
    foreach (var pair in group.ThingsByPawn)
    {
      var pawn = pair.Key;
      var thing = pair.Value.FirstOrDefault(item => CanConsume(pawn, item));
      if (thing == null)
        continue;
      FoodUtility.IngestFromInventoryNow(pawn, thing);
      didAnything = true;
    }

    if (didAnything)
      SoundDefOf.Tick_High.PlayOneShotOnCamera();
  }

  static IEnumerable<Thing> ThingsFor(Pawn pawn, SquadKitGearKind kind)
  {
    if (pawn == null)
      yield break;

    if (kind == SquadKitGearKind.Equipment)
    {
      if (pawn.equipment != null)
      {
        foreach (var equipment in pawn.equipment.AllEquipmentListForReading)
          yield return equipment;
      }
      if (pawn.apparel != null)
      {
        foreach (var apparel in pawn.apparel.WornApparel)
        {
          if (apparel?.def?.apparel?.layers?.Contains(ApparelLayerDefOf.Belt) == true)
            yield return apparel;
        }
      }
      yield break;
    }

    if (kind == SquadKitGearKind.Apparel)
    {
      if (pawn.apparel == null)
        yield break;
      foreach (var apparel in pawn.apparel.WornApparel)
      {
        if (apparel?.def?.apparel?.layers?.Contains(ApparelLayerDefOf.Belt) == false)
          yield return apparel;
      }
      yield break;
    }

    if (pawn.inventory?.innerContainer == null)
      yield break;
    foreach (var thing in pawn.inventory.innerContainer)
      yield return thing;
  }

  static void DropGroupNow(SquadKitThingGroup group, bool inventory)
  {
    var didAnything = false;
    foreach (var pair in group.ThingsByPawn.ToList())
    {
      var pawn = pair.Key;
      foreach (var thing in pair.Value.ToList())
      {
        if (CanDrop(pawn, thing, inventory) == false)
          continue;
        InterfaceDrop(pawn, thing, inventory);
        didAnything = true;
      }
    }

    if (didAnything)
      SoundDefOf.Tick_High.PlayOneShotOnCamera();
  }

  static void InterfaceDrop(Pawn pawn, Thing thing, bool inventory)
  {
    if (pawn == null || thing == null || thing.Destroyed)
      return;

    if (inventory == false && thing is Apparel apparel && pawn.apparel != null && pawn.apparel.WornApparel.Contains(apparel))
    {
      pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.RemoveApparel, apparel), JobTag.Misc);
      return;
    }

    if (inventory == false && thing is ThingWithComps equipment && pawn.equipment != null && pawn.equipment.AllEquipmentListForReading.Contains(equipment))
    {
      pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.DropEquipment, equipment), JobTag.Misc);
      return;
    }

    if (thing.def.destroyOnDrop || pawn.inventory?.innerContainer == null || pawn.Spawned == false || pawn.Map == null)
      return;

    pawn.inventory.innerContainer.TryDrop(thing, pawn.Position, pawn.Map, ThingPlaceMode.Near, out _);
  }

  static bool CanDrop(Pawn pawn, Thing thing, bool inventory)
  {
    if (pawn == null || thing == null || thing.Destroyed)
      return false;
    if (SquadKitSelection.CanControl(pawn) == false)
      return false;
    if (thing.def.destroyOnDrop)
      return false;

    if (inventory)
      return pawn.inventory?.innerContainer?.Contains(thing) == true && pawn.Spawned && pawn.Map != null;

    if (SquadKitSelection.CanControlColonist(pawn) == false)
      return false;
    if (pawn.IsQuestLodger() && EquipmentUtility.QuestLodgerCanUnequip(thing, pawn) == false)
      return false;
    if (pawn.kindDef?.destroyGearOnDrop == true)
      return false;
    if (thing is Apparel apparel && pawn.apparel != null && pawn.apparel.IsLocked(apparel))
      return false;

    return true;
  }

  static bool CanConsume(Pawn pawn, Thing thing)
  {
    if (SquadKitSelection.CanControlColonist(pawn) == false)
      return false;
    if (pawn.inventory?.innerContainer?.Contains(thing) != true)
      return false;
    return FoodUtility.WillIngestFromInventoryNow(pawn, thing);
  }

  static float ApparelSortOrder(SquadKitThingGroup group)
  {
    var apparel = group?.FirstThing as Apparel;
    var groups = apparel?.def?.apparel?.bodyPartGroups;
    if (groups == null || groups.Count == 0)
      return 0f;
    return groups[0].listOrder;
  }
}
