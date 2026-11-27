using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SquadKit;

public class ITab_Pawn_GroupAreas : ITab
{
  const float AssignButtonWidth = 70f;
  const float AreaActionGap = 20f;

  Vector2 scrollPosition = Vector2.zero;
  float scrollViewHeight;

  public override bool IsVisible => SquadKitSelection.ShouldShowAreaTab();

  public ITab_Pawn_GroupAreas()
  {
    size = new Vector2(460f, 450f);
    labelKey = SquadKitTabLabelUtility.AreaTabLabelKey;
    tutorTag = "SquadKitAreas";
  }

  protected override void FillTab()
  {
    var pawns = SquadKitSelection.SelectedPawnsForAreaTab();
    if (SquadKitSelection.ShouldShowAreaTab() == false || pawns.Count == 0)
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

    var areas = AllowedAreas().ToList();
    var areaBoxWidth = CalculateAreaBoxWidth(areas, viewRect.width);
    var curY = 0f;
    foreach (var area in areas)
      DrawAreaRow(ref curY, viewRect.width, pawns, area, areaBoxWidth);

    curY += 10f;
    var buttonWidth = 170f;
    var manageRect = new Rect((viewRect.width - buttonWidth) / 2f, curY, buttonWidth, 32f);
    if (Widgets.ButtonText(manageRect, "ManageAreas".Translate()) && Find.CurrentMap != null)
      Find.WindowStack.Add(new Dialog_ManageAreas(Find.CurrentMap));
    curY += manageRect.height + 8f;

    if (Event.current.type == EventType.Layout)
      SquadKitGearUtility.UpdateScrollableTabHeight(ref size, ref scrollViewHeight, ref scrollPosition, curY, outRect.height);

    Widgets.EndScrollView();
    Widgets.EndGroup();
    GUI.color = Color.white;
    Text.Anchor = TextAnchor.UpperLeft;
    Text.WordWrap = true;
  }

  static IEnumerable<Area> AllowedAreas()
  {
    yield return null;

    var manager = Find.CurrentMap?.areaManager;
    if (manager?.AllAreas == null)
      yield break;

    foreach (var area in manager.AllAreas)
    {
      if (area?.AssignableAsAllowed() == true)
        yield return area;
    }
  }

  static float CalculateAreaBoxWidth(List<Area> areas, float rowWidth)
  {
    var oldFont = Text.Font;
    var oldWordWrap = Text.WordWrap;
    Text.Font = GameFont.Tiny;
    Text.WordWrap = false;

    var maxLabelWidth = 0f;
    foreach (var area in areas)
      maxLabelWidth = Mathf.Max(maxLabelWidth, Text.CalcSize(AreaUtility.AreaAllowedLabel_Area(area)).x);

    Text.Font = oldFont;
    Text.WordWrap = oldWordWrap;

    var assignLeft = rowWidth - (AssignButtonWidth + 2f);
    var countLeft = assignLeft - AreaActionGap - SquadKitGearUtility.CountColumnWidth;
    var availableWidth = countLeft - 4f;
    var desiredWidth = Mathf.Max(Mathf.Ceil(maxLabelWidth + 8f), rowWidth / 3f);
    return Mathf.Min(desiredWidth, Mathf.Max(0f, availableWidth));
  }

  static void DrawAreaRow(ref float y, float width, List<Pawn> pawns, Area area, float areaBoxWidth)
  {
    var rowRect = new Rect(0f, y, width, SquadKitGearUtility.ThingRowHeight);
    if (Mouse.IsOver(rowRect))
    {
      GUI.color = SquadKitGearUtility.HighlightColor;
      GUI.DrawTexture(rowRect, TexUI.HighlightTex);
      GUI.color = Color.white;
      area?.MarkForDraw();
    }

    var assignRect = new Rect(rowRect.xMax - (AssignButtonWidth + 2f), y + 2f, AssignButtonWidth, 24f);
    if (Widgets.ButtonText(assignRect, "AssignButton".Translate(), active: pawns.Count > 0))
      AssignArea(pawns, area);

    var countRect = new Rect(assignRect.xMin - AreaActionGap - SquadKitGearUtility.CountColumnWidth, y, SquadKitGearUtility.CountColumnWidth, SquadKitGearUtility.ThingRowHeight);
    Text.Anchor = TextAnchor.MiddleRight;
    GUI.color = SquadKitGearUtility.ThingLabelColor;
    var assignedCount = pawns.Count(pawn => pawn.playerSettings?.AreaRestrictionInPawnCurrentMap == area);
    Widgets.Label(countRect, SquadKitGearUtility.CountLabel(assignedCount, pawns.Count));
    GUI.color = Color.white;
    Text.Anchor = TextAnchor.UpperLeft;

    var label = AreaUtility.AreaAllowedLabel_Area(area);
    var areaBoxRect = new Rect(0f, y + 2f, areaBoxWidth, 24f);
    if (pawns.Count > 0 && Widgets.ButtonInvisible(areaBoxRect))
      AssignArea(pawns, area);
    DrawAreaBox(areaBoxRect, area, label, pawns.Count > 0 && assignedCount == pawns.Count);

    TooltipHandler.TipRegion(rowRect, label);
    y += SquadKitGearUtility.ThingRowHeight;
  }

  static void DrawAreaBox(Rect rect, Area area, string label, bool selected)
  {
    rect = rect.ContractedBy(1f);
    GUI.color = Color.white;
    GUI.DrawTexture(rect, area != null ? area.ColorTexture : BaseContent.GreyTex);

    Text.Anchor = TextAnchor.MiddleLeft;
    Text.Font = GameFont.Tiny;
    Text.WordWrap = false;
    GUI.color = SquadKitGearUtility.ThingLabelColor;
    var labelRect = rect;
    labelRect.xMin += 3f;
    labelRect.yMin += 2f;
    Widgets.Label(labelRect, label.Truncate(labelRect.width));
    Text.WordWrap = true;
    Text.Font = GameFont.Small;
    GUI.color = Color.white;
    Text.Anchor = TextAnchor.UpperLeft;

    if (selected)
      Widgets.DrawBox(rect, 2);
  }

  static void AssignArea(List<Pawn> pawns, Area area)
  {
    var changed = false;
    var appliedCount = 0;
    foreach (var pawn in pawns)
    {
      if (SquadKitSelection.SupportsAllowedAreas(pawn) == false)
        continue;
      appliedCount++;
      if (pawn.playerSettings.AreaRestrictionInPawnCurrentMap == area)
        continue;
      pawn.playerSettings.AreaRestrictionInPawnCurrentMap = area;
      changed = true;
    }

    if (changed)
    {
      SoundDefOf.Designate_DragStandard_Changed_NoCam.PlayOneShotOnCamera();
      SquadKitMessageUtility.ShowPartialActionResult("Assigned area to", appliedCount);
    }
  }
}
