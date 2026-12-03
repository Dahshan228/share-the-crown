using System.Collections.Generic;
using System.Linq;
using Steamworks;
using ThronefallMP.Components;
using ThronefallMP.Utils;
using TMPro;
using UnityEngine;

namespace ThronefallMP.Network;

public class PlayerManager
{
    public delegate void PlayerDelegate(Player player);

    public event PlayerDelegate OnPlayerAdded;
    public event PlayerDelegate OnPlayerInstantiated;
    public event PlayerDelegate OnPlayerRemoved;
    public event PlayerDelegate OnPlayerPingUpdated;
    
    public class Player
    {
        private uint _ping;
        
        public ushort Id;
        public CSteamID SteamID;
        public byte SpawnID;
        public GameObject Object;
        public PlayerNetworkData Data;
        public readonly PlayerNetworkData.Shared Shared = new();
        public CharacterController Controller;
        public Equipment Weapon = Equipment.LongBow;

        public uint Ping
        {
            get => _ping;
            set
            {
                _ping = value;
                Plugin.Instance.PlayerManager.OnPlayerPingUpdated?.Invoke(this);
            }
        }
        
        public Vector3 SpawnLocation => Helpers.GetSpawnLocation(Plugin.Instance.PlayerManager.SpawnLocation, SpawnID);
    }

    private ushort _localId;
    public ushort LocalId
    {
        get => _localId;
        set
        {
            _localId = value;
            Plugin.Log.LogInfoFiltered("Network", $"Local player set to {value}");
        }
    }

    public Player LocalPlayer => _players.TryGetValue(LocalId, out var value) ? value : null;
    
    private Dictionary<int, Player> _players = new();
    private Dictionary<CSteamID, Player> _steamToPlayer = new();
    private GameObject _playerContainer;
    private GameObject _playerPrefab;

    private Vector3 _spawn;

    public Vector3 SpawnLocation
    {
        get => _spawn;
        set
        {
            _spawn = value;
            foreach (var pair in _players)
            {
                if (pair.Value.Object != null)
                {
                    pair.Value.Object.transform.position = Helpers.GetSpawnLocation(
                        _spawn,
                        pair.Value.SpawnID
                    );
                }
            }
        }
    }
    
    public ushort GenerateID()
    {
        ushort id;
        // 0 means "not assigned yet" on the client, so never hand it out.
        do { id = (ushort)Random.Range(1, ushort.MaxValue); }
        while (_players.ContainsKey(id));
        return id;
    }
    
    public Player CreateOrGet(CSteamID steamId, ushort id)
    {
        if (!_players.TryGetValue(id, out var player))
        {
            Plugin.Log.LogInfo($"Creating player {steamId}:{id}");
            player = new Player
            {
                Id = id,
                SteamID = steamId
            };
        
            _players[id] = player;
            _steamToPlayer[steamId] = player;
            OnPlayerAdded?.Invoke(player);
        }
        else
        {
            Plugin.Log.LogInfo($"Updating Player {steamId}:{id}");
        }

        return player;
    }

    public void Remove(int player)
    {
        if (!_players.ContainsKey(player))
        {
            return;
        }
        
        // TODO: Add a smoke poof effect when a player is destroyed.
        var data = _players[player];
        OnPlayerRemoved?.Invoke(data);
        Plugin.Log.LogInfo($"Destroying player {data.SteamID}:{player}");
        DestroyPawn(data.Object);
        if (_steamToPlayer.TryGetValue(data.SteamID, out var mapped) && mapped == data)
        {
            _steamToPlayer.Remove(data.SteamID);
        }

        _players.Remove(player);
        
        // TODO: Update spawn ids.
    }

