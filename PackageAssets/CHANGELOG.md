# Changelog

### 1.4.3 — Player-Friendly Mod Page & New Icon
* Rewrote the mod page description in plain language for normal players and replaced the mod icon (no gameplay or network changes — still fully crossplay-compatible with `v1.4.2`!).

### 1.4.2 — Documentation & Detailed Mechanics Update
* Added the full step-by-step multiplayer guide and complete perk, weapon, mutator, economy, boss, building, revive, and save-isolation breakdown to the mod description (`README.md`) and updated version metadata to `1.4.2`.

### 1.4.1 — Share the Crown Crossplay (Steam + PC Game Pass)
* **Thunderstore listing & visibility:** Published as **`ShareTheCrownCrossplay`** (replacing the deprecated `ShareTheCrown` listing that carried a stale `1.3.0` rejection flag) so both Steam mod managers and Thunderstore browsing can find and install the mod cleanly.
* **Multiplayer browser status & zero-warning startup (`LobbyListPanelUIConstruction`, `SteamBootstrap`, `GameServicesPatch`):** Added a live `Crossplay Active: Steam + PC Game Pass (AppID 480)` banner at the top of the multiplayer lobby browser and eliminated harmless `HarmonyX` lookup warnings on Xbox Game Pass when probing Steam-only `SteamManager` methods.
* **Automated crossplay assertions (`TestDriver`):** Added runtime assertions verifying AppID `480`, `thronefall_mp_crossplay_1.4.1`, `MP_` save isolation, `SteamAPI.RestartAppIfNecessary` blocking, and zero leftover `steam_appid.txt`.

### 1.4.0 — Share the Crown (Steam + PC Game Pass Crossplay)
* **Steam <-> PC Game Pass crossplay (`SteamBootstrap`, `Plugin`):** Runs both Steam and PC Game Pass players under Steamworks Spacewar (`AppID 480`) and unified lobby version `thronefall_mp_crossplay_1.4.0` by default, with `[BepInProcess]` supporting both `Thronefall.exe` and `thronefall.exe`.
* **Steam startup & restart protection (`SteamBootstrap`):** Guards `SteamAPI.RestartAppIfNecessary` cleanly so Steam installs do not relaunch back to native AppID `2239150`, cleans up temporary `steam_appid.txt` files created by the bootstrapper so unmodded vanilla Steam launches stay untouched, and adds a `[Network] UseSpacewarForCrossplay` config toggle (enabled by default).
* **Cross-platform save isolation (`SaveSlot`, `LocalLink`):** Discovers concrete `ISaveServices` implementations at runtime instead of hardcoding `XboxSaveServices`, preserves directory prefixes returned by Steam's filesystem save paths when applying `MP_` prefixes, and implements file-based backup/reset alongside Xbox `VFS`.
* **Cross-platform leaderboard guard (`GameServicesPatch`):** Suppresses `IGameServices.UploadHighscore` (and legacy `SteamManager.UploadHighscore`) while in multiplayer or when running Steam under Spacewar `AppID 480`.
* **Menu UI badge & fallback (`UIManager`):** Shows `Share the Crown v1.4.0 (Crossplay)` / `(Steam)` on the title screen and keeps pre-Craaghelm menu lookup fallbacks.

### 1.3.1 — Share the Crown (PC Game Pass)
* **Thunderstore packaging fix:** Removed bundled `BepInExPack` / executable files from the Thunderstore zip and declared `BepInEx-BepInExPack_Thronefall-5.4.2100` as a dependency, shipping only `plugins/ThronefallMultiplayer/` (`com.badwolf.thronefall_mp.dll` and `com.rlabrecque.steamworks.net.dll`). Updated version stamp to `1.3.1` (`thronefall_mp_xbox_1.3.1`).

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
