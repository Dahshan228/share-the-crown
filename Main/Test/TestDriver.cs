using System;
using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Steamworks;
using Thronefall.SaveServices;
using ThronefallMP.Components;
using ThronefallMP.Network;
using ThronefallMP.Network.Packets.Game;
using ThronefallMP.Patches;
using ThronefallMP.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThronefallMP.Test;

// Scripted two-instance session. Each instance runs the same scenario from its own side (host or client), drives the
// game through the same entry points the real UI uses, and writes PASS/FAIL lines to BepInEx\tfmp-test-results.log.
// Only added to the plugin when BepInEx\tfmp-test.cfg exists.
public partial class TestDriver : MonoBehaviour
{
    private const string Level = "Nordfels";
    private string _resultsPath;
    private int _fails;
    private int _passes;

    private static bool Host => LocalLink.IsHost;
    private static Network.Network Net => Plugin.Instance.Network;

    private void Awake()
    {
        _resultsPath = Path.Combine(Paths.BepInExRootPath, $"tfmp-test-results-{LocalLink.Name}.log");
        File.WriteAllText(_resultsPath, $"== {(Host ? "HOST" : "CLIENT")} {DateTime.Now:T} ==\n");
        Application.runInBackground = true;
        Screen.SetResolution(640, 360, FullScreenMode.Windowed);
    }

    private float _nextWindowCheck;

    private void LateUpdate()
    {
        AudioListener.volume = 0f;
        AudioListener.pause = true;

        // The game re-applies the player's saved (fullscreen) display setting after launch; keep test windows small.
        if (Time.realtimeSinceStartup >= _nextWindowCheck)
        {
            _nextWindowCheck = Time.realtimeSinceStartup + 1f;
            if (Screen.fullScreenMode != FullScreenMode.Windowed || Screen.width != 640)
            {
                Screen.SetResolution(640, 360, FullScreenMode.Windowed);
            }
        }
    }

    private IEnumerator Start()
    {
        yield return Run();
    }

    private void Log(string line)
    {
        File.AppendAllText(_resultsPath, $"{Time.realtimeSinceStartup,7:F1}  {line}\n");
        Plugin.Log.LogInfo($"[Test] {line}");
    }

    private void Check(string what, bool ok, string detail = "")
    {
        if (ok) { _passes++; } else { _fails++; }
        Log($"{(ok ? "PASS" : "FAIL")}  {what}{(detail.Length > 0 ? " — " + detail : "")}");
    }

    private IEnumerator Until(string what, Func<bool> condition, float timeout = 60f)
    {
        var elapsed = 0f;
        while (!condition())
        {
            elapsed += Time.unscaledDeltaTime;
            if (elapsed > timeout)
            {
                Check(what, false, $"timed out after {timeout:F0}s");
                yield break;
            }

            yield return null;
        }
    }