    public bool InstantiatePlayer(Player player, Vector3 position)
    {
        if (_playerPrefab == null)
        {
            return false;
        }

        if (player.Object != null)
        {
            DestroyPawn(player.Object);
        }
        
        Plugin.Log.LogInfo($"Instantiating player {player.SteamID}:{player.Id} at {Helpers.GetSpawnLocation(_spawn, player.SpawnID)}");
        player.Object = Object.Instantiate(_playerPrefab, _playerContainer.transform);
        player.Controller = player.Object.GetComponent<CharacterController>();
        player.Data = player.Object.GetComponent<PlayerNetworkData>();
        player.Data.Player = player;
        player.Data.SharedData = player.Shared;
        player.Data.id = player.Id;
        
        var identifier = player.Object.GetComponent<Identifier>();
        identifier.SetIdentity(IdentifierType.Player, player.Id);
        player.Object.transform.position = position;
        player.Object.SetActive(true);

        // Vanilla reaches "the king" through singletons claimed in Awake, which networked pawns skip or race
        // for. Bind them to the local pawn; code acting for another pawn scopes them (see Pawn).
        if (player.Id == LocalId)
        {
            var movement = player.Object.GetComponent<PlayerMovement>();
            if (movement != null)
            {
                PlayerMovement.instance = movement;
            }

            var interaction = player.Object.GetComponent<PlayerInteraction>();
            if (interaction != null)
            {
                PlayerInteraction.instance = interaction;
            }

            var upgrades = player.Object.GetComponentInChildren<PlayerUpgradeManager>(true);
            if (upgrades != null)
            {
                PlayerUpgradeManager.instance = upgrades;
            }
        }

        var label = new GameObject($"player_{player.Id}_label");
        label.SetActive(false);
        label.AddComponent<TextMeshPro>();
        var follower = label.AddComponent<PlayerLabelFollower>();
        follower.TargetPlayer = player.Id;
        label.SetActive(true);
        OnPlayerInstantiated?.Invoke(player);
        return true;
    }

    // The game's own player list (used by Royal Forge health, temples, castle HP upgrades) never forgets a pawn,
    // so a pawn destroyed mid-level (someone left) would throw there. Unregister it first.
    private static void DestroyPawn(GameObject pawn)
    {
        if (pawn == null)
        {
            return;
        }

        var movement = pawn.GetComponent<PlayerMovement>();
        if (movement != null && global::PlayerManager.Instance != null)
        {
            global::PlayerManager.UnregisterPlayer(movement);
        }

        Object.Destroy(pawn);
    }

    public Player Get(int id)
    {
        return _players.TryGetValue(id, out var player) ? player : null;
    }

    public Player Get(CSteamID id)
    {
        return _steamToPlayer.TryGetValue(id, out var player) ? player : null;
    }

    public IEnumerable<Player> GetAllPlayers()
    {
        return _players.Values.ToList(); // snapshot: callers may add or remove players while iterating
    }

    public IEnumerable<PlayerNetworkData> GetAllPlayerData()
    {
        return _players.Select(p => p.Value.Data);
    }

    public void SetPrefab(GameObject prefab)
    {
        if (_playerPrefab != null)
        {
            Object.Destroy(_playerPrefab);
            _playerPrefab = null;
        }

        if (prefab == null)
        {
            return;
        }
        
        _playerContainer = prefab.transform.parent.gameObject;
        _playerPrefab = Helpers.InstantiateDisabled(prefab, Plugin.Instance.transform, worldPositionStays: true);
        
        var data = _playerPrefab.AddComponent<PlayerNetworkData>();
        data.id = 0;
        _playerPrefab.AddComponent<Identifier>();
        
        
        Plugin.Log.LogInfo("Initialized player prefab");

        SpawnLocation = prefab.transform.position;
        foreach (var player in _players)
        {
            InstantiatePlayer(player.Value, player.Value.SpawnLocation);
        }
    }

    public void Clear()
    {
        foreach (var pair in _players)
        {
            DestroyPawn(pair.Value.Object);
        }
        
        _players.Clear();
        _steamToPlayer.Clear();
    }
}