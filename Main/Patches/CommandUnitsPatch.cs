using System.Collections.Generic;
using System.Data.Common;
using HarmonyLib;
using Pathfinding;
using ThronefallMP.Components;
using ThronefallMP.Network.Packets.Game;
using ThronefallMP.Network.Packets.PlayerCommand;
using ThronefallMP.Utils;
using UnityEngine;

namespace ThronefallMP.Patches;

public static class CommandUnitsPatch
{
    public static void Apply()
    {
        On.CommandUnits.Update += Update;
        On.CommandUnits.PlaceCommandedUnitsAndCalculateTargetPositions += PlaceCommandedUnitsAndCalculateTargetPositions;
        On.CommandUnits.MakeUnitsInBufferHoldPosition += MakeUnitsInBufferHoldPosition;
    }

    private static void Update(On.CommandUnits.orig_Update original, CommandUnits self)
    {
        if (Time.timeScale == 0f)
        {
            return;
        }
        
        var units = Traverse.Create(self).Field<List<PathfindMovementPlayerunit>>("playerUnitsCommanding");
        var data = self.GetComponent<PlayerNetworkData>();
        if (data == null)
        {
            return;
        }

        // A commanded unit can be destroyed (game 1.0.7 guards this in vanilla Update); one dead entry would
        // throw on every frame below and in Place/Hold, so drop them before anything reads the lists.
        units.Value.RemoveAll(u => u == null);
        Traverse.Create(self).Field<List<PathfindMovementPlayerunit>>("playerUnitsCommandingBuffer").Value.RemoveAll(u => u == null);

        if (self.commanding)
        {
            HandleCommanding(self, data);
        }
        else
        {
            HandleNotCommanding(self, units.Value, data);
        }
        
        for (var i = units.Value.Count - 1; i >= 0; i--)
        {
            var unit = units.Value[i];
            unit.HomePosition = self.transform.position;
            if (!unit.enabled)
            {
                units.Value.RemoveAt(i);
                self.OnUnitRemove(unit);
            }
        }
        
        self.commandingIndicator.SetActive(units.Value.Count > 0 && !data.SharedData.CommandUnitsButton);
        if (!data.SharedData.CommandUnitsButton && self.rangeIndicator.Active)
        {
            self.rangeIndicator.Deactivate();
        }

        // Updated AFTER both handlers so each consumes the rising edge exactly once.
        data.SelectAllArmyLast = data.SharedData.SelectAllArmy;
        data.SelectAllMeleeLast = data.SharedData.SelectAllMelee;
        data.SelectAllRangedLast = data.SharedData.SelectAllRanged;
        data.SelectAllHeroesLast = data.SharedData.SelectAllHeroes;
    }

    private static bool GroupKeyPressed(PlayerNetworkData data)
    {
        return (data.SharedData.SelectAllArmy && !data.SelectAllArmyLast)
            || (data.SharedData.SelectAllMelee && !data.SelectAllMeleeLast)
            || (data.SharedData.SelectAllRanged && !data.SelectAllRangedLast)
            || (data.SharedData.SelectAllHeroes && !data.SelectAllHeroesLast);
    }

    // Mirrors the vanilla group-select hotkeys (Update's "Select All Army/Melee/Ranged/Heroes"
    // branches): tag-filter the whole map's units and route them through the same host-authoritative
    // CommandAddPacket the attract flow uses. Runs on the SERVER for every pawn (inputs are synced).
    private static void TrySelectGroups(CommandUnits self, PlayerNetworkData data, List<PathfindMovementPlayerunit> commanding)
    {
        if (data.SharedData.SelectAllArmy && !data.SelectAllArmyLast)
        {
            SelectGroup(self, data, commanding, null, null);
        }

        if (data.SharedData.SelectAllMelee && !data.SelectAllMeleeLast)
        {
            SelectGroup(self, data, commanding, TagManager.ETag.MeeleFighter, TagManager.ETag.PlayerHeroUnit);
        }

        if (data.SharedData.SelectAllRanged && !data.SelectAllRangedLast)
        {
            SelectGroup(self, data, commanding, TagManager.ETag.RangedFighter, TagManager.ETag.PlayerHeroUnit);
        }

        if (data.SharedData.SelectAllHeroes && !data.SelectAllHeroesLast)
        {
            SelectGroup(self, data, commanding, TagManager.ETag.PlayerHeroUnit, null);
        }
    }