    private static IEnumerator Wait(float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    private static bool InMenu =>
        SceneManager.GetActiveScene().name == "_StartMenu" &&
        SceneTransitionManager.instance != null && !SceneTransitionManager.instance.SceneTransitionIsRunning &&
        UIFrameManager.instance != null;

    private static bool InOverworld =>
        SceneTransitionManagerPatch.InLevelSelect &&
        SceneTransitionManager.instance != null && !SceneTransitionManager.instance.SceneTransitionIsRunning &&
        UIFrameManager.instance != null;

    private static bool InMatch =>
        !SceneTransitionManagerPatch.InLevelSelect && SceneManager.GetActiveScene().name == Level &&
        SceneTransitionManager.instance != null && !SceneTransitionManager.instance.SceneTransitionIsRunning &&
        LocalGamestate.Instance != null && LocalGamestate.Instance.CurrentState != LocalGamestate.State.PreMatch;

    private static int PlayerCount => Plugin.Instance.PlayerManager.GetAllPlayers().Count();

    private static bool AllPawnsPresent =>
        PlayerCount == 2 && Plugin.Instance.PlayerManager.GetAllPlayers().All(p => p.Object != null);

    private static bool Has(Equipment equipment)
    {
        return PerkManager.instance.CurrentlyEquipped.Any(e => Equip.Convert(e.name) == equipment);
    }

    private static bool EndFrameUp()
    {
        var ui = UIFrameManager.instance;
        var frame = ui != null ? Traverse.Create(ui).Field<UIFrame>("endOfMatchFrame").Value : null;
        return frame != null && frame.gameObject.activeInHierarchy;
    }

    private static bool ReviveBannerUp()
    {
        return FindObjectsOfType<RevivePanel>().Any(r => r.revivePanel != null && r.revivePanel.activeInHierarchy);
    }

    private static Hp LocalHp => Plugin.Instance.PlayerManager.LocalPlayer?.Object?.GetComponent<Hp>();

    private IEnumerator Run()
    {
        Log($"role={(Host ? "host" : "client")} scenario={LocalLink.Scenario}");
        yield return Until("start menu reached", () => InMenu, 120f);
        yield return Wait(4f);

        if (LocalLink.Scenario == "fake")
        {
            yield return RunFake();
            yield break;
        }

        if (Host)
        {
            SaveSlot.Use(multiplayer: true);
            Plugin.CallbackOnLoad("_LevelSelect", false, () => Net.Host(Network.Network.LocalLobby, null));
            SceneTransitionManager.instance.TransitionFromNullToLevelSelect();
            yield return Until("host reached the overworld", () => InOverworld && Net.Online && Net.Server);
            yield return Until("client joined and both pawns exist", () => AllPawnsPresent, 120f);
        }
        else
        {
            var joined = false;
            var tries = 0;
            while (!joined && tries++ < 60)
            {
                joined = Net.LocalConnect(null);
                if (!joined)
                {
                    yield return Wait(2f);
                }
            }

            Check("client connected to host", joined);
            yield return Until("client reached the overworld", () => InOverworld && Net.Online && !Net.Server, 60f);
            yield return Until("both pawns exist", () => AllPawnsPresent, 60f);
        }

        Check("two players in the session", PlayerCount == 2, $"players={PlayerCount}");
        Check("saves are in the multiplayer slot", SaveSlot.Multiplayer);
        Check("crossplay Spacewar AppID 480 active",
            SteamBootstrap.IsSpacewarActive && SteamUtils.GetAppID().m_AppId == 480,
            $"app={SteamUtils.GetAppID()}");
        Check("crossplay lobby version matches",
            Plugin.VersionString == $"thronefall_mp_crossplay_{PluginInfo.PLUGIN_VERSION}",
            Plugin.VersionString);
        Check("MP save path isolation active",
            Path.GetFileName(SaveServicesLocator.Instance.GetFullSavePath("ThroneSave.sav")) == "MP_ThroneSave.sav");
        Check("SteamAPI.RestartAppIfNecessary guard keeps crossplay active",
            !SteamAPI.RestartAppIfNecessary((AppId_t)2239150));
        Check("no leftover steam_appid.txt in game directory",
            !File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "steam_appid.txt")));

        // Cycle 1: client opens and starts, client builds a linked multi-segment wall, host presses back.
        yield return Cycle(1, opener: false, backPresser: true, defeat: false,
            hostPerk: Equipment.HeavyArmor, clientPerk: Equipment.ArcherySkills, testLinkedWall: true);
        // Cycle 2: host opens and starts, client presses back to map after victory.
        yield return Cycle(2, opener: true, backPresser: false, defeat: false,
            hostPerk: Equipment.ArcherySkills, clientPerk: Equipment.HeavyArmor);
        // Cycle 3: defeat instead of victory, host opens, client presses back to map.
        yield return Cycle(3, opener: true, backPresser: false, defeat: true,
            hostPerk: Equipment.MeleeDamage, clientPerk: Equipment.RangedDamage);
        // Cycle 4: defeat on Night 2 when only the host has a dawn save; client triggers Retry Day.
        yield return Cycle(4, opener: true, backPresser: true, defeat: false,
            hostPerk: Equipment.HeavyArmor, clientPerk: Equipment.RangedDamage, retryDawn: true);

