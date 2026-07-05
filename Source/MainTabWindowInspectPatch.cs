using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SquadKit;

[HarmonyPatch(typeof(MainTabWindow_Inspect), "get_CurTabs")]
public static class MainTabWindowInspectCurTabsPatch
{
  static readonly InspectTabBase[] groupTabs =
  [
    // InspectPaneUtility lays inspect tabs from right to left.
    // Keep this reversed so the visible order is Gears, Areas, Health.
    InspectTabManager.GetSharedInstance(typeof(ITab_Pawn_GroupHealth)),
    InspectTabManager.GetSharedInstance(typeof(ITab_Pawn_GroupAreas)),
    InspectTabManager.GetSharedInstance(typeof(ITab_Pawn_GroupGears))
  ];

  public static InspectTabBase[] GroupTabs => groupTabs;

  static void Postfix(MainTabWindow_Inspect __instance, ref IEnumerable<InspectTabBase> __result)
  {
    var shouldShowGroupTabs = SquadKitSelection.ShouldShowGroupTabs();
    if (shouldShowGroupTabs == false)
    {
      SquadKitGroupTabMemory.NoteGroupTabsVisibility(visible: false);
      return;
    }

    var hadExistingTabs = __result != null;
    var justAppeared = SquadKitGroupTabMemory.NoteGroupTabsVisibility(visible: true);
    if (hadExistingTabs == false)
      __result = groupTabs;
    else
      __result = AppendMissingGroupTabs(__result);
    SquadKitGroupTabMemory.RestoreIfJustAppeared(__instance, groupTabs, justAppeared, preserveOtherOpenTabs: hadExistingTabs);
  }

  static IEnumerable<InspectTabBase> AppendMissingGroupTabs(IEnumerable<InspectTabBase> tabs)
  {
    var list = new List<InspectTabBase>();
    var hasGears = false;
    var hasAreas = false;
    var hasHealth = false;

    foreach (var tab in tabs)
    {
      list.Add(tab);
      if (tab is ITab_Pawn_GroupGears)
        hasGears = true;
      else if (tab is ITab_Pawn_GroupAreas)
        hasAreas = true;
      else if (tab is ITab_Pawn_GroupHealth)
        hasHealth = true;
    }

    foreach (var tab in groupTabs)
    {
      if (tab is ITab_Pawn_GroupGears && hasGears)
        continue;
      if (tab is ITab_Pawn_GroupAreas && hasAreas)
        continue;
      if (tab is ITab_Pawn_GroupHealth && hasHealth)
        continue;
      list.Add(tab);
    }

    return list;
  }
}

[HarmonyPatch(typeof(InspectPaneUtility), "ToggleTab")]
public static class InspectPaneUtilityToggleTabPatch
{
  static void Postfix(InspectTabBase tab, IInspectPane pane)
  {
    SquadKitGroupTabMemory.RecordAfterToggle(tab, pane);
  }
}

[HarmonyPatch]
public static class InspectPaneUtilityDrawTabPatch
{
  static bool Prepare() => TargetMethod() != null;

  static MethodBase TargetMethod()
  {
    return AccessTools.GetDeclaredMethods(typeof(InspectPaneUtility))
      .FirstOrDefault(method => method.Name.StartsWith("<DoTabs>g__Do|", StringComparison.Ordinal));
  }

  static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
  {
    var vanillaTranslate = AccessTools.Method(typeof(Translator), nameof(Translator.Translate), [typeof(string)]);
    var squadKitTranslate = AccessTools.Method(typeof(SquadKitTabLabelUtility), nameof(SquadKitTabLabelUtility.TranslateInspectTabLabel));
    foreach (var instruction in instructions)
    {
      if (instruction.Calls(vanillaTranslate))
        yield return new CodeInstruction(OpCodes.Call, squadKitTranslate);
      else
        yield return instruction;
    }
  }
}
