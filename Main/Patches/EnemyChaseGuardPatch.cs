using HarmonyLib;

namespace ThronefallMP.Patches;

// While a level is torn down the mod destroys the player pawns first, and enemies that were chasing a pawn then threw a
// NullReferenceException every frame (hundreds of them) until the scene finished unloading. Stop chasing a target that
// no longer exists.
[HarmonyPatch(typeof(PathfindMovementEnemy), "Update")]
public static class EnemyChaseGuardPatch
{
    [HarmonyPrefix]
    private static void Prefix(PathfindMovementEnemy __instance)
    {
        var chasing = Traverse.Create(__instance).Field<bool>("currentlyChasingPlayer");
        if (chasing.Value && __instance.SeekToTargetObj == null)
        {
            chasing.Value = false;
        }
    }
}
