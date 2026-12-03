using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Steamworks;
using ThronefallMP.Components;
using ThronefallMP.Network.Packets;
using ThronefallMP.Network.Packets.Administration;
using ThronefallMP.Network.Packets.Game;
using ThronefallMP.Network.Packets.PlayerCommand;
using ThronefallMP.Network.Sync;
using ThronefallMP.Patches;
using ThronefallMP.UI;
using ThronefallMP.Utils;
using UnityEngine;

namespace ThronefallMP.Network;

public enum PacketId
{
    // These 3 will always have the same packetid between versions.
    Approval,
    Disconnect,
    PeerSync,
    
    SyncPing,
    SyncPong,
    SyncPingInfo,
    SyncLevelData,
    SyncResource,
    SyncPlayer,
    SyncPlayerInput,
    SyncAllyPathfinder,
    SyncEnemyPathfinder,
    SyncPosition,
    SyncHp,
    
    Combined,
    DayNight,
    EnemySpawn,
    DamageFeedback,
    RequestLevel,
    RestartLevel,
    Resign,
    TeleportPlayer,
    WeaponRequest,
    WeaponResponse,
    
    BuildOrUpgrade,
    CancelBuild,
    CommandAdd,
    CommandHoldPosition,
    CommandPlace,
    ConfirmBuild,
    ManualAttack,
    Victory,
    LockTarget,
    BossSpawn,
    LoadoutOpen,
    LoadoutSelection,
    LoadoutWeapon,
    LoadoutClose,
    LoadoutStateRequest,
    HostUnlocks,
    HostProgress,
    HostMatchSave,
}

public static class PacketHandler
{
    public static bool AwaitingConnectionApproval;
    
    private static readonly Dictionary<PacketId, Action<SteamNetworkingIdentity, BasePacket>> Handlers = new()
    {
        { ApprovalPacket.PacketID, HandleApproval },
        { DisconnectPacket.PacketID, HandleDisconnect },
        { PeerListPacket.PacketID, HandlePeerList },
        
        { BossSpawnPacket.PacketID, HandleBossSpawn },
        { LoadoutOpenPacket.PacketID, HandleLoadoutOpen },
        { LoadoutSelectionPacket.PacketID, HandleLoadoutSelection },
        { LoadoutWeaponPacket.PacketID, HandleLoadoutWeapon },
        { LoadoutClosePacket.PacketID, HandleLoadoutClose },
        { LoadoutStateRequestPacket.PacketID, HandleLoadoutStateRequest },
        { HostProgressPacket.PacketID, HandleHostProgress },
        { HostMatchSavePacket.PacketID, HandleHostMatchSave },
        { HostUnlocksPacket.PacketID, HandleHostUnlocks },
        { DamageFeedbackPacket.PacketID, HandleDamageFeedback },
        { DayNightPacket.PacketID, HandleDayNight },
        { EnemySpawnPacket.PacketID, HandleEnemySpawn },
        { LockTargetPacket.PacketID, HandleLockTarget },
        { TeleportPlayerPacket.PacketID, HandlePlayerTeleport },
        { ResignPacket.PacketID, HandleResign },
        { VictoryPacket.PacketID, HandleVictory },

        { BuildOrUpgradePacket.PacketID, HandleBuildOrUpgrade },
        { CancelBuildPacket.PacketID, HandleCancelBuild },
        { CommandAddPacket.PacketID, HandleCommandAdd },
        { CommandPlacePacket.PacketID, HandleCommandPlace },
        { CommandHoldPositionPacket.PacketID, HandleCommandHoldPosition },
        { ConfirmBuildPacket.PacketID, HandleConfirmBuild },
        { ManualAttackPacket.PacketID, HandleManualAttack },
    };

    public static void HandlePacket(SteamNetworkingIdentity sender, BasePacket packet)
    {
        if (SyncManager.HandlePacket(sender, packet))
        {
            Plugin.Log.LogDebugFiltered("PacketHandler", $"Packet {packet.TypeID} handled by sync");
            return;
        }
        
        var found = Handlers.TryGetValue(packet.TypeID, out var handler);
        if (found)
        {
            Plugin.Log.LogDebugFiltered("PacketHandler", $"Handling {packet.TypeID} packet");
            handler(sender, packet);
        }
        else
        {
            Plugin.Log.LogWarningFiltered("PacketHandler", $"No handler for packet {packet.TypeID}.");
        }
    }

