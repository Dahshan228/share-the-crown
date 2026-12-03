using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using ThronefallMP.Components;
using ThronefallMP.Network.Packets.PlayerCommand;
using UnityEngine;

namespace ThronefallMP.Patches;

public static class BuildSlotPatch
{
    public struct UpgradeInfo
    {
        public int Cost;
        public int CurrentLevel;
    }
    
    public static GameObject CoinPrefab;
    
    private static bool _disableNetworkHook; 
    
    public static void Apply()
    {
        On.BuildSlot.Start += Start;
        On.BuildSlot.OnUpgradeChoiceComplete += OnUpgradeChoiceComplete;
    }

    private static void Start(On.BuildSlot.orig_Start original, BuildSlot self)
    {
        original(self);
        if (self.ActivatorBuilding == null)
        {
            // TODO: Maybe change this to happen on SceneManager sceneLoaded instead?
            self.StartCoroutine(ProcessBuildings(self));
        }
    }

    private static IEnumerator ProcessBuildings(BuildSlot root)
    {
        yield return new WaitForEndOfFrame();
        Identifier.Clear(IdentifierType.BuildSlot);
        Identifier.Clear(IdentifierType.Building);
        Identifier.Clear(IdentifierType.Ally);
        
        Plugin.Log.LogInfo("Processing buildings");
        var slots = new List<BuildSlot> { root };
        while (slots.Count > 0)
        {
            var current = slots[0];
            slots.Remove(current);
            slots.AddRange(current.IsRootOf);
            var buildingId = (ushort)current.transform.GetSiblingIndex();
            AssignId(current, buildingId);
            foreach (var respawn in current.GetComponentsInChildren<UnitRespawnerForBuildings>(true))
            {
                ProcessUnits(respawn, buildingId);
            }
        }

        CoinPrefab = root.buildingInteractor.coinSpawner.coinPrefab;

        // Safety net for the phantom-player root cause: a Player-tagged TaggedObject destroyed while
        // inactive never runs OnDisable, so it lingers in TagManager.bufferedPlayers as a Unity-fake-null
        // entry into the next gameplay scene (players=3 with 2 players -> gate/PushPlayer2D NREs). Runs
        // once per gameplay-scene load on every peer (only the activator-less root BuildSlot reaches here).
        if (TagManager.instance != null)
        {
            var buffered = Traverse.Create(TagManager.instance)
                .Field<List<TaggedObject>>("bufferedPlayers").Value;
            buffered?.RemoveAll(o => o == null);
        }
    }

    private static void AssignId(BuildSlot self, ushort id)
    {
        {
            var identifier = self.gameObject.AddComponent<Identifier>();
            identifier.SetIdentity(IdentifierType.BuildSlot, id);
        }
        {
            var building = self.GetComponentInChildren<Hp>(true);
            if (building != null)
            {
                var identifier = building.gameObject.AddComponent<Identifier>();
                identifier.SetIdentity(IdentifierType.Building, id);
            }
        }
    }

    private static void ProcessUnits(UnitRespawnerForBuildings respawn, ushort buildingId)
    {
        for (var i = 0; i < respawn.transform.childCount; ++i)
        {
            var unit = respawn.transform.GetChild(i);
            var identifier = unit.gameObject.AddComponent<Identifier>();
            var id = (ushort)((buildingId << 7) | unit.parent.GetSiblingIndex() << 4 | unit.GetSiblingIndex());
            identifier.SetIdentity(IdentifierType.Ally, id);
        }
    }