    private static readonly List<TagManager.ETag> GroupMustHave = new();
    private static readonly List<TagManager.ETag> GroupMayNotHave = new();
    private static readonly List<TaggedObject> GroupResults = new();

    private static void SelectGroup(
        CommandUnits self,
        PlayerNetworkData data,
        List<PathfindMovementPlayerunit> commanding,
        TagManager.ETag? mustAlsoHave,
        TagManager.ETag? mayNotHave)
    {
        GroupMustHave.Clear();
        GroupMayNotHave.Clear();
        GroupResults.Clear();
        GroupMustHave.Add(TagManager.ETag.PlayerUnit);
        if (mustAlsoHave != null)
        {
            GroupMustHave.Add(mustAlsoHave.Value);
        }

        if (mayNotHave != null)
        {
            GroupMayNotHave.Add(mayNotHave.Value);
        }

        TagManager.instance.FindAllTaggedObjectsWithTags(GroupResults, GroupMustHave, GroupMayNotHave);

        var toAdd = new List<IdentifierData>();
        foreach (var taggedObject in GroupResults)
        {
            var unit = taggedObject.GetComponent<PathfindMovementPlayerunit>();
            if (unit == null)
            {
                continue;
            }

            var followingPlayer = Traverse.Create(unit).Field<bool>("followingPlayer");
            if (!followingPlayer.Value && !commanding.Contains(unit))
            {
                toAdd.Add(new IdentifierData(unit.GetComponent<Identifier>()));
            }
        }

        if (toAdd.Count > 0)
        {
            Plugin.Instance.Network.Send(new CommandAddPacket
            {
                Player = data.id,
                Units = toAdd
            }, true);
        }
    }

    private static void HandleNotCommanding(CommandUnits self, List<PathfindMovementPlayerunit> commanding, PlayerNetworkData data)
    {
        var tagManager = Traverse.Create(self).Field<TagManager>("tagManager");
        var hpPlayer = Traverse.Create(self).Field<Hp>("hpPlayer");
        if (data.SharedData.CommandUnitsButton && !data.CommandUnitsButtonLast && !self.rangeIndicator.Active)
        {
            self.rangeIndicator.Activate();
        }
        
        var units = Traverse.Create(self).Field<List<PathfindMovementPlayerunit>>("playerUnitsCommanding");
        if (Plugin.Instance.Network.Server && hpPlayer.Value.HpValue > 0f)
        {
            // Group-select hotkeys (1/2/3/4) — vanilla handles these in Update; the replacement above
            // dropped them, so they never worked in multiplayer.
            TrySelectGroups(self, data, units.Value);
        }

        if (data.SharedData.CommandUnitsButton && hpPlayer.Value.HpValue > 0f)
        {
            if (!Plugin.Instance.Network.Server)
            {
                return;
            }
            
            var toAdd = new List<IdentifierData>();
            foreach (var taggedObject in TagManager.instance.PlayerUnits)
            {
                if (!(tagManager.Value.MeasureDistanceToTaggedObject(taggedObject, self.transform.position) <= self.attractRange))
                {
                    continue;
                }
                
                var unit = taggedObject.GetComponent<PathfindMovementPlayerunit>();
                var followingPlayer = Traverse.Create(unit).Field<bool>("followingPlayer");
                if (!followingPlayer.Value && !units.Value.Contains(unit))
                {
                    toAdd.Add(new IdentifierData(unit.GetComponent<Identifier>()));
                }
            }

            if (toAdd.Count > 0)
            {
                var packet = new CommandAddPacket
                {
                    Player = data.id,
                    Units = toAdd
                };

                Plugin.Instance.Network.Send(packet, true);
            }
        }
        else if (units.Value.Count > 0)
        {
            self.commanding = true;
        }
    }