    private static void HandlePeerList(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (PeerListPacket)ipacket;

        if (AwaitingConnectionApproval)
        {
            // Currently we only allow joining a lobby if we are in level select.
            SaveSlot.Use(multiplayer: true);
            SceneTransitionManager.instance.TransitionFromNullToLevelSelect();
            UIManager.LobbyListPanel.CloseConnectingDialog();
            UIManager.CloseAllPanels();
            AwaitingConnectionApproval = false;
        }
        
        Plugin.Log.LogInfoFiltered("PacketHandler", "Received player list");
        var steamId = Network.SteamId;
        Plugin.Instance.PlayerManager.LocalId = 0;
        foreach (var data in packet.Players)
        {
            if (data.SteamId == steamId)
            {
                Plugin.Instance.PlayerManager.LocalId = data.Id;
            }
            
            var player = Plugin.Instance.PlayerManager.CreateOrGet(data.SteamId, data.Id);
            player.SpawnID = data.SpawnId;
            if (player.Object == null && !Plugin.Instance.PlayerManager.InstantiatePlayer(player, data.Position))
            {
                continue;
            }
            
            player.Controller.enabled = false;
            player.Object.transform.position = data.Position;
            player.Controller.enabled = true;
        }
    }

    private static void HandleDayNight(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (DayNightPacket)ipacket;
        if (packet.Timestate == DayNightCycle.Instance.CurrentTimestate)
        {
            return;
        }
        
        if (Plugin.Instance.Network.Server && sender.GetSteamID() != Network.SteamId)
        {
            Plugin.Instance.Network.Send(packet);
        }
        
        if (packet.Timestate == DayNightCycle.Timestate.Night)
        {
            NightCallPatch.TriggerNightFall();
        }
        else
        {
            if (TagManager.instance != null && EnemySpawner.instance != null)
            {
                EnemySpawner.instance.StopSpawnAfterWaveAndReset();
                foreach (var enemy in Identifier.GetGameObjects(IdentifierType.Enemy))
                {
                    // A boss/minion that already died can linger in the Enemy identifier list as a
                    // destroyed (Unity fake-null) GameObject, or an enemy may have no Hp. Calling
                    // GetComponent on a destroyed object — or TakeDamage on a null Hp — throws, and
                    // that NRE escapes the whole handler so the day-transition coroutine below never
                    // starts: the host then re-sends DayNightPacket.Day every frame (observed after
                    // defeating a boss). Skip the dead/invalid entries.
                    if (enemy == null)
                    {
                        continue;
                    }

                    var hp = enemy.GetComponent<Hp>();
                    if (hp == null)
                    {
                        continue;
                    }

                    HpPatch.AllowHealthChangeOnClient = true;
                    hp.TakeDamage(9999, null, true);
                    HpPatch.AllowHealthChangeOnClient = false;
                }
            }
            
            Traverse.Create(DayNightCycle.Instance).Field<float>("currentNightLength").Value = packet.NightLength;
            var switchToDayCoroutine = Traverse.Create(DayNightCycle.Instance).Method("SwitchToDayCoroutine");
            DayNightCycle.Instance.StartCoroutine(switchToDayCoroutine.GetValue<IEnumerator>());
        }
    }

    private static void HandleEnemySpawn(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (EnemySpawnPacket)ipacket;
        EnemySpawnerPatch.SpawnEnemy(packet.Wave, packet.Spawn, packet.Position, packet.Id, packet.Coins, packet.Elite);
    }

    private static void HandleBossSpawn(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (BossSpawnPacket)ipacket;
        var spawn = BossSpawnRegistry.Resolve(packet.SpawnRef);
        if (spawn == null)
        {
            Plugin.Log.LogWarningFiltered("PacketHandler", $"No boss spawn registered for ref {packet.SpawnRef}");
            return;
        }

        // Spawns the minion with its authoritative Identifier id and advances the Spawn's
        // spawnedUnits/finished bookkeeping so the boss' wave loop terminates on this peer too.
        EnemySpawnerPatch.SpawnEnemy(spawn, packet.DifficultyMulti, packet.Position, packet.Id, packet.Coins, packet.Elite);
    }

