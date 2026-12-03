using System.Collections;
using HarmonyLib;
using Steamworks;
using ThronefallMP.Components;
using ThronefallMP.Network;
using ThronefallMP.Network.Packets.Game;
using ThronefallMP.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThronefallMP.Patches;

public static class SceneTransitionManagerPatch
{
    public static string CurrentScene;
    public static bool InLevelSelect;
    
    private static bool _transitionHookEnabled = true;

    public static bool IsLevelSelectScene(string scene, SceneTransitionManager manager = null)
    {
        manager ??= SceneTransitionManager.instance;
        if (manager == null)
        {
            return scene == "_LevelSelect";
        }

        return scene == manager.levelSelectScene || scene == manager.levelSelectSceneCraaghelm;
    }
    
    public static void Apply()
    {
        On.SceneTransitionManager.TransitionToScene += TransitionToScene;
        On.SceneTransitionManager.SceneTransitionAnimation += SceneTransitionAnimation;

        SceneManager.sceneLoaded += OnSceneChanged;
    }

    private static (string to, string from)? _queuedTransition;
    public static void Transition(string to, string from)
    {
        if (SceneTransitionManager.instance.SceneTransitionIsRunning)
        {
            _queuedTransition = (to, from);
        }
        else
        {
            var gameplayScene = Traverse.Create(SceneTransitionManager.instance).Field<string>("comingFromGameplayScene");
            gameplayScene.Value = from;
            _transitionHookEnabled = false;
            SceneTransitionManager.instance.TransitionFromNullToLevel(to);
            _transitionHookEnabled = true;
        }
    }

    private static IEnumerator SceneTransitionAnimation(On.SceneTransitionManager.orig_SceneTransitionAnimation original, SceneTransitionManager self, string scene)
    {
        var value = original(self, scene);
        if (SceneTransitionManager.instance.SceneTransitionIsRunning || !_queuedTransition.HasValue)
        {
            return value;
        }
        
        Transition(_queuedTransition.Value.to, _queuedTransition.Value.from);
        _queuedTransition = null;
        return value;
    }
    
    private static void TransitionToScene(On.SceneTransitionManager.orig_TransitionToScene original, SceneTransitionManager self, string scene)
    {
        if (_transitionHookEnabled && scene != "_StartMenu" && Plugin.Instance.Network.Online)
        {
            var packet = new RequestLevelPacket
            {
                To = scene,
                From = CurrentScene,
                // Carries the presser's fresh-vs-continue choice (RestartLastDay sets false,
                // Start Over sets true) so all peers' save-load passes agree. Only consumed for
                // To==From restarts; normal level entry intentionally ignores it.
                OverwriteSave = MatchSaveLoadHandler.OverwriteCurrentSave
            };
            
            foreach (var item in PerkManager.instance.CurrentlyEquipped)
            {
                packet.Perks.Add(Equip.Convert(item.name));
            }

            // Lock in any overworld loadout edits and clear the frame stack at once before
            // triggering synchronous transitions so neither ResetLoadoutOnCancel, intermediate
            // LevelSelectUIFrameHelper.OnShow(), nor reward coroutines can fire against the next scene.
            LoadoutFrames.LockInPopupLoadouts();
            if (UIFrameManager.instance != null)
            {
                UIFrameManager.instance.CloseAllFrames();
            }

            if (Plugin.Instance.Network.Server)
            {
                var id = new SteamNetworkingIdentity();
                id.SetSteamID(Plugin.Instance.Network.Owner);
                PacketHandler.HandlePacket(id, packet);
            }
            else
            {
                Plugin.Instance.Network.Send(packet);
            }
            return;
        }
        
        CurrentScene = scene;
        InLevelSelect = IsLevelSelectScene(scene, self);
        if (Plugin.Instance.Network.Online)
        {
            // The static mode survives from whatever this machine played last (e.g. Eternal Trials) and would make
            // it run a different kind of match than the host.
            LocalGamestate.SelectedGameMode = LocalGamestate.GameMode.Classic;
        }

        Plugin.Log.LogInfo($"Transitioning '{scene}'");
        foreach (var data in Plugin.Instance.PlayerManager.GetAllPlayerData())
        {
            if (data == null)
            {
                continue;
            }

            // TaggedObject only prunes itself from TagManager via OnDisable, which never fires when a GO
            // is destroyed while inactive. A leftover Player-tagged entry survives as a Unity-fake-null in
            // TagManager.bufferedPlayers into the next scene (phantom players=3), tripping gate/PushPlayer2D
            // floods. RemoveTaggedObject only touches the unit/enemy lists + per-tag dicts and NEVER the
            // bufferedPlayers list (ETag.Player), so we also Remove from bufferedPlayers directly — no
            // fake-null ever enters the next scene.
            if (TagManager.instance != null)
            {
                var buffered = Traverse.Create(TagManager.instance)
                    .Field<System.Collections.Generic.List<TaggedObject>>("bufferedPlayers").Value;
                foreach (var tagged in data.GetComponentsInChildren<TaggedObject>(true))
                {
                    TagManager.instance.RemoveTaggedObject(tagged); // unit/enemy lists + per-tag dicts
                    buffered?.Remove(tagged);                       // the Player list RemoveTaggedObject misses
                }
            }

            Object.Destroy(data.gameObject);
        }

        if (Plugin.Instance.Network.Online && UIFrameManager.instance != null)
        {
            LoadoutFrames.LockInPopupLoadouts();
            UIFrameManager.instance.CloseAllFrames();
        }
        
        original(self, scene);
    }

