using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace SquadKit;

public class ITab_Pawn_GroupGears : ITab
{
  Vector2 scrollPosition = Vector2.zero;
  float scrollViewHeight;

  public override bool IsVisible => SquadKitSelection.ShouldShowGearTab();

  public ITab_Pawn_GroupGears()
  {
    size = new Vector2(460f, 450f);
    labelKey = "TabGear";
    tutorTag = "SquadKitGears";
  }

  protected override void FillTab()
  {
    var pawns = SquadKitSelection.SelectedPawnsForGearTab();
    if (SquadKitSelection.ShouldShowGearTab() == false || pawns.Count == 0)
      return;

    Text.Font = GameFont.Small;
    var rect = new Rect(0f, 20f, size.x, size.y - 20f);
    var contentRect = rect.ContractedBy(10f);
    Widgets.BeginGroup(contentRect);
    Text.Font = GameFont.Small;
    GUI.color = Color.white;

    var outRect = new Rect(0f, 0f, contentRect.width, contentRect.height);
    var viewRect = new Rect(0f, 0f, contentRect.width - 16f, Mathf.Max(scrollViewHeight, outRect.height));
    Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);

    var curY = 0f;
    TryDrawMassInfo(ref curY, viewRect.width, pawns);
    TryDrawComfyTemperatureRange(ref curY, viewRect.width, pawns);
    DrawOverallArmor(ref curY, viewRect.width, pawns);
    DrawThingSection(ref curY, viewRect.width, pawns, "Inventory".Translate(), SquadKitGearKind.Inventory);
    DrawThingSection(ref curY, viewRect.width, pawns, "Equipment".Translate(), SquadKitGearKind.Equipment);
    DrawThingSection(ref curY, viewRect.width, pawns, "Apparel".Translate(), SquadKitGearKind.Apparel);

    if (Event.current.type == EventType.Layout)
      SquadKitGearUtility.UpdateScrollableTabHeight(ref size, ref scrollViewHeight, ref scrollPosition, curY, outRect.height);

