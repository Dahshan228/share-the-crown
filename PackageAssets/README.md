# Share the Crown Crossplay — Thronefall Multiplayer (Steam + PC Game Pass)

> **Crossplay PC co-op build** (Steam & PC Game Pass / Xbox App) of [Bwarhness/thronefall_multiplayer](https://github.com/Bwarhness/thronefall_multiplayer) (**ThronefallMultiplayerContinued**), originally created by **Rikhardur Bjarni Einarsson (BadWolf)** in [MunWolf/thronefall_multiplayer](https://github.com/MunWolf/thronefall_multiplayer).
>
> All credit for the original multiplayer mod goes to **BadWolf** (who archived the original in Feb 2024 and invited forks with credit) and **Bwarhness / BiggestBlackest** for the Steam community continuation.

Online co-op for **Thronefall** on **Steam** and **PC Game Pass / Xbox App** (Craaghelm / Unity 6 build). Host or join crossplay lobbies through Steamworks Spacewar P2P networking, mix your own weapon with shared team perks, fight with multi-king perk and boss mechanics fixes, and keep multiplayer saves completely separated from your solo campaigns.

---

## Crossplay Compatibility & Requirements

* **Supported platforms:** **PC (Windows)** — **Steam** (`Thronefall.exe`) and **PC Game Pass / Xbox App** (`thronefall.exe`) play together in the same lobbies. *(Xbox consoles cannot run BepInEx mods.)*
* **Version match required:** Every player in a lobby must run the exact same version (`Share the Crown v1.4.2 (Crossplay)` in the bottom-right of the title screen and `Crossplay Active: Steam + PC Game Pass (AppID 480) · v1.4.2` at the top of the lobby browser).
* **Steam client required on both PCs:** Even Game Pass players just need the free Steam desktop client open and logged in (Steam shows you playing *Spacewar*, `AppID 480`, which connects Steam and Game Pass players seamlessly).
* **Craaghelm DLC:** Base-game maps work for everyone; both host and clients must own the **Craaghelm DLC** to enter Craaghelm DLC maps.
* **Optional Steam-only mode:** In `BepInEx\config\com.badwolf.thronefall_mp.cfg`, setting `UseSpacewarForCrossplay = false` on Steam returns to native Steam `AppID 2239150` (`thronefall_mp_steam_1.4.2`), which disables Game Pass crossplay and requires a restart.

---

## Installation

### Option A — Steam (Thunderstore Mod Manager / r2modman / Gale)
1. Click **Install with Mod Manager** on **`ShareTheCrownCrossplay`** (pulls **`BepInExPack_Thronefall`** automatically).
2. Keep **Steam** running, launch modded **Thronefall** from your mod manager, and check for **`Share the Crown v1.4.2 (Crossplay)`** in the bottom-right of the title screen.

### Option B — PC Game Pass (1-Click Standalone Bundle — Recommended for Xbox App)
Download `ShareTheCrown-v1.4.2-GamePass.zip` from [GitHub Releases](https://github.com/Dahshan228/share-the-crown/releases), extract it **outside** the game folder, close Thronefall, and run **`install.bat`**.

### Option C — Manual Install (Steam or PC Game Pass)
1. Close **Thronefall**.
2. Install **[BepInExPack_Thronefall](https://thunderstore.io/c/thronefall/p/BepInEx/BepInExPack_Thronefall/)**: click **Manual Download**, open the zip, and copy the contents of `BepInExPack\` into your game folder next to `Thronefall.exe` / `thronefall.exe` (e.g. `C:\Program Files (x86)\Steam\steamapps\common\Thronefall` or `C:\XboxGames\Thronefall\Content`).
3. Download **`ShareTheCrownCrossplay`** (**Manual Download**) and copy the contents of `plugins\` into `BepInEx\plugins\` (so `ThronefallMultiplayer\com.badwolf.thronefall_mp.dll` and `com.rlabrecque.steamworks.net.dll` sit inside `BepInEx\plugins\ThronefallMultiplayer\`).

**Uninstall / Disable:** Delete `winhttp.dll` from your Thronefall folder (or launch vanilla).

---

## How Multiplayer & Crossplay Work (Step-by-Step)

1. **Pre-Scene Crossplay Bootstrap (`SteamBootstrap`):** Before `_Boot` initializes Unity scenes, BepInEx loads the plugin, switches `SteamAppId`/`SteamGameId` to `"480"` (Spacewar) by default, patches `SteamAPI.RestartAppIfNecessary` on Steam so Steam does not relaunch back into `2239150`, and initializes `SteamAPI.Init()`. Any temporary `steam_appid.txt` written during initialization is deleted immediately afterward so unmodded Steam launches are unaffected.
2. **Lobby Discovery & P2P Channels (`HostPanel`, `LobbyListPanel`, `Network`):** Hosts advertise a Steam lobby stamped with `name`, `password`, `cheats_enabled`, and `version = thronefall_mp_crossplay_1.4.2`. Joining players filter matching versions, send `ApprovalPacket` every 2 seconds until authenticated, receive `PeerListPacket` (unique `Player.Id` + `SpawnID`), and communicate over 7 typed `SteamNetworkingMessages` P2P channels (`NetworkManagement`, `Player`, `SyncPlayer`, `SyncUnit`, `SyncPositions`, `Resources`, `Game`).
3. **Multiplayer Save Isolation (`SaveSlot`):** When hosting or joining, solo saves are backed up once to `BepInEx\save-backup` and all save paths (`ISaveServices.GetFullSavePath`) redirect to `MP_`-prefixed files (`ThroneSave.sav`, `ThroneSaveCraaghelm.sav`, `<Map>.json`, `EternalTrialsRunSave.json`) inside Xbox `VFS` on Game Pass or `AppData\LocalLow\Grizzly Games\Thronefall` on Steam. `ControlsConfig_v2.json` stays shared, clients are blocked from writing `ThroneSave` files, and dropping `BepInEx\reset-mp-save.flag` before joining wipes MP saves cleanly.
4. **Overworld Sync & Leaderboards (`PacketHandler`, `GameServicesPatch`):** Hosts push map completions (`HostProgressPacket`), unlocked gear (`HostUnlocksPacket`), and saved runs (`HostMatchSavePacket`). Score uploads (`IGameServices.UploadHighscore`) are suppressed in multiplayer and in Steam Spacewar mode.

---

## Perk, Weapon, Mutator & Co-op Mechanics Guide

### 1. Shared Union Perks, Per-Player Weapons & Host-Only Mutators
* **Host unlocks shared for the session (`EquippableIsUnlockedPatch`):** Gear unlocked by the host (`HostUnlocksPacket`) is temporarily selectable by joined clients while in `_LevelSelect`, so everyone can pick from the host's arsenal during that session without keeping offline unlocks.
* **Perks combine across the party (`LoadoutWatcher`, `LevelDataSync`):** Every player picks their own perks in the overworld grid without overwriting teammates' screens. When starting a map, the host equips the **union** of every player's chosen perks (`LoadoutState.PerkPicks`) and syncs the combined team perk set to all peers.
* **Weapons stay strictly per-player (`Equip.Weapons`, `LoadoutStatusStrip`, `LevelStartGatePatch`):** All mapped weapons (including Craaghelm weapons and any `EquippableWeapon` in `allEquippables`) are picked independently per player, shown live in the loadout bottom strip, and gated so Start waits until every player has picked a weapon (`"Waiting for <name> to pick a weapon."`).
* **Mutators are host-only (`LoadoutMutatorLockPatch`):** Joined clients cannot toggle mutator buttons; the host's mutators mirror to clients and apply to host difficulty and `VictoryMutatorBonus`.

### 2. Per-Pawn Weapons, Modifiers & Active Abilities
* **Isolated weapon spawning (`WeaponEquipperPatch`):** Each pawn only keeps the `WeaponEquipper` matching its own `Player.Weapon`; weapon-attached modifiers such as **Light Materials** and **Spell Scroll** initialize under `Pawn.As(pawn, ...)` so they bind to the owning pawn rather than overwriting teammates.
* **Weapon-specific modifiers (`PerkWeaponModifyerPatch`):** Non-weapon perk modifiers apply across every pawn via the shared loadout, while weapon-specific modifiers (`PerkWeaponModifyer`) only apply when that pawn's `Weapon` matches `requiredPerk`.
* **Owner-scoped abilities & projectiles (`CoopPatch`, `PlayerAttackPatch`):**
  * Active weapon attacks, shields (`PlayerShieldMA`, `PlayerShiledExtMA`), `BarrageMA`, and `RepairAura` evaluate against the pawn that owns them (`Pawn.Of`).
  * **Blood Wand (`BloodWandActiveAttEffect`):** Self-slow and HP cost apply only to the king who swung the Blood Wand.
  * **Beam & Bouncing projectiles:** Beam hit slows hit only the targeted pawn (`BeamProjectile.OnHit`), and `BouncingProjectile.ReturnToPlayer` returns to whoever fired it.
  * **Risk Taker:** Scales damage (`PlayerDamageMultiplyer`) based on the attacking pawn's **own HP percentage** (`ManualAttack`, `PlayerBallMovement`, `RidingDamager`).

### 3. Kingdom Upgrades, Temples & Multi-King Buffs
* **Shared `PlayerUpgradeManager` (`CoopPatch`):** Only the local pawn claims the singleton; damage (`PlayerDamageMultiplyer`) and regen (`PlayerHealthRegenerationMultiplyer`) multipliers read/write a shared kingdom value.
* **Royal Forge, Weapon Savvy & Dwarven Tech:** Cooldown and attack-speed multipliers fan out across **every king's pawn** (`Pawn.ForEach`).
* **Assassin's Training (`UpgradeAssassinsTrainingPatch`):** Applies `autoAttackCooldownDurationMulti` and `manualAttackCooldownDurationMulti` across all connected players' `ManualAttack` components.
* **Absolute Order & Tower Order:** Registers attacks from every pawn (`AllPawnAttacks()`), so target-locking (`LockTargetPacket`) by **any** player counts.
* **Temples:** **Temple Blessing** applies its dusk/dawn movement speed multiplier to every king (`PlayerMovement.speed` / `sprintSpeed`), and **Temple Ice & Fire** (`SpawnIceBolt`) fires an ice bolt from every king's position.
* **HP Perks (`PerkHpModifyerPatch`, `HpPatch`) & Lead by Example:** Perk max-HP boosts apply cleanly on all machines at level start; **Lead by Example** (`PerkDamageModifyInPlayerRange`) checks distance to the **nearest king** (`Pawn.Nearest`), so allied units gain the buff near any teammate.

### 4. Mutators, Hazards & Boss Mechanics
* **Moth God (`MutatorMothGod`):** Injects the position and light radius of **every living king** (`Pawn.Alive`) so all teammates provide light against shadow enemies.
* **Thorns / Proximity Hazards (`DamagePlayerWhenEnteringRange`):** Tracks inward movement per `(hazard, pawn)` pair so hazards damage whichever king enters range without blocking or triggering teammates.
* **Bosses:**
  * **Crystal Dragon (`CrystalDragonPhasing`):** Targets the nearest living king (`Pawn.Nearest`) and listens to `OnKillOrKnockout` across every remote king too.
  * **Ghost Queen (`Ghostqueen.SpawnFireBolts`):** Cycles firebolt targets round-robin across all living kings.

### 5. Economy, Buildings, Revives & Dawn Retries
* **Shared Treasury & Economy Perks (`GlobalData`, `EnemySpawnerPatch`, `PlayerInteractionPatch`, `BuildingInteractorPatch`, `TreasuryUIPatch`):**
  * All gold sits in one host-authoritative shared balance mirrored onto the UI; buying/upgrading validates costs on the host.
  * Starting-gold perks (**Loan**, **Royal Mint**) are prevented from multiplying per joined player, **Treasure Hunter** wave bonuses are added once by the host, **Healing Gold** (`Coin` / `EnergyCore`) heals only the king who collected the pickup, free coins magnetize toward the closest king, and dawn harvests attribute to the closest king.
* **Atomic Linked-Wall Builds (`BuildSlotPatch`):** Purchasing any segment of a multi-segment linked wall (`ActivatorUpgradesThis`) as host or client submits a single transaction on `ActivatorBuilding` and upgrades all child segments atomically for one gold deduction.
* **Unit Commanding, Revive & Dawn Retry (`CommandUnitsPatch`, `RevivePanelPatch`, `UnitRespawnerForBuildingsPatch`, `EndscreenRetryHelperPatch`):**
  * Each king commands units and uses army group hotkeys (`Select All Army/Melee/Ranged/Heroes`) independently; unit respawning from buildings runs host-authoritatively.
  * `RevivePanelPatch` locks the revive indicator to your **local** king and hides it whenever you are alive.
  * Retrying from Night 2+ streams the host's in-memory dawn `MatchSave` (`CurrentSave` + `mpSharedBalance`) before restarting so all players (including mid-night joiners) resume the exact buildings, wave, and shared gold while keeping their own chosen weapons.

---

## Issues & Source

* **GitHub / Releases / Issues:** [Dahshan228/share-the-crown](https://github.com/Dahshan228/share-the-crown)
* **Original Mod:** [MunWolf/thronefall_multiplayer](https://github.com/MunWolf/thronefall_multiplayer) (BadWolf)
* **Upstream Continuation:** [Bwarhness/thronefall_multiplayer](https://github.com/Bwarhness/thronefall_multiplayer)

---

## Changelog

See [CHANGELOG.md](./CHANGELOG.md) or the **Changelog** tab on Thunderstore for full release notes from `1.0.0` through `1.4.2`.
