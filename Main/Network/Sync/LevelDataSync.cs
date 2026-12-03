using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Steamworks;
using ThronefallMP.Network.Packets;
using ThronefallMP.Network.Packets.Game;
using ThronefallMP.Network.Packets.Sync;
using ThronefallMP.Patches;
using ThronefallMP.UI;
using ThronefallMP.UI.Dialogs;
using UnityEngine;

namespace ThronefallMP.Network.Sync;

public class LevelDataSync : BaseSync
{
    private class LevelRequest
    {
        public string To;
        public string From;
        public readonly Dictionary<int, Equipment> SelectedWeapons = new();
    }

    private const float ResendWeaponRequestTime = 4f;
    
    private LevelRequest _activeRequest;
    private WeaponDialog _activeDialog;
    
    protected override bool ShouldUpdate =>
        Plugin.Instance.Network.Server &&
        SceneTransitionManagerPatch.CurrentScene != "_StartMenu";
    
    protected override BasePacket CreateSyncPacket(CSteamID peer)
    {
        var packet = new SyncLevelDataPacket { Level = SceneTransitionManagerPatch.CurrentScene };
        foreach (var player in Plugin.Instance.PlayerManager.GetAllPlayers())
        {
            packet.PlayerData.Add(new SyncLevelDataPacket.Player
            {
                PlayerId = player.Id,
                SpawnId = player.SpawnID,
                Weapon = player.Weapon
            });
        }
            
        if (!SceneTransitionManagerPatch.InLevelSelect)
        {
            foreach (var item in PerkManager.instance.CurrentlyEquipped)
            {
                var equipment = Equip.Convert(item.name);
                if (equipment == Equipment.Invalid || Equip.Weapons.Contains(equipment))
                {
                    continue;
                }
                
                packet.Perks.Add(equipment);
            }
        }
        
        return packet;
    }

    protected override bool Compare(CSteamID peer, BasePacket current, BasePacket last)
    {
        var a = (SyncLevelDataPacket)current;
        var b = (SyncLevelDataPacket)last;
        if (a.Perks.Count != b.Perks.Count || a.PlayerData.Count != b.PlayerData.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Perks.Count; ++i)
        {
            if (a.Perks[i] != b.Perks[i])
            {
                return false;
            }
        }

        for (var i = 0; i < a.PlayerData.Count; ++i)
        {
            var pa = a.PlayerData[i];
            var pb = b.PlayerData[i];
            if ((pa.PlayerId, pa.SpawnId, pa.Weapon) != (pb.PlayerId, pb.SpawnId, pb.Weapon))
            {
                return false;
            }
        }
        
        return a.Level == b.Level;
    }

    public override bool CanHandle(BasePacket packet)
    {
        return packet.TypeID is
            SyncLevelDataPacket.PacketID or
            RequestLevelPacket.PacketID or
            RestartLevelPacket.PacketID or
            WeaponRequestPacket.PacketID or
            WeaponResponsePacket.PacketID;
    }