    private static void OnUpgradeChoiceComplete(
        On.BuildSlot.orig_OnUpgradeChoiceComplete original,
        BuildSlot self,
        Choice choice)
    {
        var upgradeSelected = Traverse.Create(self).Field<BuildSlot.Upgrade>("upgradeSelected").Value;
        if (upgradeSelected == null)
        {
            // We happened to get here because we finished our choice after handling a ConfirmBuildPacket
            return;
        }
        
        if (!_disableNetworkHook && choice != null)
        {
            // Linked wall/tower segments (ActivatorUpgradesThis) fire OnUpgradeChoiceComplete in
            // TryToBuildOrUpgradeAndPay right before the parent activatorBuilding fires its own.
            // Only send/confirm the activator so a multi-segment wall builds atomically for one cost.
            if (self.ActivatorUpgradesThis)
            {
                Traverse.Create(self).Field<BuildSlot.Upgrade>("upgradeSelected").Value = null;
                return;
            }

            var buildingId = self.GetComponent<Identifier>().Id;
            var upgradeIndex = 0;
            for (; upgradeIndex < self.upgrades.Count; ++upgradeIndex)
            {
                if (self.upgrades[upgradeIndex] == upgradeSelected)
                {
                    break;
                }
            }

            var choiceIndex = 0;
            for (; choiceIndex < upgradeSelected.upgradeBranches.Count; ++choiceIndex)
            {
                if (upgradeSelected.upgradeBranches[choiceIndex].choiceDetails == choice)
                {
                    break;
                }
            }

            if (Plugin.Instance.Network.Server)
            {
                var packet = new ConfirmBuildPacket()
                {
                    BuildingId = buildingId,
                    Level = (byte)upgradeIndex,
                    Choice = (byte)choiceIndex,
                    PlayerID = Plugin.Instance.PlayerManager.LocalId
                };
                
                Plugin.Instance.Network.Send(packet, true);
            }
            else
            {
                var packet = new BuildOrUpgradePacket
                {
                    BuildingId = buildingId,
                    Level = (byte)upgradeIndex,
                    Choice = (byte)choiceIndex
                };

                Plugin.Instance.Network.Send(packet);
            }
        }
        else
        {
            original(self, choice);
        }
    }
    
    public static UpgradeInfo GetUpgradeInfo(ushort id, byte level, byte choice)
    {
        var building = Identifier.GetGameObject(IdentifierType.BuildSlot, id).GetComponent<BuildSlot>();
        if (building.ActivatorUpgradesThis && building.ActivatorBuilding != null)
        {
            building = building.ActivatorBuilding;
        }

        var upgrade = building.upgrades[level];
        return new UpgradeInfo()
        {
            Cost = upgrade.cost,
            CurrentLevel = building.Level
        };
    }

    public static void HandleUpgrade(ushort playerId, ushort id, byte level, byte choice)
    {
        var slotObj = Identifier.GetGameObject(IdentifierType.BuildSlot, id);
        var building = slotObj != null ? slotObj.GetComponent<BuildSlot>() : null;
        if (building == null)
        {
            Plugin.Log.LogInfo($"Unable to build {id}:{level}:{choice} for {playerId}");
            return;
        }

        // Mirror vanilla TryToBuildOrUpgradeAndPay: upgrade every dependent ActivatorUpgradesThis
        // child first using its own upgrade level, then upgrade the activator itself.
        var upgradedChildren = new List<BuildSlot>();
        foreach (var child in building.BuiltSlotsThatRelyOnThisBuilding)
        {
            if (child == null || !child.ActivatorUpgradesThis || child.ActivatorBuilding != building)
            {
                continue;
            }

            var childLevel = Traverse.Create(child).Field<int>("level").Value;
            ApplySingleUpgrade(child, childLevel, choice);
            upgradedChildren.Add(child);
        }

        ApplySingleUpgrade(building, level, choice);

        foreach (var child in upgradedChildren)
        {
            FinishFocusAfterBuild(child, playerId);
        }
        FinishFocusAfterBuild(building, playerId, id);
    }