    private static void HandleLoadoutOpen(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (LoadoutOpenPacket)ipacket;
        if (!SceneTransitionManagerPatch.InLevelSelect || UIFrameManager.instance == null)
        {
            return;
        }

        if (Plugin.Instance.Network.Server)
        {
            // The sender opened this level with its own save loaded; correct it with the host's.
            SendHostMatchSave(packet.Scene, sender);
        }

        // Find the interactors by scanning the scene rather than via LevelSelectManager.instance.
        // On a client that joined through the mod's networked transition that singleton is NULL (its
        // Awake never ran), which silently broke remote auto-open for the whole life of the feature —
        // the old `LevelSelectManager.instance == null` guard bailed on the first line of every
        // received open. The interactors themselves are present and functional (manual open works),
        // so FindObjectsOfType resolves them on both host and client.
        var interactors = UnityEngine.Object.FindObjectsOfType<LevelInteractor>(true);
        Plugin.Log.LogInfo($"[LoadoutDiag] open rx scene={packet.Scene} interactors={interactors.Length}");
        foreach (var interactor in interactors)
        {
            if (interactor == null || interactor.levelInfo == null ||
                interactor.levelInfo.sceneName != packet.Scene)
            {
                continue;
            }

            if (!interactor.CanBePlayed)
            {
                // Vanilla InteractionBegin refuses locked levels; progress can differ per machine.
                Plugin.Log.LogInfo($"LoadoutOpen for locked level '{packet.Scene}', ignoring");
                return;
            }

            var ui = UIFrameManager.instance;
            if (LoadoutFrames.IsPopupFrame(ui.ActiveFrame))
            {
                if (LevelInteractor.lastActiveLevelInfo == interactor.levelInfo)
                {
                    // Already open on the same level (simultaneous open). No UI edge will occur, so the
                    // pending flags must NOT be set — they would leak and misclassify the next genuine
                    // local open as remote.
                    return;
                }

                // Open on a DIFFERENT level (possible with mixed progression, not just a race):
                // rebuild for the arbitrated level. Close the whole family so the reopen genuinely
                // re-shows the level-select frame (CloseActiveFrame alone pops grid->level-select and
                // ForceOpenLevelSelect would early-return, leaving the old level's title/buttons).
                // The close+reopen completes inside this call — no UI edge — so set only
                // SuppressNextDiff (the reopen's OnShow can mutate the selection).
                LevelInteractor.lastActiveLevelInfo = interactor.levelInfo;
                LoadoutState.SuppressNextDiff = true;
                LoadoutFrames.CloseAllPopupFrames();
                UIFrameManager.ForceOpenLevelSelect();
                OpenRemoteLoadoutGrid();
                if (Plugin.Instance.Network.Server)
                {
                    // The relay excludes the original sender, so when two machines opened different
                    // levels their Open packets cross and they end up swapped. A fresh host-origin
                    // packet reaches everyone (same-level receivers no-op), converging on the host's
                    // adopted level.
                    Plugin.Instance.Network.Send(new LoadoutOpenPacket { Scene = packet.Scene });
                }
                return;
            }

            // Replicate vanilla LevelInteractor.InteractionBegin for this level.
            LoadoutState.RemoteOpenPending = true;
            LevelInteractor.lastActiveLevelInfo = interactor.levelInfo;
            UIFrameManager.ForceOpenLevelSelect();
            if (!LoadoutFrames.PopupOpen)
            {
                // The frame didn't actually open (unexpected active frame) — don't leak the flag.
                LoadoutState.RemoteOpenPending = false;
                return;
            }

            OpenRemoteLoadoutGrid();
            return;
        }

        Plugin.Log.LogInfo($"LoadoutOpen for unknown level '{packet.Scene}', ignoring");
    }

    private static void OpenRemoteLoadoutGrid()
    {
        var grid = LoadoutFrames.GridFrame;
        if (grid == null || UIFrameManager.instance.ActiveFrame == grid)
        {
            return;
        }

        // LoadoutUIHelper.OnShow() rebuilds the grid and can mutate CurrentlyEquipped
        // (auto-equip first weapon, etc.). Do not broadcast that rebuild as a local edit.
        LoadoutState.SuppressNextDiff = true;
        UIFrameManager.instance.ChangeActiveFrame(grid);
    }

