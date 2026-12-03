using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Thronefall.SaveServices;

namespace ThronefallMP;

// Multiplayer keeps its own saves. Every game save (progress, perk XP, per-level "continue" runs, Eternal Trials)
// goes through ISaveServices.GetFullSavePath, so while in a lobby each file gets an "MP_" twin — either in the
// Xbox VFS cloud-save container or in the Steam/local save folder. Settings and key bindings stay shared.
public static class SaveSlot
{
    private const string Prefix = "MP_";
    private static readonly HashSet<string> SharedFiles = new() { "ControlsConfig_v2.json" };
    private static readonly MethodInfo LoadGame = AccessTools.Method(typeof(SaveLoadManager), "LoadGame");
    private static readonly Type VfsType = AccessTools.TypeByName("Thronefall.SaveServices.VFS");
    private static readonly MethodInfo VfsHasInitialData = VfsType != null ? AccessTools.Method(VfsType, "HasInitialData") : null;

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

    private static bool TryGetVfsFiles(out Traverse vfs, out Dictionary<string, byte[]> files)
    {
        vfs = null;
        files = null;
        if (VfsType == null || VfsHasInitialData == null)
        {
            return false;
        }

        var services = SaveServicesLocator.Instance;
        if (services == null || services.GetType().Name != "XboxSaveServices")
        {
            return false;
        }

        if (!(bool)VfsHasInitialData.Invoke(null, null))
        {
            return false;
        }

        vfs = Traverse.Create(VfsType);
        files = vfs.Field<Dictionary<string, byte[]>>("sVFSData").Value;
        return files != null;
    }

    private static string TryGetFileSaveDirectory()
    {
        var services = SaveServicesLocator.Instance;
        if (services == null || !services.Initialized || services.GetType().Name == "XboxSaveServices")
        {
            return null;
        }

        var full = services.GetFullSavePath("ThroneSave.sav");
        return string.IsNullOrEmpty(full) ? null : Path.GetDirectoryName(full);
    }

    // Drop-a-file reset: if the reset-mp-save.flag file exists in the BepInEx folder, copy every MP_ entry to a
    // plain-file backup, delete them from VFS or disk, and leave solo saves untouched.
    // Runs only while on the solo slot, so the live in-memory multiplayer state is never half-reset.
    public static void ResetIfRequested()
    {
        var flag = Path.Combine(Paths.BepInExRootPath, "reset-mp-save.flag");
        if (Multiplayer || !File.Exists(flag))
        {
            return;
        }

        if (TryGetVfsFiles(out var vfs, out var vfsFiles))
        {
            var mpKeys = vfsFiles.Keys.Where(k => k.StartsWith(Prefix, StringComparison.Ordinal)).ToList();
            if (mpKeys.Count > 0)
            {
                var backup = Path.Combine(Paths.BepInExRootPath, $"mp-save-backup-{DateTime.Now:yyyyMMdd-HHmmss}");
                Directory.CreateDirectory(backup);
                foreach (var key in mpKeys)
                {
                    File.WriteAllBytes(Path.Combine(backup, key), vfsFiles[key]);
                    vfsFiles.Remove(key);
                }

                vfs.Field<bool>("sbDirty").Value = true;
            }

            File.Delete(flag);
            Plugin.Log.LogInfo($"Reset multiplayer save slot ({mpKeys.Count} files removed from Xbox VFS).");
            return;
        }

        var saveDir = TryGetFileSaveDirectory();
        if (string.IsNullOrEmpty(saveDir) || !Directory.Exists(saveDir))
        {
            return;
        }

        var diskMpFiles = Directory.GetFiles(saveDir, $"{Prefix}*");
        if (diskMpFiles.Length > 0)
        {
            var backup = Path.Combine(Paths.BepInExRootPath, $"mp-save-backup-{DateTime.Now:yyyyMMdd-HHmmss}");
            Directory.CreateDirectory(backup);
            foreach (var path in diskMpFiles)
            {
                File.Copy(path, Path.Combine(backup, Path.GetFileName(path)), overwrite: true);
                File.Delete(path);
            }
        }

        File.Delete(flag);
        Plugin.Log.LogInfo($"Reset multiplayer save slot ({diskMpFiles.Length} files removed from {saveDir}).");
    }