        Log($"DONE passes={_passes} fails={_fails}");
        yield return Wait(3f);
        Application.Quit();
    }

    // opener: true = host opens the loadout and starts the level; false = client does.
    private IEnumerator Cycle(int n, bool opener, bool backPresser, bool defeat, Equipment hostPerk, Equipment clientPerk,
        bool retryDawn = false, bool testLinkedWall = false)
    {
        var tag = $"[cycle {n}]";
        var iOpen = opener == Host;
        var myPerk = Host ? hostPerk : clientPerk;
        var theirPerk = Host ? clientPerk : hostPerk;
        var myWeapon = Host ? Equipment.LongBow : Equipment.LightSpear;
        var mutator = Equipment.Turtle;

        yield return Until($"{tag} overworld idle", () => InOverworld && !LoadoutFrames.PopupOpen && AllPawnsPresent, 90f);
        yield return Wait(3f);
        Check($"{tag} no end screen left in the overworld", !EndFrameUp());
        // The opener can already have opened the popup on this side (its own wait ended first): that frame is
        // expected, not stuck. Stuck frames after back-to-map are caught by the end-of-cycle check.
        Check($"{tag} no UI frame stuck open",
            UIFrameManager.instance.ActiveFrame == null || (!iOpen && LoadoutFrames.PopupOpen),
            UIFrameManager.instance.ActiveFrame != null ? UIFrameManager.instance.ActiveFrame.name : "");

        // --- open the loadout popup on one side, the other must follow ---
        if (iOpen)
        {
            var info = FindObjectsOfType<LevelInteractor>(true).First(i => i.levelInfo.sceneName == Level).levelInfo;
            LevelInteractor.lastActiveLevelInfo = info;
            UIFrameManager.TryOpenLevelSelect();
        }

        yield return Until($"{tag} loadout popup open", () => LoadoutFrames.PopupOpen, 30f);
        yield return Wait(1.5f);
        Check($"{tag} popup shows the right level",
            LevelInteractor.lastActiveLevelInfo != null && LevelInteractor.lastActiveLevelInfo.sceneName == Level);

        // --- everyone picks their own weapon and perk; only the host picks the mutator ---
        PerkManager.SetEquipped(Equip.Convert(myWeapon), true);
        PerkManager.SetEquipped(Equip.Convert(myPerk), true);
        if (Host)
        {
            PerkManager.SetEquipped(Equip.Convert(mutator), true);
        }

        yield return Until($"{tag} other player's perk received",
            () => LoadoutState.PerkPicks.Any(p => p.Key != Plugin.Instance.PlayerManager.LocalId && p.Value.Contains(theirPerk)), 25f);
        if (!Host)
        {
            yield return Until($"{tag} host's mutator mirrored into my loadout", () => Has(mutator), 25f);
            Check($"{tag} my own perk and weapon survived the mirror", Has(myPerk) && Has(myWeapon));
            Check($"{tag} client does not publish mutators",
                !LoadoutState.PerkPicks.TryGetValue(Plugin.Instance.PlayerManager.LocalId, out var mine) || !mine.Contains(mutator));
        }
        else
        {
            var clientId = Plugin.Instance.PlayerManager.GetAllPlayers().First(p => p.Id != Plugin.Instance.PlayerManager.LocalId).Id;
            Check($"{tag} host never receives a mutator from the client",
                !LoadoutState.PerkPicks.TryGetValue(clientId, out var theirs) || !theirs.Contains(mutator));
        }

        // --- start the level from the opener's side ---
        if (iOpen)
        {
            yield return Wait(3f);
            SceneTransitionManager.instance.TransitionFromLevelSelectToLevel(Level);
        }

        yield return Until($"{tag} match loaded", () => InMatch, 120f);
        yield return Until($"{tag} both pawns in the match", () => AllPawnsPresent, 60f);
        yield return Wait(3f);

        Check($"{tag} union loadout: host perk", Has(hostPerk));
        Check($"{tag} union loadout: client perk", Has(clientPerk));
        Check($"{tag} host mutator applied", Has(mutator));
        Check($"{tag} my weapon is mine", Plugin.Instance.PlayerManager.LocalPlayer.Weapon == myWeapon,
            Plugin.Instance.PlayerManager.LocalPlayer.Weapon.ToString());

        // --- the "you died" banner must not appear while alive ---
        var bannerSeen = false;
        var deadSeen = false;
        for (var t = 0f; t < 15f; t += Time.unscaledDeltaTime)
        {
            var hp = LocalHp;
            if (hp != null && hp.KnockedOut) { deadSeen = true; }
            if (ReviveBannerUp() && hp != null && !hp.KnockedOut) { bannerSeen = true; }
            yield return null;
        }

        Check($"{tag} pawn never knocked out at level start", !deadSeen);
        Check($"{tag} no 'you died' banner while alive", !bannerSeen);

        if (testLinkedWall)
        {
            yield return ClientLinkedWallCheck(tag);
        }

        if (retryDawn)
        {
            yield return Wait(2f);
            if (Host)
            {
                Traverse.Create(EnemySpawner.instance).Field<int>("wavenumber").Value = 1;
                MatchSaveLoadHandler.OverwriteCurrentSave = true;
                Traverse.Create(FindObjectOfType<LocalMatchSaveLoad>()).Method("Save").GetValue();
                yield return null;
                if (MatchSaveLoadHandler.CurrentSave != null)
                {
                    MatchSaveLoadHandler.CurrentSave.highestScoreThisRun = 7777;
                    MatchSaveLoadHandler.CurrentSave.ConvertObjectDataToStrings();
                }

                yield return Wait(2f);
                Net.Send(new ResignPacket());
                LocalGamestate.Instance.SetState(LocalGamestate.State.AfterMatchDefeat);
            }
            else
            {
                Traverse.Create(EnemySpawner.instance).Field<int>("wavenumber").Value = 1;
                Traverse.Create(typeof(MatchSaveLoadHandler)).Field("currentSave").SetValue(null);
            }

            yield return Until($"{tag} defeat screen for dawn retry", EndFrameUp, 25f);
            yield return Wait(2f);
            if (!Host)
            {
                Check($"{tag} client has no in-memory save before retry", MatchSaveLoadHandler.CurrentSave == null);
                FindObjectOfType<EndscreenRetryHelper>(true).RestartLastDay();
            }

            yield return Wait(4f);
            yield return Until($"{tag} dawn retry reloaded",
                () => InMatch && LocalGamestate.Instance.CurrentState == LocalGamestate.State.InMatch && AllPawnsPresent, 120f);
            yield return Wait(4f);
            Check($"{tag} defeat screen gone after dawn retry", !EndFrameUp());
            Check($"{tag} no UI frame stuck after dawn retry", UIFrameManager.instance.ActiveFrame == null,
                UIFrameManager.instance.ActiveFrame != null ? UIFrameManager.instance.ActiveFrame.name : "");
            Check($"{tag} OverwriteCurrentSave is false after dawn retry", !MatchSaveLoadHandler.OverwriteCurrentSave);
            Check($"{tag} resumed host in-memory dawn save",
                MatchSaveLoadHandler.CurrentSave != null && MatchSaveLoadHandler.CurrentSave.highestScoreThisRun == 7777);
            Check($"{tag} resumed wave from dawn save",
                EnemySpawner.instance != null && EnemySpawner.instance.Wavenumber == 1);
            Check($"{tag} weapon preserved across dawn retry",
                Plugin.Instance.PlayerManager.LocalPlayer.Weapon == myWeapon,
                Plugin.Instance.PlayerManager.LocalPlayer.Weapon.ToString());
            Check($"{tag} union loadout preserved across dawn retry",
                Has(hostPerk) && Has(clientPerk) && Has(mutator));
        }

        // --- end of match, host decides ---
        if (Host)
        {
            if (defeat)
            {
                Net.Send(new ResignPacket());
                LocalGamestate.Instance.SetState(LocalGamestate.State.AfterMatchDefeat);
            }
            else
            {
                Net.Send(new VictoryPacket(), true);
            }
        }

        yield return Until($"{tag} end screen shown", EndFrameUp, 25f);
        yield return Wait(4f);

        // --- back to the map: pressed on one side, both must land on the map with the screen gone ---
        if (backPresser == Host)
        {
            SceneTransitionManager.instance.TransitionFromEndScreenToLevelSelect();
        }

        yield return Until($"{tag} back on the map", () => InOverworld && AllPawnsPresent, 90f);
        yield return Wait(10f);
        Check($"{tag} end screen gone after back to map", !EndFrameUp());
        Check($"{tag} no UI frame stuck after back to map", UIFrameManager.instance.ActiveFrame == null,
            UIFrameManager.instance.ActiveFrame != null ? UIFrameManager.instance.ActiveFrame.name : "");
        Check($"{tag} still connected with both players", Net.Online && AllPawnsPresent);
    }

    private IEnumerator ClientLinkedWallCheck(string tag)
    {
        if (Host)
        {
            GlobalData.Balance = 100;
            yield return Wait(1.5f);
            var castle = FindObjectsOfType<BuildSlot>(true)
                .FirstOrDefault(s => s.ActivatorBuilding == null && s.CanBeUpgraded);
            for (var i = 0; i < 3 && castle != null && !FindObjectsOfType<BuildSlot>(true).Any(IsUpgradableLinkedWall); ++i)
            {
                if (castle.CanBeUpgraded)
                {
                    castle.TryToBuildOrUpgradeAndPay(
                        Plugin.Instance.PlayerManager.LocalPlayer.Object.GetComponent<PlayerInteraction>(), false);
                    yield return Wait(1f);
                }
            }
        }
        else
        {
            yield return Until($"{tag} client synced test gold", () => GlobalData.Balance >= 50, 15f);
        }

        BuildSlot wall = null;
        yield return Until($"{tag} linked wall unlocked on map", () =>
        {
            wall = FindObjectsOfType<BuildSlot>(true)
                .Where(IsUpgradableLinkedWall)
                .OrderBy(s =>
                {
                    var id = s.GetComponent<Identifier>();
                    return id != null ? id.Id : ushort.MaxValue;
                })
                .FirstOrDefault();
            return wall != null;
        }, 25f);

        if (wall == null)
        {
            yield break;
        }

        var children = wall.BuiltSlotsThatRelyOnThisBuilding
            .Where(c => c != null && c.ActivatorUpgradesThis && c.ActivatorBuilding == wall)
            .ToList();
        var activeChild = children.First(c => c.gameObject.activeInHierarchy);
        var cost = wall.NextUpgradeOrBuildCost;

        if (Host)
        {
            GlobalData.Balance = cost;
            yield return Wait(2f);
        }
        else
        {
            yield return Until($"{tag} client sees exact wall cost gold", () => GlobalData.Balance == cost, 15f);
            yield return Wait(1.5f);
            var interaction = Plugin.Instance.PlayerManager.LocalPlayer.Object.GetComponent<PlayerInteraction>();
            interaction.SpendCoins(cost);
            activeChild.TryToBuildOrUpgradeAndPay(interaction, false);
        }

        yield return Until($"{tag} linked wall built cleanly",
            () => wall.Level >= 1 && children.All(c => c.State == BuildSlot.BuildingState.Built && c.Level >= 1), 20f);
        yield return Wait(1.5f);

        Check($"{tag} linked wall activator built", wall.State == BuildSlot.BuildingState.Built && wall.Level == 1);
        Check($"{tag} all linked wall segments built and active",
            children.All(c => c.State == BuildSlot.BuildingState.Built && c.Level == 1 &&
                              c.gameObject.activeInHierarchy &&
                              (c.BuildingParent == null || c.BuildingParent.activeInHierarchy)),
            $"segments={children.Count}");
        Check($"{tag} linked wall deducted exact single cost", GlobalData.Balance == 0, $"balance={GlobalData.Balance}");
    }

    private static bool IsUpgradableLinkedWall(BuildSlot slot)
    {
        return slot != null &&
               slot.gameObject.activeInHierarchy &&
               slot.Level == 0 &&
               slot.CanBeUpgraded &&
               slot.BuiltSlotsThatRelyOnThisBuilding.Any(
                   c => c != null && c.gameObject.activeInHierarchy && c.ActivatorUpgradesThis && c.ActivatorBuilding == slot);
    }
}