    private static void HandleLoadoutSelection(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (LoadoutSelectionPacket)ipacket;
        if (PerkManager.instance == null || !SceneTransitionManagerPatch.InLevelSelect || !LoadoutFrames.PopupOpen)
        {
            // Never rewrite the live perk set mid-level (a toggle relayed during the level-start race
            // would otherwise strip and re-add perks during gameplay). Likewise a machine whose popup
            // isn't open (it ignored the Open: locked level / different scene) must not have its
            // session-persistent loadout silently rewritten by remote toggles.
            return;
        }

        var picks = new List<Equipment>();
        foreach (var item in packet.Selection)
        {
            // Convert == null: unknown value from the wire — equipping it would throw deeper in.
            if (item != Equipment.Invalid && !Equip.Weapons.Contains(item) && Equip.Convert(item) != null)
            {
                picks.Add(item);
            }
        }

        var players = Plugin.Instance.PlayerManager;
        if (packet.PlayerId == players.LocalId)
        {
            return;
        }

        var network = Plugin.Instance.Network;
        var from = players.GetAllPlayers().FirstOrDefault(p => p.Id == packet.PlayerId);
        var fromHost = from != null && network.IsServer(from.SteamID);
        if (!fromHost)
        {
            // Mutators are the host's call: never let another player's picks smuggle one into the run.
            picks.RemoveAll(Equip.IsMutator);
        }

        // Perks are per-player: remember them so the host can equip everyone's at level start.
        LoadoutState.PerkPicks[packet.PlayerId] = picks;

        // Only the host's mutators are applied to the local loadout; a client's own perks stay untouched.
        if (network.Server || !fromHost)
        {
            return;
        }

        var equipped = PerkManager.instance.CurrentlyEquipped;
        for (var i = equipped.Count - 1; i >= 0; --i)
        {
            if (Equip.IsMutator(Equip.Convert(equipped[i].name)))
            {
                equipped.RemoveAt(i);
            }
        }

        foreach (var item in picks)
        {
            if (Equip.IsMutator(item))
            {
                Equip.EquipEquipment(item);
            }
        }

        // The grid caches per-button state (TFUIEquippable.selectedForLoadout is only written on user
        // input, not derived per frame), so a remotely-applied mutator set must force a rebuild or the
        // visuals go stale. OnShow destroys and rebuilds; it can itself clamp the local perks, and the
        // watcher then broadcasts that correction like any local edit.
        var active = UIFrameManager.instance != null ? UIFrameManager.instance.ActiveFrame : null;
        var helper = LoadoutFrames.HelperFor(active);
        if (helper != null)
        {
            helper.OnShow();
            // OnShow destroys and recreates the grid's buttons; re-register them with the frame's input
            // system or every click on the rebuilt grid is dead.
            active.RefetchManagedElements();
        }
    }

    // The non-weapon part of CurrentlyEquipped, sorted (mirrors the LoadoutWatcher's Capture filter).
    private static List<Equipment> CaptureNonWeaponSelection()
    {
        var selection = new List<Equipment>();
        foreach (var item in PerkManager.instance.CurrentlyEquipped)
        {
            var equipment = Equip.Convert(item.name);
            if (equipment != Equipment.Invalid && !Equip.Weapons.Contains(equipment))
            {
                selection.Add(equipment);
            }
        }

        selection.Sort();
        return selection;
    }

    private static void HandleLoadoutWeapon(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (LoadoutWeaponPacket)ipacket;
        if (packet.PlayerId == Plugin.Instance.PlayerManager.LocalId)
        {
            // Defensive: the relay excludes the sender, so this only fires via handleLocal sends or a
            // spoofed PlayerId — the local pick is already authoritative in WeaponPicks.
            return;
        }

        LoadoutState.WeaponPicks[packet.PlayerId] = packet.Weapon;
    }

    private static void HandleLoadoutStateRequest(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        if (!Plugin.Instance.Network.Server || !LoadoutFrames.PopupOpen ||
            LevelInteractor.lastActiveLevelInfo == null)
        {
            return;
        }

        // A peer that finished joining (or returned to the overworld) while the popup is open missed
        // the original broadcasts — replay the full popup state to just that peer.
        Plugin.Log.LogInfo("[LoadoutDiag] replaying loadout state to a late peer");
        var network = Plugin.Instance.Network;
        SendHostMatchSave(LevelInteractor.lastActiveLevelInfo.sceneName, sender);
        network.SendSingle(new LoadoutOpenPacket { Scene = LevelInteractor.lastActiveLevelInfo.sceneName }, sender);
        network.SendSingle(BuildHostUnlocksPacket(), sender);
        var localId = Plugin.Instance.PlayerManager.LocalId;
        network.SendSingle(new LoadoutSelectionPacket { PlayerId = localId, Selection = CaptureNonWeaponSelection() }, sender);
        foreach (var perks in LoadoutState.PerkPicks)
        {
            if (perks.Key != localId)
            {
                network.SendSingle(new LoadoutSelectionPacket { PlayerId = perks.Key, Selection = perks.Value }, sender);
            }
        }
        foreach (var pick in LoadoutState.WeaponPicks)
        {
            network.SendSingle(new LoadoutWeaponPacket { PlayerId = pick.Key, Weapon = pick.Value }, sender);
        }
    }