    private static void ApplySingleUpgrade(BuildSlot slot, int level, byte choice)
    {
        if (slot.buildingInteractor == null)
        {
            Plugin.Log.LogInfo($"Building interactor for '{slot.name}' ({level}:{choice}) inactive");
            slot.buildingInteractor = slot.GetComponentInChildren<BuildingInteractor>(true);
        }

        if (level < 0 || level >= slot.upgrades.Count)
        {
            return;
        }

        var upgrade = slot.upgrades[level];
        if (upgrade.disableInThisMode || upgrade.upgradeBranches == null || upgrade.upgradeBranches.Count == 0)
        {
            return;
        }

        var branchIndex = Mathf.Clamp(choice, 0, upgrade.upgradeBranches.Count - 1);
        var branch = upgrade.upgradeBranches[branchIndex];
        var upgradeSelected = Traverse.Create(slot).Field<BuildSlot.Upgrade>("upgradeSelected");
        upgradeSelected.Value = upgrade;
        _disableNetworkHook = true;
        try
        {
            if (slot.buildingInteractor != null)
            {
                slot.buildingInteractor.MarkAsHarvested();
            }

            // Activator-gated / startDeactivated slots keep their root GameObject inactive until their
            // activator fires; ensure activeInHierarchy is true before BuildingMeshTracker freezes the mesh.
            if (!slot.gameObject.activeSelf)
            {
                slot.gameObject.SetActive(true);
            }

            slot.OnUpgradeChoiceComplete(branch.choiceDetails);
        }
        finally
        {
            _disableNetworkHook = false;
            upgradeSelected.Value = null;
        }
    }

    private static void FinishFocusAfterBuild(BuildSlot slot, ushort playerId, ushort? diagId = null)
    {
        if (diagId.HasValue)
        {
            var diagParent = Traverse.Create(slot).Field<GameObject>("buildingParent").Value;
            var diagTracker = Traverse.Create(slot).Field<BuildingMeshTracker>("buildingMeshTracker").Value;
            var diagFuserActive = false;
            if (diagTracker != null)
            {
                var fuser = Traverse.Create(diagTracker).Field<NGS.MeshFusionPro.MeshFusionSource>("meshFuser").Value;
                diagFuserActive = fuser != null && fuser.gameObject.activeInHierarchy;
            }
            Plugin.Log.LogInfo($"[BuildDiag] built id={diagId.Value} lvl={slot.Level} byPlayer={playerId} local={Plugin.Instance.PlayerManager.LocalId} bpActive={(diagParent != null && diagParent.activeInHierarchy)} meshTracker={(diagTracker != null)} fuserActive={diagFuserActive}");
        }

        if (slot.buildingInteractor == null)
        {
            return;
        }

        slot.buildingInteractor.UpdateInteractionState();
        var focussed = Traverse.Create(slot.buildingInteractor).Field<bool>("focussed");
        if (slot.buildingInteractor.IsWaitingForChoice)
        {
            Plugin.Log.LogInfo("Cancel choice");
            UIFrameManager.instance.CloseActiveFrame();
            ChoiceManager.instance.CancelChoice();
        }
        else if (focussed.Value)
        {
            if (playerId != Plugin.Instance.PlayerManager.LocalId)
            {
                Plugin.Log.LogInfo("Redo our focus");
                var player = Plugin.Instance.PlayerManager.LocalPlayer.Object.GetComponent<PlayerInteraction>();
                slot.buildingInteractor.Unfocus(player);
            }
            else
            {
                Traverse.Create(slot.buildingInteractor).Method("BuildComplete").GetValue();
            }
        }
    }

    public static void CancelBuild(ushort id)
    {
        var obj = Identifier.GetGameObject(IdentifierType.BuildSlot, id);
        var building = obj != null ? obj.GetComponent<BuildSlot>() : null;
        if (building == null)
        {
            return;
        }

        building.OnUpgradeChoiceComplete(null);
        if (building.buildingInteractor != null)
        {
            building.buildingInteractor.UpdateInteractionState();
        }

        foreach (var child in building.BuiltSlotsThatRelyOnThisBuilding)
        {
            if (child != null && child.ActivatorUpgradesThis && child.ActivatorBuilding == building && child.buildingInteractor != null)
            {
                child.buildingInteractor.UpdateInteractionState();
            }
        }
    }
}