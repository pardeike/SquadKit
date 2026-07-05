using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SquadKit;

public enum SquadKitGroupTabKind
{
  None,
  Gears,
  Areas,
  Health
}

public static class SquadKitGroupTabMemory
{
  static SquadKitGroupTabKind rememberedTab = SquadKitGroupTabKind.None;
  static bool groupTabsWereVisible;

  public static string RememberedTabName => TabName(rememberedTab);

  public static bool NoteGroupTabsVisibility(bool visible)
  {
    if (visible)
    {
      if (groupTabsWereVisible)
        return false;
      groupTabsWereVisible = true;
      return true;
    }

    groupTabsWereVisible = false;
    return false;
  }

  public static void RestoreIfJustAppeared(MainTabWindow_Inspect pane, IEnumerable<InspectTabBase> groupTabs, bool justAppeared, bool preserveOtherOpenTabs = false)
  {
    if (justAppeared == false || pane == null)
      return;

    var type = TabType(rememberedTab);
    if (type == null)
    {
      if (preserveOtherOpenTabs && IsGroupTabType(pane.OpenTabType) == false)
        return;
      pane.OpenTabType = null;
      return;
    }

    foreach (var tab in groupTabs)
    {
      if (tab == null || tab.GetType() != type || tab.IsVisible == false)
        continue;
      if (pane.OpenTabType != type)
        tab.OnOpen();
      pane.OpenTabType = type;
      return;
    }

    pane.OpenTabType = null;
  }

  public static void RecordAfterToggle(InspectTabBase tab, IInspectPane pane)
  {
    if (IsGroupTab(tab) == false)
      return;
    rememberedTab = TabKind(pane?.OpenTabType);
  }

  public static string OpenTabName(MainTabWindow_Inspect pane)
  {
    return TabName(TabKind(pane?.OpenTabType));
  }

  public static void RememberNone(MainTabWindow_Inspect pane)
  {
    rememberedTab = SquadKitGroupTabKind.None;
    if (IsGroupTabType(pane?.OpenTabType))
      pane.OpenTabType = null;
  }

  static bool IsGroupTab(InspectTabBase tab)
  {
    return tab is ITab_Pawn_GroupGears || tab is ITab_Pawn_GroupAreas || tab is ITab_Pawn_GroupHealth;
  }

  static bool IsGroupTabType(Type type)
  {
    return type == typeof(ITab_Pawn_GroupGears) || type == typeof(ITab_Pawn_GroupAreas) || type == typeof(ITab_Pawn_GroupHealth);
  }

  static SquadKitGroupTabKind TabKind(Type type)
  {
    if (type == typeof(ITab_Pawn_GroupGears))
      return SquadKitGroupTabKind.Gears;
    if (type == typeof(ITab_Pawn_GroupAreas))
      return SquadKitGroupTabKind.Areas;
    if (type == typeof(ITab_Pawn_GroupHealth))
      return SquadKitGroupTabKind.Health;
    return SquadKitGroupTabKind.None;
  }

  static Type TabType(SquadKitGroupTabKind kind)
  {
    if (kind == SquadKitGroupTabKind.Gears)
      return typeof(ITab_Pawn_GroupGears);
    if (kind == SquadKitGroupTabKind.Areas)
      return typeof(ITab_Pawn_GroupAreas);
    if (kind == SquadKitGroupTabKind.Health)
      return typeof(ITab_Pawn_GroupHealth);
    return null;
  }

  static string TabName(SquadKitGroupTabKind kind)
  {
    if (kind == SquadKitGroupTabKind.Gears)
      return "gears";
    if (kind == SquadKitGroupTabKind.Areas)
      return "areas";
    if (kind == SquadKitGroupTabKind.Health)
      return "health";
    return "none";
  }
}