    internal static HostUnlocksPacket BuildHostUnlocksPacket()
    {
        var packet = new HostUnlocksPacket();
        if (PerkManager.instance == null)
        {
            return packet;
        }

        foreach (var equippable in PerkManager.instance.allEquippables)
        {
            if (!equippable.IsUnlocked)
            {
                continue;
            }

            var equipment = Equip.Convert(equippable.name);
            if (equipment != Equipment.Invalid)
            {
                packet.Unlocks.Add(equipment);
            }
        }

        return packet;
    }

    private static void HandleHostUnlocks(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        if (!Plugin.Instance.Network.IsServer(sender.GetSteamID()))
        {
            return;
        }

        var packet = (HostUnlocksPacket)ipacket;
        HostUnlocks.Session.Clear();
        foreach (var equipment in packet.Unlocks)
        {
            if (equipment != Equipment.Invalid)
            {
                HostUnlocks.Session.Add(equipment);
            }
        }

        if (LoadoutFrames.PopupOpen && UIFrameManager.instance != null)
        {
            LoadoutFrames.HelperFor(UIFrameManager.instance.ActiveFrame)?.OnShow();
        }
    }

    private static void HandleLoadoutClose(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        if (!SceneTransitionManagerPatch.InLevelSelect || UIFrameManager.instance == null)
        {
            return;
        }

        if (LoadoutFrames.IsPopupFrame(UIFrameManager.instance.ActiveFrame))
        {
            LoadoutState.RemoteClosePending = true;
            // Closing can revert the loadout to its on-open snapshot (ResetLoadoutOnCancel); the
            // re-snapshot guard keeps the watcher from broadcasting that revert as a local edit.
            LoadoutState.SuppressNextDiff = true;
            LoadoutFrames.CloseAllPopupFrames();
        }

        LoadoutState.WeaponPicks.Clear();
    }

    private static void HandlePlayerTeleport(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (TeleportPlayerPacket)ipacket;
        var player = Plugin.Instance.PlayerManager.Get(packet.PlayerId);
        if (player.Object == null)
        {
            return;
        }
        
        player.Controller.enabled = false;
        player.Object.transform.position = packet.Position;
        player.Controller.enabled = true;
    }

    private static void HandleResign(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        try
        {
            Plugin.Log.LogDebug("Resign");
            UIFrameManager.instance.CloseAllFrames();
            LocalGamestate.Instance.SetState(LocalGamestate.State.AfterMatchDefeat, false, true);
        }
        catch
        {
            Plugin.Log.LogError("InGameResignUIHelper: Bro we can not resign here.");
        }
    }

    private static void HandleVictory(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        // Host-authoritative victory. The server auto-rebroadcasts this (ShouldPropagate) just like ResignPacket, so
        // we must NOT re-Send here. SetState early-returns if already in a post-match state, so it's idempotent with
        // the vanilla SwitchToDayCoroutine trigger and with the host's own loopback copy.
        try
        {
            Plugin.Log.LogDebug("Victory");
            UIFrameManager.instance.CloseAllFrames();
            LocalGamestate.Instance.SetState(LocalGamestate.State.AfterMatchVictory, false, true);
            MarkBeaten(SceneTransitionManagerPatch.CurrentScene);
        }
        catch
        {
            Plugin.Log.LogError("Could not transition to victory state.");
        }
    }

    // A level only counts as beaten (and unlocks the next one) once the end-screen button is pressed, and only on the
    // machine that pressed it. Mark it on every machine the moment the host declares victory.
    private static void MarkBeaten(string scene)
    {
        if (!SaveSlot.Multiplayer || LevelProgressManager.instance == null)
        {
            return;
        }

        var data = LevelProgressManager.instance.GetLevelDataForScene(scene);
        if (data != null)
        {
            data.beatenBest = true;
        }
    }

    internal static HostProgressPacket BuildHostProgressPacket()
    {
        var packet = new HostProgressPacket();
        if (LevelProgressManager.instance == null)
        {
            return packet;
        }

        foreach (var info in LevelProgressManager.instance.levelInfos)
        {
            if (info != null && info.Beaten)
            {
                packet.BeatenLevels.Add(info.sceneName);
            }
        }

        return packet;
    }