    private void HandleRequestPacket(CSteamID peer, RequestLevelPacket packet)
    {
        if (_activeRequest != null)
        {
            return;
        }
        
        if (packet.From != SceneTransitionManagerPatch.CurrentScene)
        {
            var id = new SteamNetworkingIdentity();
            id.SetSteamID(peer);
            Plugin.Instance.Network.SendSingle(CreateSyncPacket(peer), id);
            return;
        }

        if (SceneTransitionManagerPatch.IsLevelSelectScene(packet.To))
        {
            SceneTransitionManagerPatch.Transition(packet.To, packet.From);
            return;
        }

        if (packet.To == packet.From)
        {
            var save = MatchSaveLoadHandler.CurrentSave;
            var shouldResumeDawn = !packet.OverwriteSave &&
                                   EnemySpawner.instance != null &&
                                   EnemySpawner.instance.Wavenumber > 0 &&
                                   save != null &&
                                   !save.runComplete;
            if (shouldResumeDawn)
            {
                // Re-apply the dawn save's loadout on the host while preserving the host's weapon
                // (in case a peer with no/stale CurrentSave initiated Retry), then stream the
                // in-memory CurrentSave ahead of RestartLevelPacket on the ordered Game channel so
                // every client — including mid-night joiners — resumes the same dawn state.
                MatchSaveLoadHandler.OverwriteCurrentSave = false;
                save.ApplyLoadout();
                Equip.SetLocalWeapon(Plugin.Instance.PlayerManager.LocalPlayer.Weapon);
                save.ConvertObjectDataToStrings();
                PacketHandler.SendHostMatchSaveText(packet.To, JsonUtility.ToJson(save));
                Plugin.Instance.Network.Send(new RestartLevelPacket { OverwriteSave = false }, true);
                return;
            }

            // Start Over (OverwriteSave == true) or Night 1 retry (no dawn save yet): adopt the
            // presser's perks + host weapon and tell every peer to start fresh from Day 1.
            MatchSaveLoadHandler.OverwriteCurrentSave = true;
            Equip.ClearEquipments();
            foreach (var perk in packet.Perks)
            {
                if (perk == Equipment.Invalid || Equip.Weapons.Contains(perk))
                {
                    continue;
                }

                Equip.EquipEquipment(perk);
            }

            Equip.SetLocalWeapon(Plugin.Instance.PlayerManager.LocalPlayer.Weapon);
            PacketHandler.SendHostMatchSaveText(packet.To, "");
            Plugin.Instance.Network.Send(new RestartLevelPacket { OverwriteSave = true }, true);
            return;
        }
        
        if (packet.OverwriteSave)
        {
            MatchSaveLoadHandler.OverwriteCurrentSave = true;
            PacketHandler.SendHostMatchSaveText(packet.To, "");
        }
        else
        {
            var text = PacketHandler.ReadHostMatchSaveText(packet.To);
            if (string.IsNullOrEmpty(text))
            {
                MatchSaveLoadHandler.OverwriteCurrentSave = true;
                PacketHandler.SendHostMatchSaveText(packet.To, "");
            }
            else
            {
                MatchSaveLoadHandler.OverwriteCurrentSave = false;
                MatchSaveLoadHandler.TryLoadRun(packet.To);
                if (MatchSaveLoadHandler.CurrentSave == null || MatchSaveLoadHandler.CurrentSave.runComplete)
                {
                    MatchSaveLoadHandler.OverwriteCurrentSave = true;
                    PacketHandler.SendHostMatchSaveText(packet.To, "");
                }
                else
                {
                    PacketHandler.SendHostMatchSaveText(packet.To, text);
                }
            }
        }
        _activeRequest = new LevelRequest
        {
            To = packet.To,
            From = packet.From
        };
        Equip.ClearEquipments();
        var equippedPerks = new HashSet<Equipment>();
        foreach (var perk in packet.Perks)
        {
            if (Equip.Weapons.Contains(perk))
            {
                _activeRequest.SelectedWeapons[Plugin.Instance.PlayerManager.Get(peer).Id] = perk;
            }
            else
            {
                // Re-equip non-weapon perks AND mutators on the authoritative host. The game's difficulty getters
                // (PerkManager.*Active -> IsEquipped -> currentlyEquipped.Contains) and the win reward
                // (ScoreManager.VictoryMutatorBonus, which iterates PerkManager.CurrentlyEquipped and multiplies by
                // EquippableMutation.scoreMultiplyerOnWin) both read CurrentlyEquipped on the host. Without this the
                // host enters the level with only weapons equipped, so mutator difficulty never applies and the win
                // bonus computes as 0. Clients already do this in HandleSyncPacket; this restores host parity.
                if (equippedPerks.Add(perk))
                {
                    Equip.EquipEquipment(perk);
                }
            }
        }

        // Perks are per-player picks: the run gets the union of everyone's (plus the host's mutators).
        var present = Plugin.Instance.PlayerManager.GetAllPlayers().Select(p => p.Id).ToHashSet();
        foreach (var picks in LoadoutState.PerkPicks)
        {
            if (!present.Contains(picks.Key))
            {
                continue;
            }

            foreach (var perk in picks.Value)
            {
                if (!Equip.Weapons.Contains(perk) && equippedPerks.Add(perk))
                {
                    Equip.EquipEquipment(perk);
                }
            }
        }

        // Pre-fill weapon picks made in the shared loadout popup so the legacy weapon-request dialog is
        // skipped. (The popup's Start gate guarantees picks exist for popup-initiated starts; the dialog
        // below remains as a fallback for start paths that bypass the popup, e.g. the Continue button.)
        foreach (var pick in LoadoutState.WeaponPicks)
        {
            if (pick.Value != Equipment.Invalid && !_activeRequest.SelectedWeapons.ContainsKey(pick.Key))
            {
                _activeRequest.SelectedWeapons[pick.Key] = pick.Value;
            }
        }

        var allPicked = Plugin.Instance.PlayerManager.GetAllPlayers()
            .All(p => _activeRequest.SelectedWeapons.ContainsKey(p.Id));
        if (!allPicked)
        {
            Plugin.Log.LogInfo("Sending weapon request.");
            var sentByServer = peer == Plugin.Instance.PlayerManager.LocalPlayer.SteamID;
            var request = new WeaponRequestPacket();
            Plugin.Instance.Network.Send(
                request,
                !sentByServer,
                peer
            );
        }

        Plugin.Instance.StartCoroutine(RequestHandler());
    }

