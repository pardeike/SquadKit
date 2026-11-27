using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace SquadKit;

public class ITab_Pawn_GroupHealth : ITab
{
  static readonly MedicalCareCategory mixedMedicalCare = unchecked((MedicalCareCategory)(-1));

  const float FoodButtonWidth = 180f;
  const float CheckboxSize = 24f;

  Vector2 scrollPosition = Vector2.zero;
  float scrollViewHeight;

  public override bool IsVisible => SquadKitSelection.ShouldShowHealthPolicyTab();

  public ITab_Pawn_GroupHealth()
  {
    size = new Vector2(460f, 450f);
    labelKey = "TabHealth";
    tutorTag = "SquadKitHealth";
  }

  protected override void FillTab()
  {
    var pawns = SquadKitSelection.SelectedPawnsForHealthPolicyTab();
    if (SquadKitSelection.ShouldShowHealthPolicyTab() == false || pawns.Count == 0)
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
    DrawFoodPolicyRow(ref curY, viewRect.width, pawns);
    DrawMedicalCareRow(ref curY, viewRect.width, pawns);
    DrawSelfTendRow(ref curY, viewRect.width, pawns);

    if (Event.current.type == EventType.Layout)
      SquadKitGearUtility.UpdateScrollableTabHeight(ref size, ref scrollViewHeight, ref scrollPosition, curY, outRect.height);

    Widgets.EndScrollView();
    Widgets.EndGroup();
    GUI.color = Color.white;
    Text.Anchor = TextAnchor.UpperLeft;
    Text.WordWrap = true;
  }

  static void DrawFoodPolicyRow(ref float y, float width, List<Pawn> selectedPawns)
  {
    var pawns = SquadKitHealthUtility.FoodPolicyPawns(selectedPawns);
    if (pawns.Count == 0)
      return;

    var policy = SquadKitHealthUtility.MostCommonFoodPolicy(pawns, out var matchingCount);
    var actionRect = ActionRect(y, width, FoodButtonWidth);
    var rowRect = DrawRowLabel(y, width, actionRect, "AllowFood".Translate());
    TooltipHandler.TipRegionByKey(rowRect, "FoodRestrictionDescription");

    if (policy == null)
    {
      y += SquadKitGearUtility.ThingRowHeight + 4f;
      return;
    }

    var allSame = matchingCount == pawns.Count;
    if (Widgets.ButtonText(actionRect, allSame ? policy.label : string.Empty))
    {
      var options = new List<FloatMenuOption>();
      foreach (var restriction in Current.Game.foodRestrictionDatabase.AllFoodRestrictions)
      {
        var localRestriction = restriction;
        options.Add(new FloatMenuOption(localRestriction.label, () =>
        {
          var appliedCount = SquadKitHealthUtility.SetFoodPolicy(pawns, localRestriction);
          SquadKitMessageUtility.ShowPartialActionResult("Set food policy for", appliedCount);
        }));
      }
      options.Add(new FloatMenuOption("ManageFoodPolicies".Translate() + "...", () => Find.WindowStack.Add(new Dialog_ManageFoodPolicies(policy))));
      Find.WindowStack.Add(new FloatMenu(options));
    }

    y += SquadKitGearUtility.ThingRowHeight + 4f;
  }

  static void DrawMedicalCareRow(ref float y, float width, List<Pawn> selectedPawns)
  {
    var pawns = SquadKitHealthUtility.MedicalCarePawns(selectedPawns);
    if (pawns.Count == 0)
      return;

    var mostCommonMedCare = SquadKitHealthUtility.MostCommonMedicalCare(pawns, out var matchingCount);
    var actionRect = ActionRect(y, width, MedicalCareUtility.CareSetterWidth);
    actionRect.height = MedicalCareUtility.CareSetterHeight;
    var rowRect = DrawRowLabel(y, width, actionRect, "AllowMedicine".Translate());
    TooltipHandler.TipRegionByKey(rowRect, "MedicineQualityDescription");

    var allSame = matchingCount == pawns.Count;
    var displayMedCare = allSame ? mostCommonMedCare : mixedMedicalCare;
    var selectedMedCare = displayMedCare;
    MedicalCareUtility.MedicalCareSetter(actionRect, ref selectedMedCare);
    if (selectedMedCare != displayMedCare && selectedMedCare != mixedMedicalCare)
    {
      var appliedCount = SquadKitHealthUtility.SetMedicalCare(pawns, selectedMedCare);
      SquadKitMessageUtility.ShowPartialActionResult("Set medical care for", appliedCount);
    }

    y += SquadKitGearUtility.ThingRowHeight + 4f;
  }

  static void DrawSelfTendRow(ref float y, float width, List<Pawn> selectedPawns)
  {
    var pawns = SquadKitHealthUtility.SelfTendPawns(selectedPawns);
    if (pawns.Count == 0)
      return;

    var enabledCount = pawns.Count(pawn => pawn.playerSettings?.selfTend == true);
    var actionRect = ActionRect(y, width, CheckboxSize);
    actionRect.height = CheckboxSize;
    var rowRect = DrawRowLabel(y, width, actionRect, "AllowSelfTend".Translate());
    TooltipHandler.TipRegion(rowRect, "AllowSelfTendTip".Translate(Faction.OfPlayer.def.pawnsPlural, 0.7f.ToStringPercent()).CapitalizeFirst());

    var currentState = enabledCount == 0
      ? MultiCheckboxState.Off
      : enabledCount == pawns.Count
        ? MultiCheckboxState.On
        : MultiCheckboxState.Partial;
    var newState = Widgets.CheckboxMulti(actionRect, currentState);
    if (newState != currentState && newState != MultiCheckboxState.Partial)
    {
      var appliedCount = SquadKitHealthUtility.SetSelfTend(pawns, newState == MultiCheckboxState.On);
      SquadKitMessageUtility.ShowPartialActionResult("Set self-tend for", appliedCount);
    }

    y += SquadKitGearUtility.ThingRowHeight + 4f;
  }

  static Rect DrawRowLabel(float y, float width, Rect actionRect, string label)
  {
    var rowRect = new Rect(0f, y, width, SquadKitGearUtility.ThingRowHeight);
    Widgets.DrawHighlightIfMouseover(rowRect);

    var labelRect = new Rect(0f, y, Mathf.Max(0f, actionRect.xMin - 4f), SquadKitGearUtility.ThingRowHeight);

    Text.Anchor = TextAnchor.MiddleLeft;
    GUI.color = SquadKitGearUtility.ThingLabelColor;
    Widgets.Label(labelRect, (label + ":").Truncate(labelRect.width));

    GUI.color = Color.white;
    Text.Anchor = TextAnchor.UpperLeft;
    return rowRect;
  }

  static Rect ActionRect(float y, float width, float actionWidth)
  {
    return new Rect(width - actionWidth, y + 2f, actionWidth, 24f);
  }
}
