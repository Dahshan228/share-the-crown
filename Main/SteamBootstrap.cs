using System;
using System.IO;
using Steamworks;
using UnityEngine;

namespace ThronefallMP;

// The Game Pass build ships steam_api64.dll but never starts Steam (its SteamManager is a stub),
// so the mod starts it itself and pumps callbacks like Steamworks.NET's SteamManager would.
// ponytail: borrows Spacewar (480), Valve's public test app; every player must run this same build.
public class SteamBootstrap : MonoBehaviour
{
    private const string AppId = "480";
    public static bool Initialized { get; private set; }

    public static void Init(GameObject host)
    {
        Environment.SetEnvironmentVariable("SteamAppId", AppId);
        Environment.SetEnvironmentVariable("SteamGameId", AppId);
        var cwd = Directory.GetCurrentDirectory();
        try
        {
            var appIdFile = Path.Combine(cwd, "steam_appid.txt");
            if (!File.Exists(appIdFile))
            {
                File.WriteAllText(appIdFile, AppId);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Could not write steam_appid.txt in {cwd}: {e.Message}");
        }

        try
        {
            Initialized = SteamAPI.Init();
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"SteamAPI.Init threw: {e}");
        }

        if (!Initialized)
        {
            Plugin.Log.LogError("Steam failed to start. Is the Steam client running and logged in?");
            return;
        }

        Plugin.Log.LogInfo($"Steam started (app {SteamUtils.GetAppID()}) as {SteamFriends.GetPersonaName()}");
        host.AddComponent<SteamBootstrap>();
    }

    private void Update() => SteamAPI.RunCallbacks();

    private void OnApplicationQuit()
    {
        SteamAPI.Shutdown();
        Initialized = false;
    }
}
