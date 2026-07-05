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
  static HashSet<SquadKitGroupTabKind> visibleTabs = new HashSet<SquadKitGroupTabKind>();

  public static string RememberedTabName => TabName(rememberedTab);

  public static bool NoteGroupTabsVisibility(IEnumerable<InspectTabBase> tabs)
  {
    var currentVisibleTabs = new HashSet<SquadKitGroupTabKind>();
    if (tabs != null)
    {
      foreach (var tab in tabs)
      {
        var kind = TabKind(tab?.GetType());
        if (kind != SquadKitGroupTabKind.None)
          currentVisibleTabs.Add(kind);
      }
    }

    var visibilityChanged = currentVisibleTabs.SetEquals(visibleTabs) == false;
    visibleTabs = currentVisibleTabs;
    return visibilityChanged && currentVisibleTabs.Count > 0;
  }

  public static void RestoreIfVisibilityChanged(MainTabWindow_Inspect pane, IEnumerable<InspectTabBase> groupTabs, bool visibilityChanged, bool preserveOtherOpenTabs = false)
  {
    if (visibilityChanged == false || pane == null)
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

    if (preserveOtherOpenTabs && IsGroupTabType(pane.OpenTabType) == false)
      return;

    foreach (var tab in groupTabs)
    {
      if (tab == null || tab.IsVisible == false)
        continue;
      var fallbackType = tab.GetType();
      if (pane.OpenTabType != fallbackType)
        tab.OnOpen();
      pane.OpenTabType = fallbackType;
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
    return SquadKitGroupTabs.IsGroupTab(tab);
  }

  static bool IsGroupTabType(Type type)
  {
    return SquadKitGroupTabs.IsGroupTabType(type);
  }

  static SquadKitGroupTabKind TabKind(Type type)
  {
    return SquadKitGroupTabs.KindFor(type);
  }

  static Type TabType(SquadKitGroupTabKind kind)
  {
    return SquadKitGroupTabs.TypeFor(kind);
  }

  static string TabName(SquadKitGroupTabKind kind)
  {
    return SquadKitGroupTabs.NameFor(kind);
  }
}
