# Changelog

### 1.3.0 — Share the Crown (PC Game Pass)
* **Thronefall 1.0.7.0 / Unity 6 Game Pass port:** Bundled BepInEx 5 + `LighterPatcher` + `com.rlabrecque.steamworks.net` + `install.bat`, initialized Steamworks via Spacewar (`AppID 480`), and isolated Game Pass multiplayer lobbies under `thronefall_mp_xbox_1.3.0`.
* **Multiplayer save slot isolation (`SaveSlot`):** Prefixes multiplayer progress, perk XP, and per-level runs (`MP_`) inside the Xbox save container while keeping controls/settings shared, creating a one-time backup in `BepInEx\save-backup`, and supporting reset via `BepInEx\reset-mp-save.flag`.
* **Per-player weapons, perks & Craaghelm mapping (`Equip`):** Every player brings their own weapon while sharing the union of selected perks; mutators stay host-only. Mapped all Craaghelm-era weapons, perks, and mutators, and dynamically recognized every `EquippableWeapon` in `LevelDataSync`.
* **Client linked-wall build fix (`BuildSlotPatch`):** Multi-segment walls (`ActivatorUpgradesThis`) now build atomically as a single transaction on the activator slot for one cost instead of firing separate per-segment packets that left partial walls on client purchases.
* **Overworld loadout & popup stack fixes (`LevelDataSync`, `LoadoutFrames`, `SceneTransitionManagerPatch`):** Skips perk overwrites while in level-select scenes (`_LevelSelect` and Craaghelm) and clears the UI popup stack at once after locking in loadouts so closing `Perk Select` never fires `LevelSelectUIFrameHelper.OnShow()` to overwrite merged perks.
* **Retry Day & host-save fixes (`EndscreenRetryHelperPatch`, `PacketHandler`, `LevelDataSync`):** Guarded `RestartLastDay` against `NullReferenceException` for mid-night joiners (`CurrentSave == null`), streamed the host's in-memory `CurrentSave` before `RestartLevelPacket` while keeping each client's own weapon, and respected New Run vs Continue (`OverwriteCurrentSave` / `runComplete`).
* **Stability & safety:** Guarded `CommandUnitsPatch` against destroyed unit entries in 1.0.7.0, cleared fake-null player `TaggedObject` entries during transitions, returned a safe snapshot from `PlayerManager.GetAllPlayers()`, and reserved player ID `0`.
* **Two-instance automated test harness (`tools/run-two.ps1`):** End-to-end verification across two Game Pass instances covering loadout sync, mutators, client linked walls, defeat/victory teardown, back-to-map, and Night 2 dawn retry.

*(Earlier upstream releases `1.0.0` – `1.2.2` by BadWolf and Bwarhness / BiggestBlackest are recorded below.)*

#### 1.2.2 (community update)
* The main menu now shows the mod version in the bottom-right corner, so you can quickly check that both players are on the same build (and the version is also logged clearly at startup).

#### 1.2.1 (community update)
* Fixed the game getting stuck on the night→day transition after defeating a boss.

#### 1.2.0 (community update)
* Fixed walls and activator-gated structures rendering invisible to remote peers; fixed phantom player references after retries.

#### 1.1.9 (community update)
* Fixed Retry Day wiping shared gold; fixed damage-feedback and player-spacing error floods.

#### 1.1.8 (community update)
* Defeat is now host-authoritative so clients cannot trigger bogus instant defeats on load.

#### 1.1.0 – 1.1.7 (community updates)
* Added shared overworld loadout popup, synced host unlocks/progress/saves, army group-select hotkeys, weapon/mutator mappings, and HP/netcode crash fixes.

#### 1.0.6 – 1.0.11 (community updates)
* Updated from BadWolf's 1.0.5 archive to 2024+ Thronefall APIs, synced mutators/bosses/slows/target-locks, Retry Day/Start Over parity, and netcode overhaul.

#### 1.0.0 – 1.0.4 (BadWolf)
* Original Thronefall Multiplayer releases.
