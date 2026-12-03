using HarmonyLib;

namespace ThronefallMP.Patches;

// A client who joined mid-night (or after dawn saved on the host) has CurrentSave == null when
// Defeat appears on Night 2+. Guard RestartLastDay against that NRE; the host sends its own
// in-memory CurrentSave right before RestartLevelPacket so the client still resumes dawn cleanly.
[HarmonyPatch(typeof(EndscreenRetryHelper), nameof(EndscreenRetryHelper.RestartLastDay))]
public static class EndscreenRetryHelperPatch
{
    [HarmonyPrefix]
    private static bool Prefix()
    {
        if (!Plugin.Instance.Network.Online)
        {
            return true;
        }

        if (EnemySpawner.instance != null && EnemySpawner.instance.Wavenumber > 0)
        {
            MatchSaveLoadHandler.OverwriteCurrentSave = false;
            MatchSaveLoadHandler.CurrentSave?.ApplyLoadout();
        }

        SceneTransitionManager.instance.RestartCurrentLevel();
        return false;
    }
}