    private static GameObject _networkRoot;
    private static void OnSceneChanged(Scene scene, LoadSceneMode mode)
    {
        if (InLevelSelect)
        {
            // Repurpose this into something else.
            //InitializeLevelSelectObjects();
        }
        else if (_networkRoot != null)
        {
            Object.Destroy(_networkRoot);
        }
    }

    private static void InitializeLevelSelectObjects()
    {
        _networkRoot = new GameObject("Network")
        {
            transform = { position = new Vector3(26.3f, 0.0f, 19.0f) }
        };
        var flag = Object.Instantiate(GameObject.Find("Levels/Neuland/Unlocked Level"), _networkRoot.transform);
        flag.transform.localPosition = new Vector3(25.0f - 26.3f, 0.05f, 16.4f - 19.0f);
        // TODO: Add interaction component
        
        var panel = Object.Instantiate(GameObject.Find("Levels/Neuland/Quest Counter"), _networkRoot.transform);
        panel.transform.localPosition = new Vector3(25.0f - 26.3f, 11.2f, 16.4f - 19.0f);
        Object.Destroy(panel.transform.Find("Quests Canvas/Focus Panel").gameObject);
        Object.Destroy(panel.transform.Find("Quests Canvas/Background").gameObject);
        
        var text = panel.transform.Find("Quests Canvas/Cant be Played Panel").gameObject;
        text.transform.localPosition = Vector3.zero;
        text.GetComponentInChildren<TextMeshProUGUI>().text = "Multiplayer";
        text.SetActive(false);

        var interactor = flag.AddComponent<MpFlagInteractor>();
        interactor.Indicator = text;
        interactor.InteractionDistance = 3.5f;
        
        var outline = Object.Instantiate(GameObject.Find("Terrain/LevelOutlines/Pathline"), _networkRoot.transform);
        outline.transform.localPosition = new Vector3(0.0f, 0.05f, 0.0f);
        while (outline.transform.childCount > 0)
        {
            Object.DestroyImmediate(outline.transform.GetChild(0).gameObject);
        }
        
        var outlinePoints = new []
        {
            new Vector3(14.5f - 26.3f, 0.0f, 22.8f - 19.0f),
            new Vector3(22.6f - 26.3f, 0.0f, 6.0f - 19.0f),
            new Vector3(30.7f - 26.3f, 0.0f, 10.1f - 19.0f),
            new Vector3(35.34f - 26.3f, 0.0f, 25.1f - 19.0f),
            new Vector3(28.2f - 26.3f, 0.0f, 31.2f - 19.0f)
        };
        
        foreach (var point in outlinePoints)
        {
            var obj = new GameObject();
            obj.transform.parent = outline.transform;
            obj.transform.localPosition = point;
            obj.transform.localScale = new Vector3(0.2f, 0.4f, 0.4f);
        }
        
        var path = outline.GetComponent<PathMesher>();
        path.UpdateMesh();

        var plane = Object.Instantiate(GameObject.Find("Terrain/Planes/Neuland"), _networkRoot.transform);
        plane.transform.localPosition = new Vector3(0.0f, 0.0f, 0.0f);
        plane.transform.localScale = new Vector3(1, 1, 1);
        plane.transform.rotation = Quaternion.Euler(0, 0, 0);
        var mesh = new Mesh
        {
            name = "Network Land",
            vertices = outlinePoints,
            normals = new []
            {
                Vector3.up,
                Vector3.up,
                Vector3.up,
                Vector3.up,
                Vector3.up
            },
            triangles = new[]
            {
                0, 2, 1,
                0, 3, 2,
                0, 4, 3
            }
        };
        
        var filter = plane.GetComponent<MeshFilter>();
        filter.mesh = mesh;
        
        var renderer = plane.GetComponent<MeshRenderer>();
        renderer.material = new Material(renderer.material)
        {
            color = new Color(0.4f, 0.3f, 0.15f)
        };
    }
}