    // Host side: read host's saved run JSON for a level, or "" if none exists.
    internal static string ReadHostMatchSaveText(string level)
    {
        var saves = Thronefall.SaveServices.SaveServicesLocator.Instance;
        var path = saves.GetFullSavePath(level + ".json");
        return saves.Exists(path) ? saves.ReadAllText(path) : "";
    }

    // Host side: hand the host's saved run for a level to one peer (target) or everyone (null target).
    internal static void SendHostMatchSave(string level, SteamNetworkingIdentity? target = null)
    {
        var network = Plugin.Instance.Network;
        if (!network.Server || !network.Online || string.IsNullOrEmpty(level))
        {
            return;
        }

        SendHostMatchSaveText(level, ReadHostMatchSaveText(level), target);
    }

    // Host side: send explicit match save JSON (or "" for Parts == 0 / fresh start) to one peer or all.
    internal static void SendHostMatchSaveText(string level, string text, SteamNetworkingIdentity? target = null)
    {
        var network = Plugin.Instance.Network;
        if (!network.Server || !network.Online || string.IsNullOrEmpty(level))
        {
            return;
        }

        text ??= "";
        var parts = text.Length == 0 ? 0 : (text.Length + HostMatchSavePacket.ChunkSize - 1) / HostMatchSavePacket.ChunkSize;
        if (parts > 250)
        {
            Plugin.Log.LogWarning($"Saved run for '{level}' is too large to share ({text.Length} chars)");
            return;
        }

        for (var i = 0; i < Math.Max(parts, 1); ++i)
        {
            var packet = new HostMatchSavePacket
            {
                Level = level,
                Part = (byte)i,
                Parts = (byte)parts,
                Text = parts == 0 ? "" : text.Substring(i * HostMatchSavePacket.ChunkSize,
                    Math.Min(HostMatchSavePacket.ChunkSize, text.Length - i * HostMatchSavePacket.ChunkSize))
            };
            if (target.HasValue)
            {
                network.SendSingle(packet, target.Value);
            }
            else
            {
                network.Send(packet);
            }
        }
    }

    private static readonly Dictionary<string, string[]> IncomingMatchSave = new();

    private static void HandleHostMatchSave(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var network = Plugin.Instance.Network;
        if (network.Server || !network.IsServer(sender.GetSteamID()) || !SaveSlot.Multiplayer)
        {
            return;
        }

        var packet = (HostMatchSavePacket)ipacket;
        if (!SceneTransitionManagerPatch.InLevelSelect && packet.Level != SceneTransitionManagerPatch.CurrentScene)
        {
            return;
        }

        var saves = Thronefall.SaveServices.SaveServicesLocator.Instance;
        if (packet.Parts == 0)
        {
            IncomingMatchSave.Remove(packet.Level);
            // The host has no run for this level (or chose a fresh start), so force a fresh start.
            MatchSaveLoadHandler.OverwriteCurrentSave = true;
            Plugin.Log.LogInfo($"[HostAuthority] host has no saved run for '{packet.Level}', starting fresh");
            return;
        }

        if (!IncomingMatchSave.TryGetValue(packet.Level, out var parts) || parts.Length != packet.Parts)
        {
            parts = new string[packet.Parts];
            IncomingMatchSave[packet.Level] = parts;
        }

        if (packet.Part < parts.Length)
        {
            parts[packet.Part] = packet.Text;
        }

        if (parts.Any(part => part == null))
        {
            return;
        }

        IncomingMatchSave.Remove(packet.Level);
        saves.WriteAllText(saves.GetFullSavePath(packet.Level + ".json"), string.Concat(parts));
        MatchSaveLoadHandler.OverwriteCurrentSave = false;
        MatchSaveLoadHandler.TryLoadRun(packet.Level);
        if (!SceneTransitionManagerPatch.InLevelSelect && Plugin.Instance.PlayerManager.LocalPlayer != null)
        {
            // TryLoadRun runs ApplyLoadout(), which equips the host's weapon; keep our own weapon.
            Equip.SetLocalWeapon(Plugin.Instance.PlayerManager.LocalPlayer.Weapon);
        }
        Plugin.Log.LogInfo($"[HostAuthority] using the host's saved run for '{packet.Level}'");

        // The popup may already be showing the old save's Continue button: redraw it.
        if (LoadoutFrames.PopupOpen)
        {
            foreach (var helper in UnityEngine.Object.FindObjectsOfType<LevelSelectUIFrameHelper>(false))
            {
                helper.OnShow();
            }
        }
    }

