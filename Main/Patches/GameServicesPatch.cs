using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Thronefall.GameServices;

namespace ThronefallMP.Patches;

// Prevent uploading multiplayer or Spacewar (AppID 480) highscores to leaderboards on both Steam and Xbox builds.
[HarmonyPatch]
public static class GameServicesPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        var seen = new HashSet<MethodBase>();
        foreach (var type in AccessTools.GetTypesFromAssembly(typeof(IGameServices).Assembly))
        {
            if (type == null || type.IsInterface || type.IsAbstract)
            {
                continue;
            }

            bool assignable;
            try
            {
                assignable = typeof(IGameServices).IsAssignableFrom(type);
            }
            catch
            {
                continue;
            }

            if (!assignable)
            {
                continue;
            }

            var upload = AccessTools.Method(type, nameof(IGameServices.UploadHighscore));
            if (upload != null && seen.Add(upload))
            {
                yield return upload;
            }
        }

        // Legacy Steam builds also exposed SteamManager.UploadHighscore directly.
        var legacyUpload = typeof(SteamManager).GetMethod(
            "UploadHighscore",
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (legacyUpload != null && seen.Add(legacyUpload))
        {
            yield return legacyUpload;
        }
    }

    private static bool Prefix()
    {
        if (SaveSlot.Multiplayer)
        {
            return false;
        }

        if (SteamBootstrap.IsRealSteamClientBuild && SteamBootstrap.IsSpacewarActive)
        {
            return false;
        }

        return true;
    }
}
