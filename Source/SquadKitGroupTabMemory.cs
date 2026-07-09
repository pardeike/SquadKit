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
  static SquadKitGroupTabKind currentOpenGroupTab = SquadKitGroupTabKind.None;

  public static string RememberedTabName => TabName(currentOpenGroupTab);

  public static bool NoteGroupTabsVisibility(IEnumerable<InspectTabBase> tabs)
  {
    return false;
  }

  public static void RestoreIfVisibilityChanged(MainTabWindow_Inspect pane, IEnumerable<InspectTabBase> groupTabs, bool visibilityChanged, bool preserveOtherOpenTabs = false)
  {
    if (visibilityChanged)
      ApplyTransition(pane, pane?.OpenTabType, groupTabs, groupTabs);
  }

  public static void ApplyTransition(MainTabWindow_Inspect pane, Type previousOpenTabType, IEnumerable<InspectTabBase> currentTabs, IEnumerable<InspectTabBase> visibleGroupTabs)
  {
    if (pane == null)
      return;

    var availableTabs = AvailableTabsByType(currentTabs);
    var visibleGroups = VisibleGroupKinds(visibleGroupTabs);
    var nextOpenTabType = TransitionTarget(previousOpenTabType, availableTabs, visibleGroups);
    OpenTab(pane, availableTabs, nextOpenTabType);
  }

  public static void RecordAfterToggle(InspectTabBase tab, IInspectPane pane)
  {
    currentOpenGroupTab = TabKind(pane?.OpenTabType);
  }

  public static string OpenTabName(MainTabWindow_Inspect pane)
  {
    currentOpenGroupTab = TabKind(pane?.OpenTabType);
    return TabName(currentOpenGroupTab);
  }

  public static void RememberNone(MainTabWindow_Inspect pane)
  {
    currentOpenGroupTab = SquadKitGroupTabKind.None;
    if (IsGroupTabType(pane?.OpenTabType))
      pane.OpenTabType = null;
  }

  static Type TransitionTarget(Type previousOpenTabType, Dictionary<Type, InspectTabBase> availableTabs, HashSet<SquadKitGroupTabKind> visibleGroups)
  {
    if (previousOpenTabType == null)
      return null;

    if (previousOpenTabType == typeof(RimWorld.ITab_Pawn_Gear))
      return TargetGroupTabOrCurrent(SquadKitGroupTabKind.Gears, previousOpenTabType, availableTabs, visibleGroups);

    if (previousOpenTabType == typeof(RimWorld.ITab_Pawn_Health))
      return TargetGroupTabOrCurrent(SquadKitGroupTabKind.Health, previousOpenTabType, availableTabs, visibleGroups);

    if (IsGroupTabType(previousOpenTabType))
      return TargetFromGroupTab(previousOpenTabType, availableTabs, visibleGroups);

    return availableTabs.ContainsKey(previousOpenTabType) ? previousOpenTabType : null;
  }

  static Type TargetGroupTabOrCurrent(SquadKitGroupTabKind kind, Type currentType, Dictionary<Type, InspectTabBase> availableTabs, HashSet<SquadKitGroupTabKind> visibleGroups)
  {
    if (visibleGroups.Contains(kind))
      return TabType(kind);

    return availableTabs.ContainsKey(currentType) ? currentType : null;
  }

  static Type TargetFromGroupTab(Type previousOpenTabType, Dictionary<Type, InspectTabBase> availableTabs, HashSet<SquadKitGroupTabKind> visibleGroups)
  {
    var kind = TabKind(previousOpenTabType);
    if (visibleGroups.Contains(kind))
      return previousOpenTabType;

    if (visibleGroups.Count == 0)
    {
      var vanillaType = VanillaTabTypeFor(kind);
      if (vanillaType != null && availableTabs.ContainsKey(vanillaType))
        return vanillaType;
    }

    return null;
  }

  static Dictionary<Type, InspectTabBase> AvailableTabsByType(IEnumerable<InspectTabBase> tabs)
  {
    var availableTabs = new Dictionary<Type, InspectTabBase>();
    if (tabs == null)
      return availableTabs;

    foreach (var tab in tabs)
    {
      var type = tab?.GetType();
      if (type != null && availableTabs.ContainsKey(type) == false)
        availableTabs.Add(type, tab);
    }

    return availableTabs;
  }

  static HashSet<SquadKitGroupTabKind> VisibleGroupKinds(IEnumerable<InspectTabBase> tabs)
  {
    var visibleGroups = new HashSet<SquadKitGroupTabKind>();
    if (tabs == null)
      return visibleGroups;

    foreach (var tab in tabs)
    {
      var kind = TabKind(tab?.GetType());
      if (kind != SquadKitGroupTabKind.None && tab.IsVisible)
        visibleGroups.Add(kind);
    }

    return visibleGroups;
  }

  static void OpenTab(MainTabWindow_Inspect pane, Dictionary<Type, InspectTabBase> availableTabs, Type type)
  {
    if (type == null || availableTabs.TryGetValue(type, out var tab) == false)
    {
      pane.OpenTabType = null;
      currentOpenGroupTab = SquadKitGroupTabKind.None;
      return;
    }

    if (pane.OpenTabType != type)
      tab.OnOpen();

    pane.OpenTabType = type;
    currentOpenGroupTab = TabKind(type);
  }

  static Type VanillaTabTypeFor(SquadKitGroupTabKind kind)
  {
    if (kind == SquadKitGroupTabKind.Gears)
      return typeof(RimWorld.ITab_Pawn_Gear);
    if (kind == SquadKitGroupTabKind.Health)
      return typeof(RimWorld.ITab_Pawn_Health);
    return null;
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