    private static void BackupOnce()
    {
        var dir = Path.Combine(Paths.BepInExRootPath, "save-backup");
        if (Directory.Exists(dir))
        {
            return;
        }

        if (TryGetVfsFiles(out _, out var files))
        {
            Directory.CreateDirectory(dir);
            foreach (var pair in files)
            {
                if (pair.Key.StartsWith(Prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                File.WriteAllBytes(Path.Combine(dir, Path.GetFileName(pair.Key)), pair.Value);
            }

            Plugin.Log.LogInfo($"Backed up {files.Count} VFS files to {dir}");
            return;
        }

        var saveDir = TryGetFileSaveDirectory();
        if (string.IsNullOrEmpty(saveDir) || !Directory.Exists(saveDir))
        {
            return;
        }

        Directory.CreateDirectory(dir);
        var copied = 0;
        foreach (var path in Directory.GetFiles(saveDir))
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith(Prefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (!name.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) &&
                !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            File.Copy(path, Path.Combine(dir, name), overwrite: true);
            copied++;
        }

        Plugin.Log.LogInfo($"Backed up {copied} save files to {dir}");
    }

    private static IEnumerable<Type> SaveServiceImplementations()
    {
        foreach (var type in AccessTools.GetTypesFromAssembly(typeof(ISaveServices).Assembly))
        {
            if (type == null || type.IsInterface || type.IsAbstract)
            {
                continue;
            }

            bool assignable;
            try
            {
                assignable = typeof(ISaveServices).IsAssignableFrom(type);
            }
            catch
            {
                continue;
            }

            if (assignable)
            {
                yield return type;
            }
        }
    }

    // Redirect all concrete ISaveServices implementations (XboxSaveServices and Steam's file save service)
    // to MP_-prefixed save files while preserving any directory prefix returned on Steam.
    [HarmonyPatch]
    private static class SeparatePaths
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var seen = new HashSet<MethodBase>();
            foreach (var type in SaveServiceImplementations())
            {
                var method = AccessTools.Method(type, nameof(ISaveServices.GetFullSavePath), new[] { typeof(string) });
                if (method != null && seen.Add(method))
                {
                    yield return method;
                }
            }
        }

        private static void Postfix(string __0, ref string __result)
        {
            if (!Multiplayer || SharedFiles.Contains(__0) || string.IsNullOrEmpty(__result))
            {
                return;
            }

            var dir = Path.GetDirectoryName(__result);
            var name = Path.GetFileName(__result);
            if (string.IsNullOrEmpty(name) || name.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return;
            }

            __result = string.IsNullOrEmpty(dir) ? Prefix + name : Path.Combine(dir, Prefix + name);
        }
    }

    // Clients borrow the host's progress and unlocks while joined, so never write ThroneSave from a client.
    [HarmonyPatch]
    private static class JoinedPlayerKeepsNoProgress
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var seen = new HashSet<MethodBase>();
            foreach (var type in SaveServiceImplementations())
            {
                foreach (var name in new[]
                         {
                             nameof(ISaveServices.WriteAllLines),
                             nameof(ISaveServices.WriteAllLinesSafe),
                             nameof(ISaveServices.WriteAllText),
                         })
                {
                    var method = AccessTools.Method(type, name);
                    if (method != null && seen.Add(method))
                    {
                        yield return method;
                    }
                }
            }
        }

        private static bool Prefix(string __0)
        {
            if (Plugin.Instance == null || Plugin.Instance.Network.Authority)
            {
                return true;
            }

            var file = string.IsNullOrEmpty(__0) ? string.Empty : Path.GetFileName(__0);
            return !file.Contains("ThroneSave");
        }
    }
}
