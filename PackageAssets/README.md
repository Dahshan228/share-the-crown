# Share the Crown — Thronefall Multiplayer (Steam + PC Game Pass Crossplay)

> **Crossplay PC co-op build** (Steam & PC Game Pass / Xbox App) of [Bwarhness/thronefall_multiplayer](https://github.com/Bwarhness/thronefall_multiplayer) (**ThronefallMultiplayerContinued**), originally created by **Rikhardur Bjarni Einarsson (BadWolf)** in [MunWolf/thronefall_multiplayer](https://github.com/MunWolf/thronefall_multiplayer).
>
> All credit for the original multiplayer mod goes to **BadWolf** (who archived the original in Feb 2024 and invited forks with credit) and **Bwarhness / BiggestBlackest** for the Steam community continuation.

Online co-op for **Thronefall** on **Steam** and **PC Game Pass / Xbox App** (Craaghelm / Unity 6 build). Host or join crossplay lobbies through Steamworks Spacewar P2P networking, pick your own weapon alongside shared team perks, build walls and defenses together, and keep multiplayer saves isolated from solo campaigns.

---

## Crossplay Compatibility

* **Supported PC versions:** **Steam** (`Thronefall.exe`) and **PC Game Pass / Xbox App** (`thronefall.exe`) play together seamlessly in the same lobbies. *(Xbox console is not supported — PC/Windows only.)*
* **Version match required:** Every player in a lobby must run the exact same version (`v1.4.1 (Crossplay)`, shown in the bottom-right of the main menu and at the top of the Multiplayer lobby browser).
* **DLC maps:** Both host and clients must own the **Craaghelm DLC** to enter Craaghelm maps; base game maps work for everyone.
* **Both players need Steam desktop running:** PC Game Pass players only need the free Steam client open and logged in (Steam shows you in *Spacewar*, AppID `480`, which bridges Steam and Game Pass lobbies).
* **Steam-only native mode (optional):** In `BepInEx\config\com.badwolf.thronefall_mp.cfg`, setting `UseSpacewarForCrossplay = false` on Steam switches back to Thronefall's native Steam AppID (`2239150`) — this disables crossplay with Game Pass players and requires a restart.

---

## Installation

### Option A — Steam (Thunderstore Mod Manager / r2modman / Gale)
1. Click **Install with Mod Manager** on **`ShareTheCrownCrossplay`** (which pulls **`BepInExPack_Thronefall`** automatically).
2. Make sure Steam is running, launch modded **Thronefall** from your mod manager, and check that `Share the Crown v1.4.1 (Crossplay)` appears in the bottom-right of the title screen.

### Option B — PC Game Pass (1-Click Standalone Bundle — Recommended for Xbox App)
Download `ShareTheCrown-v1.4.1-GamePass.zip` from [GitHub Releases](https://github.com/Dahshan228/share-the-crown/releases), extract it outside the game folder, and run **`install.bat`**.

### Option C — Manual Install (Steam or PC Game Pass)
1. Close **Thronefall**.
2. Install **[BepInExPack_Thronefall](https://thunderstore.io/c/thronefall/p/BepInEx/BepInExPack_Thronefall/)**: click **Manual Download**, open the zip, and copy the contents of `BepInExPack\` into your game folder next to `Thronefall.exe` / `thronefall.exe` (e.g. `C:\Program Files (x86)\Steam\steamapps\common\Thronefall` or `C:\XboxGames\Thronefall\Content`).
3. Download **ShareTheCrownCrossplay** (**Manual Download**) and copy the contents of its `plugins\` folder into `BepInEx\plugins\` (so `ThronefallMultiplayer\com.badwolf.thronefall_mp.dll` and `com.rlabrecque.steamworks.net.dll` sit inside `BepInEx\plugins\ThronefallMultiplayer\`).

**Uninstall / Disable:** Delete `winhttp.dll` from your Thronefall folder (or launch unmodded from Steam/mod manager).

---

## How the Multiplayer Works (Step-by-Step)

1. **Startup & Crossplay Steamworks (`SteamBootstrap`):** When BepInEx loads before the title screen, both Steam and PC Game Pass installs switch the process onto Valve's shared **Spacewar (`AppID 480`)** Steamworks context (`SteamBootstrap`) and block Steam's self-restart check (`RestartAppIfNecessary`) without leaving `steam_appid.txt` behind on Steam.
2. **Hosting & Lobby Discovery (`HostPanel`, `LobbyListPanel`, `Network`):** The host creates a Steam lobby tagged with `version = thronefall_mp_crossplay_1.4.1`. Joining players query Spacewar lobbies matching that exact version, optionally prompt for a password, and send an `ApprovalPacket`. Once approved, peers establish direct Steamworks `SteamNetworkingMessages` P2P channels (`NetworkManagement`, `Player`, `SyncPlayer`, `SyncUnit`, `SyncPositions`, `Resources`, `Game`) and the host sends the current `PeerListPacket`.
3. **Multiplayer Save Isolation (`SaveSlot`):** As soon as you host or join, `SaveSlot.Use(true)` backs up existing solo saves once to `BepInEx\save-backup` and switches all game save reads/writes (`ISaveServices.GetFullSavePath`) to `MP_`-prefixed twins (inside Xbox `VFS` on Game Pass or `LocalLow\Grizzly Games\Thronefall\MP_*` on Steam). Keybindings stay shared, and joined clients never overwrite solo or host `ThroneSave` progression. Drop `BepInEx\reset-mp-save.flag` before entering a lobby to reset multiplayer saves cleanly.
4. **Shared Overworld & Loadout Popup (`LevelDataSync`, `LoadoutFrames`):** The host streams unlocked equipment, map completion (`HostProgressPacket`), and in-progress match saves (`HostMatchSavePacket`) across the lobby. On any level pedestal, every player picks **their own weapon** locally while perks combine into a **shared union** (`LevelDataSync`), and only the host's mutators apply. When transitioning into a level, popup frames lock in and close atomically so overworld callbacks cannot wipe merged perks.
5. **Host-Authoritative Simulation (`SyncManager`, `BuildSlotPatch`, `CoopPatch`):** During each day and night wave, **the host is the authority** for enemy spawns, waves, AI pathfinding, HP, day/night transitions, shared treasury gold (`GlobalData.Internal.Balance`), and win/defeat state. Clients send movement, attacks, unit commands, and build requests; linked multi-segment walls (`ActivatorUpgradesThis`) execute as a single host transaction for one gold cost (`BuildSlotPatch`).
6. **Dawn Retry & Return to Overworld (`EndscreenRetryHelperPatch`, `PacketHandler`):** On **Retry Day**, the host streams its in-memory dawn `MatchSave` (`CurrentSave`) before restarting so even clients who joined mid-run resume the exact buildings/wave state while keeping their own chosen weapon. Leaving back to `_LevelSelect` or closing the lobby tears down sync state and restores solo saves cleanly on `_StartMenu`.

---

## Issues & Source

* **GitHub / Releases / Issues:** [Dahshan228/share-the-crown](https://github.com/Dahshan228/share-the-crown)
* **Original Mod:** [MunWolf/thronefall_multiplayer](https://github.com/MunWolf/thronefall_multiplayer) (BadWolf)
* **Upstream Continuation:** [Bwarhness/thronefall_multiplayer](https://github.com/Bwarhness/thronefall_multiplayer)

---

## Changelog

See [CHANGELOG.md](./CHANGELOG.md) or the **Changelog** tab on Thunderstore for full release notes from `1.0.0` through `1.4.1`.
