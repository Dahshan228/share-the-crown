using HarmonyLib;

namespace ThronefallMP.Patches;

// Mutators are the host's call. A joined player's clicks on a mutator button do nothing; the host's
// selection is mirrored into their grid instead (HandleLoadoutSelection). Perks and weapons stay theirs.
[HarmonyPatch(typeof(LoadoutUIHelper), nameof(LoadoutUIHelper.TrySelectEquippableForLoadout))]
public static class LoadoutMutatorLockPatch
{
    [HarmonyPrefix]
    private static bool Prefix(LoadoutUIHelper __instance)
    {
        var network = Plugin.Instance.Network;
        if (!network.Online || network.Server)
        {
            return true;
        }

        return !(__instance.frame != null && __instance.frame.LastApplied is TFUIEquippable { Data: EquippableMutation });
    }
}