    private void ResendWeaponRequest()
    {
        var id = new SteamNetworkingIdentity();
        var request = new WeaponRequestPacket();
        foreach (var player in Plugin.Instance.PlayerManager.GetAllPlayers())
        {
            if (_activeRequest.SelectedWeapons.ContainsKey(player.Id))
            {
                continue;
            }
            
            id.SetSteamID(player.SteamID);
            Plugin.Instance.Network.SendSingle(request, id);
        }
    }

    private IEnumerator RequestHandler()
    {
        var timer = 0f;
        while (
            _activeRequest != null &&
            !Plugin.Instance.PlayerManager.GetAllPlayers().All(
                p => _activeRequest.SelectedWeapons.ContainsKey(p.Id)
            ))
        {
            timer += Time.deltaTime;
            if (timer > ResendWeaponRequestTime)
            {
                ResendWeaponRequest();
                timer = 0f;
            }
            
            yield return null;
        }

        if (_activeRequest == null)
        {
            yield break;
        }
        
        foreach (var weapon in _activeRequest.SelectedWeapons)
        {
            var player = Plugin.Instance.PlayerManager.Get(weapon.Key);
            if (player == null)
            {
                // A pick can outlive its player (disconnect while the loadout popup was open).
                continue;
            }

            player.Weapon = weapon.Value;
            if (player.Id == Plugin.Instance.PlayerManager.LocalId)
            {
                Equip.EquipEquipment(player.Weapon);
            }
        }

        SceneTransitionManagerPatch.Transition(_activeRequest.To, _activeRequest.From);
        _activeRequest = null;
    }

    private static void HandleSyncPacket(SyncLevelDataPacket packet)
    {
        var inLevelSelect = SceneTransitionManagerPatch.IsLevelSelectScene(packet.Level);
        if (!inLevelSelect)
        {
            Equip.ClearEquipments();
            foreach (var perk in packet.Perks)
            {
                Equip.EquipEquipment(perk);
            }
        }

        foreach (var data in packet.PlayerData)
        {
            var player = Plugin.Instance.PlayerManager.Get(data.PlayerId);
            if (player == null)
            {
                continue;
            }

            player.SpawnID = data.SpawnId;
            player.Weapon = data.Weapon;
            if (!inLevelSelect && player.Id == Plugin.Instance.PlayerManager.LocalId)
            {
                Equip.EquipEquipment(player.Weapon);
            }
        }
        
        if (packet.Level != SceneTransitionManagerPatch.CurrentScene)
        {
            SceneTransitionManagerPatch.Transition(packet.Level, SceneTransitionManagerPatch.CurrentScene);
        }
    }

    private void HandleWeaponRequestPacket()
    {
        if (_activeDialog != null)
        {
            return;
        }
        
        _activeDialog = UIManager.CreateWeaponDialog();
    }

    private void HandleWeaponResponsePacket(CSteamID peer, WeaponResponsePacket packet)
    {
        if (_activeRequest == null)
        {
            return;
        }
        
        _activeRequest.SelectedWeapons[Plugin.Instance.PlayerManager.Get(peer).Id] = packet.Weapon;
    }
    
    protected override void HandlePacket(CSteamID peer, BasePacket packet)
    {
        switch (packet.TypeID)
        {
            case SyncLevelDataPacket.PacketID:
                HandleSyncPacket((SyncLevelDataPacket)packet);
                break;
            case RequestLevelPacket.PacketID:
                HandleRequestPacket(peer, (RequestLevelPacket)packet);
                break;
            case RestartLevelPacket.PacketID:
                // Mirror the presser's fresh-vs-continue choice so every peer's save-load pass agrees
                // (vanilla only ever set it on the machine that clicked the button).
                MatchSaveLoadHandler.OverwriteCurrentSave = ((RestartLevelPacket)packet).OverwriteSave;
                SceneTransitionManagerPatch.Transition(
                    SceneTransitionManagerPatch.CurrentScene,
                    SceneTransitionManagerPatch.CurrentScene
                );
                break;
            case WeaponRequestPacket.PacketID:
                HandleWeaponRequestPacket();
                break;
            case WeaponResponsePacket.PacketID:
                HandleWeaponResponsePacket(peer, (WeaponResponsePacket)packet);
                break;
        }
    }
}