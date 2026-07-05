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
  public static InspectTabBase[] GroupTabs => SquadKitGroupTabs.InspectPaneOrder.Select(definition => definition.Tab).ToArray();

  static void Postfix(MainTabWindow_Inspect __instance, ref IEnumerable<InspectTabBase> __result)
  {
    var visibleGroupTabs = SquadKitGroupTabs.VisibleTabs().ToArray();
    if (visibleGroupTabs.Length == 0)
    {
      SquadKitGroupTabMemory.NoteGroupTabsVisibility(visibleGroupTabs);
      return;
    }

    var hadExistingTabs = __result != null;
    var visibilityChanged = SquadKitGroupTabMemory.NoteGroupTabsVisibility(visibleGroupTabs);
    if (hadExistingTabs == false)
      __result = visibleGroupTabs;
    else
      __result = AppendMissingGroupTabs(__result, visibleGroupTabs);
    SquadKitGroupTabMemory.RestoreIfVisibilityChanged(__instance, visibleGroupTabs, visibilityChanged, preserveOtherOpenTabs: hadExistingTabs);
  }

  static IEnumerable<InspectTabBase> AppendMissingGroupTabs(IEnumerable<InspectTabBase> tabs, IEnumerable<InspectTabBase> visibleGroupTabs)
  {
    var list = new List<InspectTabBase>();
    var presentTypes = new HashSet<Type>();

    foreach (var tab in tabs)
    {
      list.Add(tab);
      if (tab != null)
        presentTypes.Add(tab.GetType());
    }

    foreach (var tab in visibleGroupTabs)
    {
      if (tab == null || presentTypes.Contains(tab.GetType()))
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