    private static void HandleCommanding(CommandUnits self, PlayerNetworkData data)
    {
        var hpPlayer = Traverse.Create(self).Field<Hp>("hpPlayer");
        var timeSincePlace = Traverse.Create(self).Field<float>("timeSincePlace");
        var switchedToHold = Traverse.Create(self).Field<bool>("switchedToHold");
        // A group-select key while commanding places the units (vanilla TryToSelectUnits's toggle-off).
        if (data.SharedData.CommandUnitsButton && !data.CommandUnitsButtonLast || GroupKeyPressed(data) ||
            hpPlayer.Value.HpValue <= 0f)
        {
            self.PlaceCommandedUnitsAndCalculateTargetPositions(false);
            timeSincePlace.Value = 0f;
            switchedToHold.Value = false;
        }
        
        if (data.SharedData.CommandUnitsButton && hpPlayer.Value.HpValue > 0f)
        {
            // Maybe need to explicitly handle this by sending a hold position packet?
            timeSincePlace.Value += Time.deltaTime;
            if (timeSincePlace.Value > self.holdToHoldPositionTime && !switchedToHold.Value)
            {
                switchedToHold.Value = true;
                self.MakeUnitsInBufferHoldPosition();
            }
        }
        
        if ((!data.SharedData.CommandUnitsButton && data.CommandUnitsButtonLast) || hpPlayer.Value.HpValue <= 0f)
        {
            self.commanding = false;
            timeSincePlace.Value = 0f;
        }
        
        data.CommandUnitsButtonLast = data.SharedData.CommandUnitsButton;
    }

    private static void PlaceCommandedUnitsAndCalculateTargetPositions(On.CommandUnits.orig_PlaceCommandedUnitsAndCalculateTargetPositions orig, CommandUnits self, bool _smartCommand)
    {
        if (!Plugin.Instance.Network.Server || !self.commanding)
        {
            return;
        }
        
        var units = Traverse.Create(self).Field<List<PathfindMovementPlayerunit>>("playerUnitsCommanding");
        var astarPath = Traverse.Create(self).Field<AstarPath>("astarPath");
        var nearestConstraint = Traverse.Create(self).Field<NNConstraint>("nearestConstraint");
	    for (var i = 0; i < units.Value.Count; i++)
	    {
		    var vector = 
                Quaternion.AngleAxis(360f * i / units.Value.Count, Vector3.up) *
                Vector3.right * self.unitDistanceMoveStep;
            var randomVector = new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f);
            units.Value[i].HomePosition = astarPath.Value.GetNearest(
                self.transform.position + vector + randomVector * self.unitDistanceMoveStep * 0.1f,
                nearestConstraint.Value
            ).position;
	    }
        
	    for (var j = 0; j < self.maxPositioningRepeats; j++)
	    {
		    var flag = false;
		    for (var k = 0; k < units.Value.Count; k++)
		    {
			    for (var l = k + 1; l < units.Value.Count; l++)
                {
                    var difference =
                        units.Value[k].HomePosition -
                        units.Value[l].HomePosition;
                    
                    if (!(difference.sqrMagnitude <= (self.unitDistanceFromEachOther * self.unitDistanceFromEachOther)))
                    {
                        continue;
                    }
                    
                    var vector2 = (units.Value[k].HomePosition - units.Value[l].HomePosition).normalized * self.unitDistanceMoveStep;
                    units.Value[k].HomePosition = astarPath.Value.GetNearest(
                        units.Value[k].HomePosition + vector2, nearestConstraint.Value).position;
                    units.Value[l].HomePosition = astarPath.Value.GetNearest(
                        units.Value[l].HomePosition - vector2, nearestConstraint.Value).position;
                    flag = true;
                }
		    }
            
		    if (!flag)
		    {
			    break;
		    }
	    }

        var unitBuffer = Traverse.Create(self).Field<List<PathfindMovementPlayerunit>>("playerUnitsCommandingBuffer");
        unitBuffer.Value.Clear();
        unitBuffer.Value.AddRange(units.Value);
        
        var id = self.GetComponent<Identifier>();
        var packet = new CommandPlacePacket { Player = id.Id };
        foreach (var unit in units.Value)
        {
            packet.Units.Add(new CommandPlacePacket.UnitData
            {
                Unit = new IdentifierData(unit.GetComponent<Identifier>()),
                Home = unit.HomePosition
            });
        }
        