    private static void HandleHostProgress(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        if (!Plugin.Instance.Network.IsServer(sender.GetSteamID()) || !SaveSlot.Multiplayer ||
            LevelProgressManager.instance == null)
        {
            return;
        }

        // The host's progress replaces ours exactly: in someone else's game the host is the only source of truth.
        var beaten = ((HostProgressPacket)ipacket).BeatenLevels;
        foreach (var info in LevelProgressManager.instance.levelInfos)
        {
            var data = info != null ? LevelProgressManager.instance.GetLevelDataForScene(info.sceneName) : null;
            if (data != null)
            {
                data.beatenBest = beaten.Contains(info.sceneName);
            }
        }
    }

    // A destroyed GameObject is not a C# null, so `go?.GetComponent<T>()` throws on one; use Unity's check instead.
    private static T Live<T>(GameObject go) where T : Component
    {
        return go != null ? go.GetComponent<T>() : null;
    }

    private static void HandleCommandAdd(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (CommandAddPacket)ipacket;
        var player = Plugin.Instance.PlayerManager.Get(packet.Player);
        if (player.Object == null)
        {
            return;
        }
        
        var command = player.Object.GetComponent<CommandUnits>();
        foreach (var unit in packet.Units)
        {
            var component = Live<PathfindMovementPlayerunit>(unit.Get());
            if (component != null)
            {
                CommandUnitsPatch.AddUnit(command, component);
            }
        }
    }

    private static void HandleCommandPlace(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (CommandPlacePacket)ipacket;
        var player = Plugin.Instance.PlayerManager.Get(packet.Player);
        if (player.Object == null)
        {
            return;
        }
        
        var command = player.Object.GetComponent<CommandUnits>();
        CommandUnitsPatch.EmitWaypoint(command, packet.Units.Count > 0);
        foreach (var unit in packet.Units)
        {
            var component = Live<PathfindMovementPlayerunit>(unit.Unit.Get());
            if (component != null)
            {
                CommandUnitsPatch.PlaceUnit(command, component, unit.Home);
            }
        }
    }

    private static void HandleCommandHoldPosition(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (CommandHoldPositionPacket)ipacket;
        var player = Plugin.Instance.PlayerManager.Get(packet.Player);
        if (player?.Object == null)
        {
            return;
        }
        
        var command = player.Object.GetComponent<CommandUnits>();
        if (packet.Units.Count > 0)
        {
            CommandUnitsPatch.PlayHoldSound(command);
        }
        
        foreach (var unit in packet.Units)
        {
            var component = Live<PathfindMovementPlayerunit>(unit.Unit.Get());
            if (component != null)
            {
                CommandUnitsPatch.HoldPosition(component, unit.Home);
            }
        }
    }

    private static void HandleManualAttack(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (ManualAttackPacket)ipacket;
        var player = Plugin.Instance.PlayerManager.Get(packet.Player)?.Object;
        if (player == null)
        {
            return;
        }
        
        var attack = player.GetComponent<PlayerInteraction>().ManualAttack;
        Pawn.As(player.GetComponent<PlayerNetworkData>(), attack.TryToAttack);
    }

    private static void HandleLockTarget(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (LockTargetPacket)ipacket;
        if (packet.PlayerId == Plugin.Instance.PlayerManager.LocalId)
        {
            // Our own lock state is authoritative locally; ignore the echo.
            return;
        }

        var player = Plugin.Instance.PlayerManager.Get(packet.PlayerId)?.Object;
        if (player == null)
        {
            return;
        }

        var attack = player.GetComponent<PlayerInteraction>().ManualAttack;
        if (attack == null)
        {
            return;
        }

        var target = Live<TaggedObject>(packet.Target.Get());
        var traverse = Traverse.Create(attack);
        traverse.Field<TaggedObject>("preferredTarget").Value = target;
        traverse.Field<bool>("preferredTargetPreviouslySet").Value = target != null;
    }

