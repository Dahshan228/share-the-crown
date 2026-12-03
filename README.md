# Share the Crown Crossplay — Thronefall Multiplayer (Steam + PC Game Pass)

> **Crossplay PC co-op build** (Steam & PC Game Pass / Xbox App) of [Bwarhness/thronefall_multiplayer](https://github.com/Bwarhness/thronefall_multiplayer) (**ThronefallMultiplayerContinued**), originally created by **Rikhardur Bjarni Einarsson (BadWolf)** in [MunWolf/thronefall_multiplayer](https://github.com/MunWolf/thronefall_multiplayer).
>
> All original credit goes to **BadWolf** (who archived the upstream repo in Feb 2024 and permitted forks with credit) and **Bwarhness / BiggestBlackest** for the Steam community continuation.

**Share the Crown Crossplay** brings online co-op to **Thronefall** on **Steam** (`Thronefall.exe`) and **PC Game Pass / Xbox App** (`thronefall.exe`) in the **same lobbies** (Craaghelm / Unity `6000.3.x`), with per-player weapons, shared union perks, host-only mutators, multi-king perk/boss fixes, isolated cross-platform multiplayer saves, and host-authoritative simulation.

> **Important:**
> - **PC (Windows) Steam ↔ PC Game Pass only** (Xbox consoles cannot run BepInEx).
> - Every player must run the exact same version (`Share the Crown v1.4.2 (Crossplay)`) and have the **Steam desktop client** running and logged in.
> - Both host and clients must own the **Craaghelm DLC** to play Craaghelm DLC maps; base-game maps work for everyone.

---

## How Multiplayer & Crossplay Work (Step-by-Step)

1. **Boot & Crossplay Bootstrap ([SteamBootstrap.cs](Main/SteamBootstrap.cs), [Plugin.cs](Main/Plugin.cs)):** Before `_Boot` initializes Unity scenes, BepInEx loads the plugin (`Thronefall.exe` and `thronefall.exe`). By default (`UseSpacewarForCrossplay = true`), both Steam and PC Game Pass initialize Steamworks on Valve's shared **Spacewar (`AppID 480`)**, blocking `SteamAPI.RestartAppIfNecessary` on Steam so it never forces `2239150`, cleaning up any temporary `steam_appid.txt` file, and advertising `version = thronefall_mp_crossplay_1.4.2`. *(Setting `UseSpacewarForCrossplay = false` on Steam returns to native `AppID 2239150` / `thronefall_mp_steam_1.4.2` and disconnects from Game Pass lobbies.)*
2. **Lobby Discovery & P2P Handshake ([HostPanel.cs](Main/UI/Panels/HostPanel.cs), [LobbyListPanel.cs](Main/UI/Panels/LobbyListPanel.cs), [Network.cs](Main/Network/Network.cs), [PacketHandler.cs](Main/Network/PacketHandler.cs)):** Hosts create Steam lobbies tagged with `name`, `password`, `cheats_enabled`, and `version`. Clients filter matching `version` strings, pass `ApprovalPacket`, receive `PeerListPacket` (`Player.Id` + `SpawnID`), and sync across 7 typed `SteamNetworkingMessages` channels (`NetworkManagement`, `Player`, `SyncPlayer`, `SyncUnit`, `SyncPositions`, `Resources`, `Game`).
3. **Cross-Platform Save Isolation ([SaveSlot.cs](Main/SaveSlot.cs)):** Hosting or joining activates `SaveSlot.Use(true)`, creating a one-time backup in `BepInEx\save-backup` and dynamically patching all concrete `ISaveServices` implementations via `AccessTools.GetTypesFromAssembly` (`XboxSaveServices` VFS on Game Pass and `%USERPROFILE%\AppData\LocalLow\Grizzly Games\Thronefall` on Steam) to prefix save files with `MP_` while keeping `ControlsConfig_v2.json` shared. Client `ThroneSave` writes are blocked cleanly, and `BepInEx\reset-mp-save.flag` resets MP saves without touching solo saves. Score uploads (`IGameServices.UploadHighscore`) are suppressed in multiplayer and Steam Spacewar mode ([GameServicesPatch.cs](Main/Patches/GameServicesPatch.cs)).

---

## Complete Perk, Weapon, Mutator & Co-op Mechanics Guide

### 1. Loadout Lobby: Union Perks, Per-Player Weapons & Host Mutators
- **Session-shared host unlocks ([EquippableIsUnlockedPatch.cs](Main/Patches/EquippableIsUnlockedPatch.cs)):** Host unlocks (`HostUnlocksPacket`) become selectable for joined clients inside `_LevelSelect` for that session only.
- **Shared union perks ([LoadoutWatcher.cs](Main/Components/LoadoutWatcher.cs), [LevelDataSync.cs](Main/Network/Sync/LevelDataSync.cs)):** Players toggle perks locally without wiping teammates' grids. At level start, the host equips the **union** of all connected players' `LoadoutState.PerkPicks` and broadcasts the merged set to every peer; overworld frame cleanup ([LoadoutFrames.cs](Main/UI/LoadoutFrames.cs), [SceneTransitionManagerPatch.cs](Main/Patches/SceneTransitionManagerPatch.cs)) locks popups and closes the stack at once so `LevelSelectUIFrameHelper.OnShow()` never wipes merged perks.
- **Per-player weapons ([Equip.cs](Main/Equip.cs), [LoadoutStatusStrip.cs](Main/UI/LoadoutStatusStrip.cs), [LevelStartGatePatch.cs](Main/Patches/LevelStartGatePatch.cs)):** All known and dynamically detected `EquippableWeapon` items (including Craaghelm weapons) are picked per player, shown live on the bottom strip, and gated so Start waits until every player has a weapon.
- **Host-only mutators ([LoadoutMutatorLockPatch.cs](Main/Patches/LoadoutMutatorLockPatch.cs)):** Joined clients cannot click mutator toggles, client selection packets strip `EquippableMutation`, and only the host's mutators mirror to peers and drive difficulty / `VictoryMutatorBonus`.

### 2. Per-Pawn Weapons, Modifiers & Active Abilities
- **Scoped pawn singletons ([Pawn.cs](Main/Pawn.cs)):** `Pawn.Enter` / `Pawn.Exit` / `Pawn.As` temporarily point `PlayerMovement.instance` and `PlayerInteraction.instance` at a specific king's pawn whenever owner-specific code runs.
- **Weapon equippers & weapon perks ([WeaponEquipperPatch.cs](Main/Patches/WeaponEquipperPatch.cs), [PerkWeaponModifyerPatch.cs](Main/Patches/PerkWeaponModifyerPatch.cs)):** Each pawn destroys non-matching `WeaponEquipper` objects, equips its own `Player.Weapon` inside `Pawn.As(pawn, ...)` so startup modifiers (**Light Materials**, **Spell Scroll**) bind to that pawn, and applies `PerkWeaponModifyer`s only when `pawn.Player?.Weapon == equipment` (while shared non-weapon perks apply to every pawn).
- **Scoped abilities, Blood Wand, Projectiles & Risk Taker ([CoopPatch.cs](Main/Patches/CoopPatch.cs), [PlayerAttackPatch.cs](Main/Patches/PlayerAttackPatch.cs)):** `PlayerShieldMA`, `PlayerShiledExtMA`, `BarrageMA`, and `RepairAura` scope to `Pawn.Of(__instance)`; **Blood Wand** self-slow/HP cost scopes to `_attacker`; **Beam** hit slows and **Bouncing** projectile returns scope to hit/firing pawn; and **Risk Taker** scales damage off the attacking king's own `HpPercentage`.

### 3. Kingdom Upgrades, Temples & Multi-King Buffs
- **Shared `PlayerUpgradeManager` ([CoopPatch.cs](Main/Patches/CoopPatch.cs)):** Only the local pawn claims `PlayerUpgradeManager.instance`; damage and health-regeneration multipliers read/write shared kingdom fields.
- **Royal Forge, Weapon Savvy, Dwarven Tech & Assassin's Training ([CoopPatch.cs](Main/Patches/CoopPatch.cs), [UpgradeAssassinsTrainingPatch.cs](Main/Patches/UpgradeAssassinsTrainingPatch.cs)):** Fan out (`Pawn.ForEach`) or iterate all `PlayerManager.GetAllPlayers()` pawns so attack damage, cooldown, and speed bonuses apply to every king.
- **Absolute Order & Tower Order:** Collects `ManualAttack` components across every pawn (`AllPawnAttacks()`), so target-locking (`LockTargetPacket`) by any player triggers the bonus.
- **Temples, HP Perks & Lead by Example ([CoopPatch.cs](Main/Patches/CoopPatch.cs), [PerkHpModifyerPatch.cs](Main/Patches/PerkHpModifyerPatch.cs)):** **Temple Blessing** scales dusk/dawn movement speed on every pawn; **Temple Ice & Fire** spawns an ice bolt per king; **PerkHpModifyer** allows client startup max-HP scaling under `HpPatch.AllowHealthChangeOnClient`; and **Lead by Example** evaluates distance to the nearest pawn (`Pawn.Nearest`).

### 4. Mutators, Hazards & Bosses
- **Moth God ([CoopPatch.cs](Main/Patches/CoopPatch.cs)):** Injects every living king's position and radius (`kingRadiusSqr`) into `MutatorMothGod.RefreshEnemyStates` so all teammates illuminate shadow enemies.
- **Thorns / Range Hazards:** Tracks inward movement per `(hazardInstanceId, pawn.id)` independently for every pawn.
- **Bosses:** `CrystalDragonPhasing` tracks `Pawn.Nearest` and subscribes `OnPlayerKilled` to every king's `Hp`; `Ghostqueen.SpawnFireBolts` cycles bolts round-robin across all living kings.

### 5. Economy, Linked Buildings, Revives & Dawn Retries
- **Shared treasury & economy perks ([EnemySpawnerPatch.cs](Main/Patches/EnemySpawnerPatch.cs), [PlayerInteractionPatch.cs](Main/Patches/PlayerInteractionPatch.cs), [BuildingInteractorPatch.cs](Main/Patches/BuildingInteractorPatch.cs), [TreasuryUIPatch.cs](Main/Patches/TreasuryUIPatch.cs), [DayNightCyclePatch.cs](Main/Patches/DayNightCyclePatch.cs)):** `GlobalData.Internal.Balance` is host-authoritative and mirrored onto local UIs; **Loan** and **Royal Mint** do not multiply per peer; **Treasure Hunter** pays once on the host; **Healing Gold** heals the pawn collecting each `Coin`/`EnergyCore`; and pickups/dawn harvests magnetize toward the closest pawn.
- **Atomic linked walls ([BuildSlotPatch.cs](Main/Patches/BuildSlotPatch.cs)):** Multi-segment walls (`ActivatorUpgradesThis`) purchased from a client send one request on `ActivatorBuilding` and upgrade all dependent segments together on the host for a single cost.
- **Revive panel, commands & dawn retries ([RevivePanelPatch.cs](Main/Patches/RevivePanelPatch.cs), [CommandUnitsPatch.cs](Main/Patches/CommandUnitsPatch.cs), [EndscreenRetryHelperPatch.cs](Main/Patches/EndscreenRetryHelperPatch.cs)):** Revive banners bind strictly to `LocalPlayer.Data` and hide while alive; unit commanding and group-select hotkeys sync per pawn with host-authoritative respawns; Night 2+ Retry Day streams the host's in-memory `CurrentSave` + `mpSharedBalance` while preserving each player's own weapon.

---

## Install & Play

### Steam (Mod Manager or Manual)
- **Mod Manager (r2modman / Gale / Thunderstore):** Search **`ShareTheCrownCrossplay`** and click **Install with Mod Manager** (`BepInExPack_Thronefall` installs automatically). Keep **Steam** running and launch modded.
- **Manual:** Install `BepInExPack_Thronefall` into your Steam Thronefall folder (`Thronefall_Data`'s parent folder), then copy `plugins\ThronefallMultiplayer\*` from the Thunderstore archive into `BepInEx\plugins\ThronefallMultiplayer\`.

### PC Game Pass / Xbox App
1. Close **Thronefall**.
2. Download `ShareTheCrown-v1.4.2-GamePass.zip` from [GitHub Releases](https://github.com/Dahshan228/share-the-crown/releases) (or combine `BepInExPack_Thronefall` + `ShareTheCrownCrossplay` manually).
3. Extract the zip **outside** the game folder and run `install.bat` (or copy `Content\` into `C:\XboxGames\Thronefall\Content`).
4. Open **Steam** and log in, launch **Thronefall** from the Xbox App, verify `Share the Crown v1.4.2 (Crossplay)` in the bottom-right, and open **Multiplayer**.

**Uninstall / Disable:** Delete `winhttp.dll` from your Thronefall folder.

---

## Building & Testing (Developers)

- **Requirements:** .NET SDK 8/9, Thronefall install (`C:\XboxGames\Thronefall\Content` by default, or pass `-p:ThronefallDir="C:\Program Files (x86)\Steam\steamapps\common\Thronefall"`), and `lib\Assembly-CSharp.dll` + `lib\MMHOOK_Assembly-CSharp.dll`.
- **Build:**
  ```powershell
  dotnet build Main\ThronefallMP.csproj -c Release -nologo
  ```
  Output: `bin\Main\Release\netstandard2.1\com.badwolf.thronefall_mp.dll`.
- **Automated Two-Instance Co-op Test:**
  ```powershell
  powershell -NoProfile -File tools\run-two.ps1
  ```
  Launches two instances (`TestDriver`) covering crossplay bootstrap checks, popup mirroring, per-player weapons, union perks, host-only mutators, client linked-wall builds, victory/defeat teardown, back-to-map, and mid-night dawn Retry Day. Pass `-Scenario fake` for the host+`FakeClient` suite.
- **Thunderstore Package:**
  ```powershell
  tcli build
  ```
  Produces the validated Thunderstore archive in `Packages\` using `thunderstore.toml`.
