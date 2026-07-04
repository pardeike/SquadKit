using Verse;

namespace SquadKit;

public static class SquadKitTabLabelUtility
{
  public const string AreaTabLabelKey = "AreaLower";

  public static TaggedString TranslateInspectTabLabel(string key)
  {
    if (key == AreaTabLabelKey)
      return key.Translate().CapitalizeFirst();
    return key.Translate();
  }

  public static string LabelFor(InspectTabBase tab)
  {
    if (tab == null)
      return string.Empty;
    return TranslateInspectTabLabel(tab.labelKey).ToString();
  }
}
