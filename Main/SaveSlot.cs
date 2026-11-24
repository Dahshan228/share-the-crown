using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    // Drop-a-file reset: if the reset-mp-save.flag file exists in the BepInEx folder, copy every MP_ entry to a plain-file backup, delete
    // them from the cloud-save blob, and let the game's own VFS push write it out. The solo saves are never touched.
    // Runs only while on the solo slot, so the live in-memory multiplayer state is never half-reset.
    public static void ResetIfRequested()
    {
        var flag = Path.Combine(Paths.BepInExRootPath, "reset-mp-save.flag");
        if (Multiplayer || !File.Exists(flag) || !VFS.HasInitialData())
        {
            return;
        }

        var vfs = Traverse.Create(typeof(VFS));
        var files = vfs.Field<Dictionary<string, byte[]>>("sVFSData").Value;
        var mp = files.Where(f => f.Key.StartsWith(Prefix)).ToList();
        var dir = Path.Combine(Paths.BepInExRootPath, $"mp-save-backup-{System.DateTime.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(dir);
        foreach (var file in mp)
        {
            File.WriteAllBytes(Path.Combine(dir, string.Join("_", file.Key.Split(Path.GetInvalidFileNameChars()))), file.Value);
            files.Remove(file.Key);
        }

        vfs.Field<bool>("sbDirty").Value = true;
        File.Delete(flag);
        Plugin.Log.LogInfo($"Reset multiplayer save: removed {mp.Count} MP_ entries (backup in {dir}), solo saves untouched");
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

    // In someone else's game everything lives on the host: a joined player's progress and perk XP are a mirror of the
    // host's, never saved on their side. Per-level match saves still write so "retry day" keeps working.
    [HarmonyPatch]
    private static class JoinedPlayerKeepsNoProgress
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(XboxSaveServices), nameof(XboxSaveServices.WriteAllLines));
            yield return AccessTools.Method(typeof(XboxSaveServices), nameof(XboxSaveServices.WriteAllLinesSafe));
            yield return AccessTools.Method(typeof(XboxSaveServices), nameof(XboxSaveServices.WriteAllText));
        }

        private static bool Prefix(string path)
        {
            var network = Plugin.Instance?.Network;
            var joined = Multiplayer && network != null && network.Online && !network.Server;
            return !(joined && path != null && path.Contains("ThroneSave"));
        }
    }
}
