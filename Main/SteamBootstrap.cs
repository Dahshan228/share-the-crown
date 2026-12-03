using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Steamworks;
using UnityEngine;

namespace ThronefallMP;

// Crossplay Steamworks bootstrapper.
// - On PC Game Pass, SteamManager is stubbed out (Initialized => false) and com.rlabrecque.steamworks.net.dll is not
//   in Managed/, so we load Steamworks via the shipped plugin dependency and start SteamAPI under Spacewar (AppID 480).
// - On Steam, real SteamManager normally restarts/initializes under AppID 2239150, which cannot see or connect to
//   Spacewar (480) lobbies. When crossplay is enabled (default), we switch the process to AppID 480 before
//   SteamManager runs, guard RestartAppIfNecessary so Steam doesn't relaunch back to 2239150, and clean up any
//   temporary steam_appid.txt we created so unmodded Steam launches aren't affected.
public class SteamBootstrap : MonoBehaviour
{
    private const string SpacewarAppId = "480";

    private static bool _bootstrapInitialized;
    private static bool _restartPatched;

    public static bool IsRealSteamClientBuild { get; private set; }
    public static bool IsSpacewarActive { get; private set; } = true;
    public static bool Initialized => _bootstrapInitialized || SteamManager.Initialized;

    private static bool DetectRealSteamBuild()
    {
        return typeof(SteamManager).GetMethod(
            "Awake",
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) != null;
    }

    public static void Init(GameObject host, bool useSpacewarForCrossplay)
    {
        IsRealSteamClientBuild = DetectRealSteamBuild();
        IsSpacewarActive = useSpacewarForCrossplay || !IsRealSteamClientBuild;

        if (!useSpacewarForCrossplay && !IsRealSteamClientBuild)
        {
            Plugin.Log.LogWarning(
                "UseSpacewarForCrossplay=false is only supported on the Steam build; forcing Spacewar (480) on PC Game Pass.");
        }

        if (!IsSpacewarActive)
        {
            Plugin.Log.LogInfo("Crossplay disabled on Steam build; deferring Steam initialization to native SteamManager (AppID 2239150).");
            return;
        }

        PatchRestartAppIfNecessary();

        Environment.SetEnvironmentVariable("SteamAppId", SpacewarAppId);
        Environment.SetEnvironmentVariable("SteamGameId", SpacewarAppId);

        var cwd = Directory.GetCurrentDirectory();
        var appIdFile = Path.Combine(cwd, "steam_appid.txt");
        var createdTempFile = false;
        try
        {
            if (!File.Exists(appIdFile))
            {
                File.WriteAllText(appIdFile, SpacewarAppId);
                createdTempFile = true;
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Could not write temporary {appIdFile}: {e.Message}");
        }

        try
        {
            _bootstrapInitialized = SteamAPI.Init();
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"SteamAPI.Init threw: {e}");
            _bootstrapInitialized = false;
        }
        finally
        {
            // Never leave an auto-created steam_appid.txt behind in a Steam install directory;
            // unmodded vanilla launches would otherwise inherit AppID 480 instead of 2239150.
            if (createdTempFile)
            {
                try
                {
                    if (File.Exists(appIdFile))
                    {
                        File.Delete(appIdFile);
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogDebug($"Could not remove temporary {appIdFile}: {e.Message}");
                }
            }
        }

        if (!_bootstrapInitialized)
        {
            Plugin.Log.LogWarning("SteamAPI.Init() failed. Make sure the Steam desktop client is running and logged in; Multiplayer will be disabled.");
            return;
        }

        var platform = IsRealSteamClientBuild ? "Steam" : "Xbox/GamePass";
        Plugin.Log.LogInfo($"Steam started (app {SteamUtils.GetAppID()}, build={platform}, crossplay={IsSpacewarActive}) as {SteamFriends.GetPersonaName()}");
        host.AddComponent<SteamBootstrap>();
    }

    private static void PatchRestartAppIfNecessary()
    {
        if (_restartPatched)
        {
            return;
        }

        try
        {
            var target = AccessTools.Method(typeof(SteamAPI), nameof(SteamAPI.RestartAppIfNecessary));
            var prefix = AccessTools.Method(typeof(SteamBootstrap), nameof(SkipRestartPrefix));
            if (target != null && prefix != null)
            {
                var harmony = new Harmony($"{PluginInfo.PLUGIN_GUID}.steam_restart_guard");
                harmony.Patch(target, prefix: new HarmonyMethod(prefix));
                _restartPatched = true;
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Could not patch SteamAPI.RestartAppIfNecessary: {e.Message}");
        }
    }

    private static bool SkipRestartPrefix(ref bool __result)
    {
        if (!IsSpacewarActive)
        {
            return true;
        }

        __result = false;
        return false;
    }

    private void Update()
    {
        // On Steam builds native SteamManager pumps RunCallbacks once Awake runs; on Game Pass SteamManager stays false.
        if (_bootstrapInitialized && !SteamManager.Initialized)
        {
            SteamAPI.RunCallbacks();
        }
    }
}