    Widgets.EndScrollView();
    Widgets.EndGroup();
    GUI.color = Color.white;
    Text.Anchor = TextAnchor.UpperLeft;
    Text.WordWrap = true;
  }

  static void TryDrawMassInfo(ref float curY, float width, List<Pawn> pawns)
  {
    var massPawns = pawns.Where(pawn => pawn.Dead == false && SquadKitGearUtility.ShouldShowInventory(pawn)).ToList();
    if (massPawns.Count == 0)
      return;

    var carried = massPawns.Sum(pawn => MassUtility.GearAndInventoryMass(pawn));
    var capacity = massPawns.Sum(pawn => MassUtility.Capacity(pawn));
    Widgets.Label(new Rect(0f, curY, width, SquadKitGearUtility.StandardLineHeight), "MassCarried".Translate(carried.ToString("0.##"), capacity.ToString("0.##")));
    curY += SquadKitGearUtility.StandardLineHeight;
  }

  static void TryDrawComfyTemperatureRange(ref float curY, float width, List<Pawn> pawns)
  {
    var livingPawns = pawns.Where(pawn => pawn.Dead == false).ToList();
    if (livingPawns.Count == 0)
      return;

    var minTemps = livingPawns.Select(pawn => pawn.GetStatValue(StatDefOf.ComfyTemperatureMin)).ToList();
    var maxTemps = livingPawns.Select(pawn => pawn.GetStatValue(StatDefOf.ComfyTemperatureMax)).ToList();
    var text = "ComfyTemperatureRange".Translate() + ": "
      + minTemps.Min().ToStringTemperature("F0") + " - " + minTemps.Max().ToStringTemperature("F0")
      + " ~ "
      + maxTemps.Min().ToStringTemperature("F0") + " - " + maxTemps.Max().ToStringTemperature("F0");
    Widgets.Label(new Rect(0f, curY, width, SquadKitGearUtility.StandardLineHeight), text);
    curY += SquadKitGearUtility.StandardLineHeight;
  }

  static void DrawOverallArmor(ref float curY, float width, List<Pawn> pawns)
  {
    var armorPawns = pawns.Where(SquadKitGearUtility.ShouldShowOverallArmor).ToList();
    if (armorPawns.Count == 0)
      return;

    Widgets.ListSeparator(ref curY, width, "OverallArmor".Translate());
    DrawArmorRange(ref curY, width, armorPawns, StatDefOf.ArmorRating_Sharp, "ArmorSharp".Translate());
    DrawArmorRange(ref curY, width, armorPawns, StatDefOf.ArmorRating_Blunt, "ArmorBlunt".Translate());
    DrawArmorRange(ref curY, width, armorPawns, StatDefOf.ArmorRating_Heat, "ArmorHeat".Translate());
  }

  static void DrawArmorRange(ref float curY, float width, List<Pawn> pawns, StatDef stat, string label)
  {
    var values = pawns.Select(pawn => SquadKitGearUtility.OverallArmor(pawn, stat)).ToList();
    var rect = new Rect(0f, curY, width, 100f);
    Widgets.Label(rect, label.Truncate(120f));
    rect.xMin += 120f;
    Widgets.Label(rect, values.Min().ToStringPercent() + " - " + values.Max().ToStringPercent());
    curY += SquadKitGearUtility.StandardLineHeight;
  }

  static void DrawThingSection(ref float curY, float width, List<Pawn> pawns, string label, SquadKitGearKind kind)
  {
    Widgets.ListSeparator(ref curY, width, label);
    var inventory = kind == SquadKitGearKind.Inventory;
    foreach (var group in SquadKitGearUtility.BuildGroups(pawns, kind))
      DrawThingRow(ref curY, width, group, pawns.Count, inventory);
  }

  static void DrawThingRow(ref float y, float width, SquadKitThingGroup group, int selectedPawnCount, bool inventory)
  {
    var rowRect = new Rect(0f, y, width, SquadKitGearUtility.ThingRowHeight);
    var actionRight = rowRect.xMax;

    if (inventory)
    {
      var dropRect = new Rect(actionRight - 24f, y + 2f, 24f, 24f);
      actionRight = dropRect.xMin - 4f;
      var canDrop = SquadKitGearUtility.CanDropGroup(group, inventory: true);
      var dropColor = canDrop ? Color.white : Color.grey;
      var dropMouseoverColor = canDrop ? GenUI.MouseoverColor : dropColor;
      TooltipHandler.TipRegion(dropRect, "DropThing".Translate());
      if (Widgets.ButtonImage(dropRect, TexButton.Drop, dropColor, dropMouseoverColor, canDrop) && canDrop)
        SquadKitGearUtility.DropGroup(group, inventory: true);

      if (SquadKitGearUtility.CanConsumeGroup(group))
      {
        var consumeRect = new Rect(actionRight - 24f, y + 2f, 24f, 24f);
        actionRight = consumeRect.xMin - 4f;
        if (group.FirstThing != null)
          TooltipHandler.TipRegionByKey(consumeRect, "ConsumeThing", group.FirstThing.LabelNoCount, group.FirstThing);
        if (Widgets.ButtonImage(consumeRect, TexButton.Ingest))
          SquadKitGearUtility.ConsumeGroup(group);
      }
    }
    else
    {
      var dropRect = new Rect(actionRight - 24f, y + 2f, 24f, 24f);
      actionRight = dropRect.xMin - 4f;
      var canDrop = SquadKitGearUtility.CanDropGroup(group, inventory: false);
      var color = canDrop ? Color.white : Color.grey;
      var mouseoverColor = canDrop ? GenUI.MouseoverColor : color;
      TooltipHandler.TipRegion(dropRect, "DropThing".Translate());
      if (Widgets.ButtonImage(dropRect, TexButton.Drop, color, mouseoverColor, canDrop) && canDrop)
        SquadKitGearUtility.DropGroup(group, inventory: false);
    }

    var countRect = new Rect(actionRight - SquadKitGearUtility.CountColumnWidth, y, SquadKitGearUtility.CountColumnWidth - 4f, SquadKitGearUtility.ThingRowHeight);
    actionRight = countRect.xMin - 4f;
    Text.Anchor = TextAnchor.MiddleRight;
    GUI.color = SquadKitGearUtility.ThingLabelColor;
    Widgets.Label(countRect, SquadKitGearUtility.CountLabel(group.PawnCount, selectedPawnCount));
    GUI.color = Color.white;
    Text.Anchor = TextAnchor.UpperLeft;

    var labelArea = new Rect(rowRect.x, rowRect.y, Mathf.Max(0f, actionRight - rowRect.x), rowRect.height);
    if (Mouse.IsOver(labelArea))
    {
      GUI.color = SquadKitGearUtility.HighlightColor;
      GUI.DrawTexture(labelArea, TexUI.HighlightTex);
      GUI.color = Color.white;
    }

    if (group.FirstThing?.def?.DrawMatSingle?.mainTexture != null)
      Widgets.ThingIcon(new Rect(4f, y, SquadKitGearUtility.ThingIconSize, SquadKitGearUtility.ThingIconSize), group.FirstThing);

    Text.Anchor = TextAnchor.MiddleLeft;
    GUI.color = SquadKitGearUtility.ThingLabelColor;
    var labelRect = new Rect(SquadKitGearUtility.ThingLeftX, y, Mathf.Max(0f, actionRight - SquadKitGearUtility.ThingLeftX), rowRect.height);
    Text.WordWrap = false;
    Widgets.Label(labelRect, SquadKitGearUtility.DisplayLabel(group, inventory).Truncate(labelRect.width));
    Text.WordWrap = true;
    GUI.color = Color.white;
    Text.Anchor = TextAnchor.UpperLeft;

    if (Mouse.IsOver(labelArea) && group.FirstThing != null)
      TooltipHandler.TipRegion(labelArea, group.FirstThing.GetTooltip());

    y += SquadKitGearUtility.ThingRowHeight;
  }
}
