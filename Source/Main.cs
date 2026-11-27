using Brrainz;
using HarmonyLib;
using Verse;

namespace SquadKit;

[StaticConstructorOnStartup]
public static class SquadKitLoader
{
  public static Harmony Harmony;

  static SquadKitLoader()
  {
    Harmony = new Harmony("net.pardeike.rimworld.mods.squadkit");
    Harmony.PatchAll(typeof(SquadKitLoader).Assembly);

    CrossPromotion.Install(76561197973010050);
    Log.Message("[SquadKit] Loaded.");
  }
}

public class SquadKitMod : Mod
{
  public SquadKitMod(ModContentPack content) : base(content)
  {
  }
}