        Plugin.Instance.Network.Send(packet, true);
    }

    private static void MakeUnitsInBufferHoldPosition(On.CommandUnits.orig_MakeUnitsInBufferHoldPosition orig, CommandUnits self)
    {
        if (!Plugin.Instance.Network.Server)
        {
            return;
        }

        var data = self.GetComponent<PlayerNetworkData>();
        if (data == null)
        {
            return;
        }
        
        var packet = new CommandHoldPositionPacket();
        packet.Player = data.id;
        var unitBuffer = Traverse.Create(self).Field<List<PathfindMovementPlayerunit>>("playerUnitsCommandingBuffer");
        foreach (var unit in unitBuffer.Value)
        {
            packet.Units.Add(
                new CommandHoldPositionPacket.UnitData
                {
                    Unit = new IdentifierData(unit.GetComponent<Identifier>()),
                    Home = unit.HomePosition
                }
            );
        }
        
        Plugin.Instance.Network.Send(packet, true);
    }

    public static void EmitWaypoint(CommandUnits self, bool playSound)
    {
        var audioManager = Traverse.Create(self).Field<ThronefallAudioManager>("audioManager");
        if (playSound)
        {
            var audioSet = Traverse.Create(self).Field<AudioSet>("audioSet");
            audioManager.Value.PlaySoundAsOneShot(
                audioSet.Value.PlaceCommandingUnits,
                0.35f,
                0.9f + Random.value * 0.2f,
                audioManager.Value.mgSFX,
                10
            );
        }
        
        self.dropWaypointFx.Emit(self.drowWaypointParticleCount);
    }
    
    public static void PlaceUnit(CommandUnits self, PathfindMovementPlayerunit unit, Vector3 home)
    {
        self.OnUnitRemove(unit);
        foreach (var autoAttack in unit.GetComponents<AutoAttack>())
        {
            if (autoAttack.GetComponent<Hp>().HpValue > 0f)
            {
                autoAttack.enabled = true;
            }
        }

        unit.HomePosition = home;
        var units = Traverse.Create(self).Field<List<PathfindMovementPlayerunit>>("playerUnitsCommanding");
        units.Value.Remove(unit);
    }

    public static void PlayHoldSound(CommandUnits self)
    {
        var audioManager = Traverse.Create(self).Field<ThronefallAudioManager>("audioManager");
        var audioSet = Traverse.Create(self).Field<AudioSet>("audioSet");
        audioManager.Value.PlaySoundAsOneShot(
            audioSet.Value.HoldPosition,
            0.45f,
            0.9f + Random.value * 0.2f,
            audioManager.Value.mgSFX,
            10
        );
    }

    public static void HoldPosition(PathfindMovementPlayerunit unit, Vector3 home)
    {
        unit.HomePosition = home;
        unit.HoldPosition = true;
    }

    public static void AddUnit(CommandUnits self, PathfindMovementPlayerunit unit)
    {
        var audioManager = Traverse.Create(self).Field<ThronefallAudioManager>("audioManager");
        var audioSet = Traverse.Create(self).Field<AudioSet>("audioSet");
        var units = Traverse.Create(self).Field<List<PathfindMovementPlayerunit>>("playerUnitsCommanding");
        var upgradeManager = Traverse.Create(self).Field<PlayerUpgradeManager>("playerUPgradeManager");
        if (units.Value.Contains(unit))
        {
            return;
        }
        
        audioManager.Value.PlaySoundAsOneShot(
            audioSet.Value.AddedUnitToCommanding,
            0.55f,
            0.7f + units.Value.Count * 0.025f,
            audioManager.Value.mgSFX,
            50
        );
        
        units.Value.Add(unit);
        unit.FollowPlayer(true);
        var componentInChildren = unit.GetComponentInChildren<MaterialFlasherFX>();
        if (componentInChildren)
        {
            componentInChildren.SetSelected(true);
        }
        unit.GetComponent<TaggedObject>().Tags.Add(TagManager.ETag.AUTO_Commanded);

        // Mirror vanilla OnUnitAdd; PlaceUnit calls vanilla OnUnitRemove which scales hp back
        // down by 1/royalProtectionHealthMulti, so skipping this permanently shrinks max hp.
        var royalProtectionEquipped = Traverse.Create(self).Field<bool>("royalProtectionEquipped");
        if (royalProtectionEquipped.Value)
        {
            var royalProtectionHealthMulti = Traverse.Create(self).Field<float>("royalProtectionHealthMulti");
            unit.GetComponent<Hp>().ScaleHp(royalProtectionHealthMulti.Value);
        }

        if (upgradeManager.Value.commander)
        {
             unit.movementSpeed *= self.commanderUnitMoveSpeedMulti;
             return;
        }
        
        foreach (var autoAttack in unit.GetComponents<AutoAttack>())
        {
            autoAttack.enabled = false;
        }
    }
}