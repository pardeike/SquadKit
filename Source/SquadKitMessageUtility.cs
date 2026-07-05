using RimWorld;
using Verse;

namespace SquadKit;

public static class SquadKitMessageUtility
{
  public static void ShowPartialActionResult(string actionText, int appliedCount)
  {
    var selectedCount = SquadKitSelection.SelectedObjectCount;
    if (selectedCount <= 0 || appliedCount >= selectedCount)
      return;

    Messages.Message(actionText + " " + appliedCount + " of " + selectedCount + " selected.", MessageTypeDefOf.NeutralEvent, historical: false);
  }
}
