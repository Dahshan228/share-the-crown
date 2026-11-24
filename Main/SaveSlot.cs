using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Thronefall.SaveServices;

namespace ThronefallMP;

// Multiplayer keeps its own saves. Every game save (progress, perk XP, per-level "continue" runs, Eternal Trials)
// goes through ISaveServices.GetFullSavePath, so while in a lobby each file gets an "MP_" twin in the same Xbox
// cloud-save container. Settings and key bindings stay shared.
public static class SaveSlot
{
    private const string Prefix = "MP_";
    private static readonly HashSet<string> SharedFiles = new() { "ControlsConfig_v2.json" };
    private static readonly MethodInfo LoadGame = AccessTools.Method(typeof(SaveLoadManager), "LoadGame");

    public static bool Multiplayer { get; private set; }

    public static void Use(bool multiplayer)
    {
        if (multiplayer == Multiplayer)
        {
            return;
        }

        if (multiplayer)
        {
            BackupOnce();
        }

        Multiplayer = multiplayer;
        var saves = SaveLoadManager.instance;
        if (saves == null || LevelProgressManager.instance == null)
        {
            return;
        }

        // LoadGame alone keeps stale values when a file doesn't exist yet (a fresh MP slot), so clear progress first.
        // Cosmetics, tips and tutorial flags are left as they are, so a new MP slot keeps your look.
        LevelProgressManager.instance.SceneNameToLevelData.Clear();
        PerkManager.ClearAllEquipped();
        PerkManager.ResetAllProgress();
        LoadGame.Invoke(saves, new object[] { false });
        Plugin.Log.LogInfo($"Using {(multiplayer ? "multiplayer" : "single player")} saves");
    }

    // One-time plain-file copy of the existing saves before the first multiplayer session ever touches them.
    private static void BackupOnce()
    {
        var dir = Path.Combine(Paths.BepInExRootPath, "save-backup");
        if (Directory.Exists(dir))
        {
            return;
        }

        try
        {
            var files = Traverse.Create(typeof(VFS)).Field<Dictionary<string, byte[]>>("sVFSData").Value;
            Directory.CreateDirectory(dir);
            foreach (var file in files)
            {
                var name = string.Join("_", file.Key.Split(Path.GetInvalidFileNameChars()));
                File.WriteAllBytes(Path.Combine(dir, name), file.Value);
            }

            Plugin.Log.LogInfo($"Backed up {files.Count} save files to {dir}");
        }
        catch (System.Exception e)
        {
            Plugin.Log.LogWarning($"Save backup failed: {e.Message}");
        }
    }

    [HarmonyPatch(typeof(XboxSaveServices), nameof(XboxSaveServices.GetFullSavePath))]
    private static class SeparatePaths
    {
        private static void Postfix(string filename, ref string __result)
        {
            if (Multiplayer && !SharedFiles.Contains(filename))
            {
                __result = Prefix + __result;
            }
        }
    }
}
