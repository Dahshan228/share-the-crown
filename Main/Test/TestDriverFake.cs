using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ThronefallMP.Network;
using ThronefallMP.Network.Packets.Administration;
using ThronefallMP.Network.Packets.Game;
using ThronefallMP.UI;
using UnityEngine;

namespace ThronefallMP.Test;

// Single-instance scenario: the real game is the host, a scripted second player (FakeClient) joins it.
// Checks the host's side of a two-player session. What the joined player sees on screen is not covered.
public partial class TestDriver
{
    private FakeClient _fake;

    private IEnumerator Pumped(IEnumerator inner)
    {
        // Recursively pump even through nested coroutines (Until / Wait), since Unity runs a
        // yielded IEnumerator to completion before returning to the outer MoveNext().
        while (inner.MoveNext())
        {
            if (inner.Current is IEnumerator nested)
            {
                yield return Pumped(nested);
            }
            else
            {
                _fake?.Pump();
                yield return inner.Current;
            }
        }
    }

    private IEnumerator RunFake()
    {
        SaveSlot.Use(multiplayer: true);
        Plugin.CallbackOnLoad("_LevelSelect", false, () => Net.Host(Network.Network.LocalLobby, null));
        SceneTransitionManager.instance.TransitionFromNullToLevelSelect();
        yield return Until("host reached the overworld", () => InOverworld && Net.Online && Net.Server);

        _fake = new FakeClient();
        var connected = false;
        for (var i = 0; i < 20 && !connected; ++i)
        {
            connected = _fake.Connect();
            if (!connected) { yield return Wait(1f); }
        }

        Check("fake player connected to the host socket", connected);
        var elapsed = 0f;
        var nextApproval = 0f;
        while (!(_fake.GotPeerList && AllPawnsPresent) && elapsed < 60f)
        {
            // Same handshake a real client does: resend approval until the host answers.
            if (elapsed >= nextApproval)
            {
                _fake.Send(new ApprovalPacket { Password = "" });
                nextApproval = elapsed + 2f;
            }

            _fake.Pump();
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        Check("host accepted the second player", _fake.GotPeerList && AllPawnsPresent, $"players={PlayerCount}");
        Check("saves are in the multiplayer slot", SaveSlot.Multiplayer);

        yield return Pumped(ChunkedRunCheck());
        yield return Pumped(FakeCycle(1, clientBack: true, defeat: false, Equipment.HeavyArmor, Equipment.ArcherySkills));
        yield return Pumped(FakeCycle(2, clientBack: false, defeat: false, Equipment.ArcherySkills, Equipment.HeavyArmor));
        yield return Pumped(FakeCycle(3, clientBack: true, defeat: true, Equipment.MeleeDamage, Equipment.RangedDamage, levelUp: true));
        yield return Pumped(FakeCycle(4, clientBack: false, defeat: true, Equipment.HeavyArmor, Equipment.RangedDamage, levelUp: true, restart: true));
        yield return Pumped(RetryDawnCheck());

        // The second player leaves: the host must carry on alone without errors.
        _fake.Close();
        yield return Until("host noticed the second player leaving", () => PlayerCount == 1, 20f);
        Check("host still online after the player left", Net.Online && Net.Server);

        Log($"DONE passes={_passes} fails={_fails}");
        yield return Wait(3f);
        Application.Quit();
    }

    // A saved run bigger than one string on the wire (64 KB) must arrive whole, in order.
    private IEnumerator ChunkedRunCheck()
    {
        const string fakeLevel = "TestLevelX";
        var text = string.Concat(Enumerable.Range(0, 70000).Select(i => (char)('a' + i % 26)));
        var saves = Thronefall.SaveServices.SaveServicesLocator.Instance;
        saves.WriteAllText(saves.GetFullSavePath(fakeLevel + ".json"), text);
        _fake.MatchSaves.Clear();
        PacketHandler.SendHostMatchSave(fakeLevel);
        yield return Until("[chunked run] all parts arrived",
            () => _fake.MatchSaves.Count(m => m.Level == fakeLevel) >= 4, 15f);
        var parts = _fake.MatchSaves.Where(m => m.Level == fakeLevel).OrderBy(m => m.Part).ToList();
        Check("[chunked run] 70000 characters sent as 4 parts", parts.Count == 4 && parts.All(m => m.Parts == 4),
            $"parts={parts.Count}");
        Check("[chunked run] parts reassemble to the exact original", string.Concat(parts.Select(m => m.Text)) == text);
        _fake.MatchSaves.Clear();
    }

    private static bool LevelRunExists(string level)
    {
        var saves = Thronefall.SaveServices.SaveServicesLocator.Instance;
        return saves.Exists(saves.GetFullSavePath(level + ".json"));
    }

    private IEnumerator FakeCycle(int n, bool clientBack, bool defeat, Equipment hostPerk, Equipment clientPerk,
        bool levelUp = false, bool restart = false)
    {
        var tag = $"[fake cycle {n}]";
        var mutator = Equipment.Turtle;
        var fakeWeapon = Equipment.LightSpear;

        yield return Until($"{tag} overworld idle", () => InOverworld && !LoadoutFrames.PopupOpen && AllPawnsPresent, 90f);
        yield return Wait(3f);
        Check($"{tag} no end screen left in the overworld", !EndFrameUp());
        Check($"{tag} no UI frame stuck open", UIFrameManager.instance.ActiveFrame == null,
            UIFrameManager.instance.ActiveFrame != null ? UIFrameManager.instance.ActiveFrame.name : "");

        // The second player opens the loadout popup for the level, the host's popup must follow.
        _fake.MatchSaves.Clear();
        _fake.Send(new LoadoutOpenPacket { Scene = Level });
        yield return Until($"{tag} host popup opened by the other player", () => LoadoutFrames.PopupOpen, 30f);
        yield return Until($"{tag} host sent its saved run to the other player",
            () => _fake.MatchSaves.Any(m => m.Level == Level), 15f);
        var hostHasRun = LevelRunExists(Level);
        var sentRun = _fake.MatchSaves.Where(m => m.Level == Level).ToList();
        Check($"{tag} saved-run packet matches the host ({(hostHasRun ? "run exists" : "no run")})",
            hostHasRun ? sentRun.Count > 0 && sentRun[0].Parts > 0 && sentRun.Sum(m => m.Text.Length) > 0
                       : sentRun.Count > 0 && sentRun[0].Parts == 0);
        yield return Wait(1f);

        // The second player picks a perk, a weapon, and tries to smuggle in a mutator.
        _fake.Send(new LoadoutSelectionPacket { PlayerId = _fake.PlayerId, Selection = new List<Equipment> { clientPerk, mutator } });
        _fake.Send(new LoadoutWeaponPacket { PlayerId = _fake.PlayerId, Weapon = fakeWeapon });
        PerkManager.SetEquipped(Equip.Convert(Equipment.LongBow), true);
        PerkManager.SetEquipped(Equip.Convert(hostPerk), true);
        PerkManager.SetEquipped(Equip.Convert(mutator), true);
        yield return Wait(3f);

        var picks = LoadoutState.PerkPicks.TryGetValue(_fake.PlayerId, out var got) ? got : new List<Equipment>();
        Check($"{tag} host recorded the other player's perk", picks.Contains(clientPerk));
        Check($"{tag} host refused the other player's mutator", !picks.Contains(mutator));
        Check($"{tag} host recorded the other player's weapon",
            LoadoutState.WeaponPicks.TryGetValue(_fake.PlayerId, out var weapon) && weapon == fakeWeapon);

        // Host starts the level.
        _fake.LevelSyncs.Clear();
        SceneTransitionManager.instance.TransitionFromLevelSelectToLevel(Level);
        yield return Until($"{tag} match loaded", () => InMatch, 120f);
        yield return Until($"{tag} both pawns in the match", () => AllPawnsPresent, 60f);
        yield return Until($"{tag} other player told to load the level",
            () => _fake.LevelSyncs.Any(l => l.Level == Level), 30f);
        _fake.BadHpPackets = 0;
        yield return Wait(4f);

        var sync = _fake.LevelSyncs.LastOrDefault(l => l.Level == Level);
        Check($"{tag} sync carries the host's perk", sync != null && sync.Perks.Contains(hostPerk));
        Check($"{tag} sync carries the other player's perk", sync != null && sync.Perks.Contains(clientPerk));
        Check($"{tag} sync carries the host's mutator", sync != null && sync.Perks.Contains(mutator));
        Check($"{tag} no duplicate perks in the sync", sync != null && sync.Perks.Distinct().Count() == sync.Perks.Count);
        Check($"{tag} other player keeps their own weapon",
            sync != null && sync.PlayerData.Any(p => p.PlayerId == _fake.PlayerId && p.Weapon == fakeWeapon));
        Check($"{tag} host equipped the union", Has(hostPerk) && Has(clientPerk) && Has(mutator));

        // Level start health: nobody is told they are dead, no banner on the host.
        var bannerSeen = false;
        var hostDead = false;
        for (var t = 0f; t < 15f; t += Time.unscaledDeltaTime)
        {
            var hp = LocalHp;
            if (hp != null && hp.KnockedOut) { hostDead = true; }
            if (ReviveBannerUp() && hp != null && !hp.KnockedOut) { bannerSeen = true; }
            yield return null;
        }

        Check($"{tag} no 'dead' health sent to the other player at level start", _fake.BadHpPackets == 0, $"count={_fake.BadHpPackets}");
        Check($"{tag} host pawn not knocked out", !hostDead);
        Check($"{tag} no 'you died' banner on the host", !bannerSeen);

        // End of match.
        var before = defeat ? _fake.Resigns : _fake.Victories;
        if (defeat)
        {
            Net.Send(new ResignPacket());
            LocalGamestate.Instance.SetState(LocalGamestate.State.AfterMatchDefeat);
        }
        else
        {
            Net.Send(new VictoryPacket(), true);
        }

        yield return Wait(1f);
        Check($"{tag} level counts as beaten on the host at victory, before any button is pressed",
            defeat || LevelProgressManager.instance.GetLevelInfoFromSceneName(Level).Beaten);
        yield return Until($"{tag} other player told the match ended",
            () => (defeat ? _fake.Resigns : _fake.Victories) > before, 20f);
        yield return Until($"{tag} host end screen shown", EndFrameUp, 25f);
        yield return Wait(4f);

        if (levelUp)
        {
            // The XP "Level Up" screen opens on top of the end screen and keeps it visible underneath.
            UIFrameManager.ShowLevelUpReward();
            yield return Wait(2f);
        }

        if (restart)
        {
            // "Retry day": the host presses it; every other player is closed by the transition, not by a button.
            SceneTransitionManager.instance.RestartCurrentLevel();
            yield return Wait(4f);
            yield return Until($"{tag} day restarted", () => InMatch, 120f);
            yield return Until($"{tag} both pawns back", () => AllPawnsPresent, 60f);
            yield return Wait(8f);
            Check($"{tag} defeat/victory screen gone after the restart", !EndFrameUp());
            Check($"{tag} no UI frame stuck after the restart", UIFrameManager.instance.ActiveFrame == null,
                UIFrameManager.instance.ActiveFrame != null ? UIFrameManager.instance.ActiveFrame.name : "");
            Check($"{tag} restarted match is running", LocalGamestate.Instance.CurrentState == LocalGamestate.State.InMatch);
            yield break;
        }

        // Back to the map, pressed by either side.
        var cycleStartUnlocks = _fake.UnlockPackets;
        _fake.LevelSyncs.Clear();
        if (clientBack)
        {
            _fake.Send(new RequestLevelPacket { To = "_LevelSelect", From = Level });
        }
        else
        {
            SceneTransitionManager.instance.TransitionFromEndScreenToLevelSelect();
        }

        yield return Until($"{tag} host back on the map", () => InOverworld && AllPawnsPresent, 90f);
        yield return Until($"{tag} other player told to go back to the map",
            () => _fake.LevelSyncs.Any(l => l.Level == "_LevelSelect"), 30f);
        yield return Wait(10f);
        Check($"{tag} host unlocks re-sent when back on the map", _fake.UnlockPackets > cycleStartUnlocks);
        if (!defeat)
        {
            Check($"{tag} other player received the host's progress with the beaten level",
                _fake.LastProgress != null && _fake.LastProgress.BeatenLevels.Contains(Level));
        }

        Check($"{tag} host end screen gone after back to map", !EndFrameUp());
        Check($"{tag} host has no UI frame stuck after back to map", UIFrameManager.instance.ActiveFrame == null,
            UIFrameManager.instance.ActiveFrame != null ? UIFrameManager.instance.ActiveFrame.name : "");
        Check($"{tag} still two players connected", Net.Online && AllPawnsPresent);
    }

    // Retry Day after dawn when the latest checkpoint lives only in host RAM (or the disk save is
    // stale) must stream the host's in-memory CurrentSave to peers, preserve the dawn loadout, and
    // ignore rogue perks from the pressing client.
    private IEnumerator RetryDawnCheck()
    {
        const string tag = "[retry dawn]";
        yield return Until($"{tag} match ready", () => InMatch && AllPawnsPresent, 60f);

        Traverse.Create(EnemySpawner.instance).Field<int>("wavenumber").Value = 1;
        MatchSaveLoadHandler.OverwriteCurrentSave = true;
        Traverse.Create(FindObjectOfType<LocalMatchSaveLoad>()).Method("Save").GetValue();
        yield return null;

        var save = MatchSaveLoadHandler.CurrentSave;
        Check($"{tag} dawn save created on host", save != null);
        if (save == null)
        {
            yield break;
        }

        save.highestScoreThisRun = 4242;
        save.ConvertObjectDataToStrings();
        var saves = Thronefall.SaveServices.SaveServicesLocator.Instance;
        saves.WriteAllText(saves.GetFullSavePath(Level + ".json"), "{\"highestScoreThisRun\":999}");

        _fake.MatchSaves.Clear();
        Net.Send(new ResignPacket());
        LocalGamestate.Instance.SetState(LocalGamestate.State.AfterMatchDefeat);
        yield return Until($"{tag} defeat screen shown", EndFrameUp, 25f);
        yield return Wait(2f);

        _fake.Send(new RequestLevelPacket
        {
            To = Level,
            From = Level,
            OverwriteSave = false,
            Perks = new List<Equipment> { Equipment.CastleFortifications }
        });

        yield return Until($"{tag} host sent in-memory dawn save chunks",
            () => _fake.MatchSaves.Any(m => m.Level == Level && m.Parts > 0 &&
                  _fake.MatchSaves.Count(x => x.Level == Level) >= m.Parts), 20f);
        var parts = _fake.MatchSaves.Where(m => m.Level == Level && m.Parts > 0).OrderBy(m => m.Part).ToList();
        var json = string.Concat(parts.Select(m => m.Text));
        Check($"{tag} wire save carries host in-memory dawn score", json.Contains("\"highestScoreThisRun\":4242"));

        yield return Until($"{tag} host reloaded into restarted day",
            () => InMatch && LocalGamestate.Instance.CurrentState == LocalGamestate.State.InMatch && AllPawnsPresent, 120f);
        yield return Wait(4f);
        Check($"{tag} defeat screen gone after dawn retry", !EndFrameUp());
        Check($"{tag} no UI frame stuck after dawn retry", UIFrameManager.instance.ActiveFrame == null,
            UIFrameManager.instance.ActiveFrame != null ? UIFrameManager.instance.ActiveFrame.name : "");
        Check($"{tag} OverwriteCurrentSave cleared for dawn load", !MatchSaveLoadHandler.OverwriteCurrentSave);
        Check($"{tag} host resumed its in-memory dawn save",
            MatchSaveLoadHandler.CurrentSave != null && MatchSaveLoadHandler.CurrentSave.highestScoreThisRun == 4242);
        Check($"{tag} host resumed wave from dawn save",
            EnemySpawner.instance != null && EnemySpawner.instance.Wavenumber == 1);
        Check($"{tag} host kept dawn loadout instead of client perks",
            Has(Equipment.HeavyArmor) && Has(Equipment.RangedDamage) && Has(Equipment.Turtle) &&
            !Has(Equipment.CastleFortifications));
    }
}
