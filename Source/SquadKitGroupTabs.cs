using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SquadKit;

public sealed class SquadKitGroupTabDefinition
{
  public SquadKitGroupTabDefinition(SquadKitGroupTabKind kind, string name, Type tabType, Func<bool> isVisible)
  {
    Kind = kind;
    Name = name;
    TabType = tabType;
    IsVisible = isVisible;
    Tab = InspectTabManager.GetSharedInstance(tabType);
  }

  public SquadKitGroupTabKind Kind { get; }
  public string Name { get; }
  public Type TabType { get; }
  public Func<bool> IsVisible { get; }
  public InspectTabBase Tab { get; }
}

public static class SquadKitGroupTabs
{
  static readonly SquadKitGroupTabDefinition[] inspectPaneOrder =
  [
    // InspectPaneUtility lays inspect tabs from right to left.
    // Keep this reversed so the visible order is Gears, Areas, Health.
    new SquadKitGroupTabDefinition(SquadKitGroupTabKind.Health, "health", typeof(ITab_Pawn_GroupHealth), SquadKitSelection.ShouldShowHealthPolicyTab),
    new SquadKitGroupTabDefinition(SquadKitGroupTabKind.Areas, "areas", typeof(ITab_Pawn_GroupAreas), SquadKitSelection.ShouldShowAreaTab),
    new SquadKitGroupTabDefinition(SquadKitGroupTabKind.Gears, "gears", typeof(ITab_Pawn_GroupGears), SquadKitSelection.ShouldShowGearTab)
  ];

  public static IReadOnlyList<SquadKitGroupTabDefinition> InspectPaneOrder => inspectPaneOrder;

  public static IEnumerable<InspectTabBase> VisibleTabs()
  {
    return inspectPaneOrder.Where(definition => definition.IsVisible()).Select(definition => definition.Tab);
  }

  public static bool IsGroupTab(InspectTabBase tab)
  {
    return tab != null && DefinitionFor(tab.GetType()) != null;
  }

  public static bool IsGroupTabType(Type type)
  {
    return DefinitionFor(type) != null;
  }

  public static SquadKitGroupTabKind KindFor(Type type)
  {
    return DefinitionFor(type)?.Kind ?? SquadKitGroupTabKind.None;
  }

  public static Type TypeFor(SquadKitGroupTabKind kind)
  {
    return inspectPaneOrder.FirstOrDefault(definition => definition.Kind == kind)?.TabType;
  }

  public static string NameFor(SquadKitGroupTabKind kind)
  {
    return inspectPaneOrder.FirstOrDefault(definition => definition.Kind == kind)?.Name ?? "none";
  }

  public static SquadKitGroupTabDefinition DefinitionFor(string name)
  {
    return inspectPaneOrder.FirstOrDefault(definition => string.Equals(definition.Name, name, StringComparison.OrdinalIgnoreCase));
  }

  static SquadKitGroupTabDefinition DefinitionFor(Type type)
  {
    return inspectPaneOrder.FirstOrDefault(definition => definition.TabType == type);
  }
}