    private static void HandleApproval(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (ApprovalPacket)ipacket;
        Plugin.Log.LogInfoFiltered("PacketHandler", $"Handling approval of {sender.GetSteamID64()}");
        if (!packet.SameVersion)
        {
            Plugin.Log.LogInfoFiltered("PacketHandler", $"{sender.GetSteamID64()} has wrong version");
            Plugin.Instance.Network.KickPeer(sender.GetSteamID(), DisconnectPacket.Reason.WrongVersion);
        }
        else if (Plugin.Instance.Network.Authenticate(packet.Password))
        {
            Plugin.Log.LogInfoFiltered("PacketHandler", $"{sender.GetSteamID64()} Authenticated");
            Plugin.Instance.Network.AddPlayer(sender.GetSteamID());
        }
        else
        {
            Plugin.Log.LogInfoFiltered("PacketHandler", $"Authentication of {sender.GetSteamID64()} failed");
            Plugin.Instance.Network.KickPeer(sender.GetSteamID(), DisconnectPacket.Reason.WrongPassword);
        }
    }

    private static void HandleDisconnect(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (DisconnectPacket)ipacket;
        AwaitingConnectionApproval = false;
        Plugin.Log.LogInfoFiltered("PacketHandler", $"Disconnected with reason {packet.DisconnectReason}");
        var message = packet.DisconnectReason switch
        {
            DisconnectPacket.Reason.Kicked => "You were kicked!",
            DisconnectPacket.Reason.WrongPassword => "You gave the wrong password.",
            DisconnectPacket.Reason.WrongVersion => "Different multiplayer mod version.",
            _ => "Unknown"
        };
            
        UIManager.LobbyListPanel.CloseConnectingDialog();
        UIManager.CreateMessageDialog("Disconnected", message);
    }

    private static void HandleBuildOrUpgrade(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        if (!Plugin.Instance.Network.Server)
        {
            return;
        }
        
        var packet = (BuildOrUpgradePacket)ipacket;
        var info = BuildSlotPatch.GetUpgradeInfo(packet.BuildingId, packet.Level, packet.Choice);
        if (GlobalData.Balance < info.Cost || info.CurrentLevel > packet.Level)
        {
            Plugin.Log.LogInfoFiltered("PacketHandler", $"Cancel building {packet.BuildingId}:{packet.Level}:{packet.Choice} for {info.Cost}");
            Plugin.Instance.Network.SendSingle(new CancelBuildPacket()
            {
                BuildingId = packet.BuildingId
            }, sender);
        }
        else
        {
            Plugin.Log.LogInfoFiltered("PacketHandler", $"Confirmed building {packet.BuildingId}:{packet.Level}:{packet.Choice} for {info.Cost}");
            Plugin.Instance.Network.Send(new ConfirmBuildPacket()
            {
                BuildingId = packet.BuildingId,
                Level = packet.Level,
                Choice = packet.Choice,
                PlayerID = Plugin.Instance.PlayerManager.Get(sender.GetSteamID()).Id
            }, true);
            GlobalData.Balance -= info.Cost;
        }
    }

    private static void HandleCancelBuild(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (CancelBuildPacket)ipacket;
        Plugin.Log.LogInfoFiltered("PacketHandler", $"Local build of {packet.BuildingId} cancelled");
        BuildSlotPatch.CancelBuild(packet.BuildingId);
        GlobalData.LocalBalanceDelta = 0;
    }

    private static void HandleConfirmBuild(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (ConfirmBuildPacket)ipacket;
        if (packet.PlayerID == Plugin.Instance.PlayerManager.LocalPlayer.Id)
        {
            Plugin.Log.LogInfoFiltered("PacketHandler", $"Local build of {packet.BuildingId}:{packet.Level}:{packet.Choice} confirmed");
            GlobalData.LocalBalanceDelta = 0;
        }
        else
        {
            Plugin.Log.LogInfoFiltered("PacketHandler", $"Building {packet.BuildingId}:{packet.Level}:{packet.Choice}");
        }
        
        HpPatch.AllowHealthChangeOnClient = true;
        BuildSlotPatch.HandleUpgrade(
            packet.PlayerID,
            packet.BuildingId,
            packet.Level,
            packet.Choice
        );
        HpPatch.AllowHealthChangeOnClient = false;
    }

    private static void HandleDamageFeedback(SteamNetworkingIdentity sender, BasePacket ipacket)
    {
        var packet = (DamageFeedbackPacket)ipacket;
        var target = packet.Target.Get();
        if (target == null)
        {
            return;
        }

        var hp = target.GetComponent<Hp>();
        hp.OnReceiveDamage?.Invoke(packet.CausedByPlayer);
    }
}