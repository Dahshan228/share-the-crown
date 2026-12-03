# Share the Crown — Thronefall Multiplayer (Steam + PC Game Pass Crossplay)

> **Crossplay PC co-op build** (Steam & PC Game Pass / Xbox App) of [Bwarhness/thronefall_multiplayer](https://github.com/Bwarhness/thronefall_multiplayer) (**ThronefallMultiplayerContinued**), originally created by **Rikhardur Bjarni Einarsson (BadWolf)** in [MunWolf/thronefall_multiplayer](https://github.com/MunWolf/thronefall_multiplayer).
>
> All original credit goes to **BadWolf** (who archived the upstream repo in Feb 2024 and permitted forks with credit) and **Bwarhness / BiggestBlackest** for the Steam community continuation.

**Share the Crown** brings crossplay online co-op to **Thronefall** on **Steam** and **PC Game Pass / Xbox App** (Craaghelm / Unity `6000.3.x`), including shared loadouts, per-player weapons & perks, host-only mutators, cross-platform multiplayer save isolation, and host-authoritative sync fixes.

> **Important:** Every player in the lobby (Steam or PC Game Pass) must run the exact same version (`v1.4.1 (Crossplay)`) and have the **Steam desktop client** running and logged in. Host and clients both need the **Craaghelm DLC** to play Craaghelm DLC maps; base game maps work for everyone.

---

## Features & Changes (v1.4.1)

- **Steam ↔ PC Game Pass Crossplay (`SteamBootstrap`, `SaveSlot`, `GameServicesPatch`):**
  - Connects Steam (`Thronefall.exe`) and PC Game Pass (`thronefall.exe`) players together via Valve's **Spacewar (`AppID 480`)** P2P networking (`thronefall_mp_crossplay_1.4.1`) with an optional `UseSpacewarForCrossplay` config toggle in `BepInEx\config\com.badwolf.thronefall_mp.cfg`.
  - Guards `SteamAPI.RestartAppIfNecessary` on Steam so it never forces a relaunch back to native AppID `2239150`, avoids leaving persistent `steam_appid.txt` files on Steam, and suppresses leaderboard uploads (`IGameServices.UploadHighscore`) in multiplayer or Spacewar mode.
  - Dynamically patches every concrete `ISaveServices` implementation (`XboxSaveServices` VFS on Game Pass and file-based save services in `%USERPROFILE%\AppData\LocalLow\Grizzly Games\Thronefall` on Steam), isolating multiplayer saves with an `MP_` filename prefix while keeping settings/keybinds shared and automatically backing up saves to `BepInEx\save-backup` on first MP session. (Drop an empty `BepInEx\reset-mp-save.flag` file before hosting/joining to reset MP saves while keeping solo saves intact.)
- **Per-player weapons & perks + host-only mutators:**
  - Each player keeps their own weapon (all weapons mapped, including Craaghelm DLC items) while sharing the union of selected perks; only the host controls mutators.
  - Fixed overworld loadout wipes when entering levels or navigating the popup stack (`LoadoutFrames.CloseAllPopupFrames` / `LevelDataSync`).
- **Host authority & co-op sync fixes:**
  - Host shares map unlocks, level completions, and saved runs (chunked over `Channel.Game`), and respects New Run vs Continue (`OverwriteCurrentSave`).
  - **Retry Day (Night 2+ / mid-night joiners):** Fixed client `NullReferenceException` when retrying after missing dawn (`EndscreenRetryHelperPatch`), and streams the host's in-memory `CurrentSave` cleanly while preserving each player's own weapon.
  - **Client linked walls & buildings:** Fixed multi-segment walls (`ActivatorUpgradesThis`) sending one packet and charging once per segment—clients now build the entire wall atomically for a single cost.
  - **Combat & UI stability:** Guarded `CommandUnitsPatch` against destroyed unit entries, cleared fake-null player `TaggedObject` entries on transitions, fixed player ID `0` reservation & `GetAllPlayers()` iteration safety, and closed end-of-match/popup frames cleanly on scene change.

---

## How the Multiplayer Works (Step-by-Step)

1. **Boot & Steamworks Crossplay Bridge (`SteamBootstrap`):** Before `_Boot` initializes Unity scenes, BepInEx loads the plugin. By default (`UseSpacewarForCrossplay = true`), both Steam and PC Game Pass initialize Steamworks on Valve's shared **Spacewar (`AppID 480`)** so players on different storefronts share one matchmaking pool, while guarding Steam's `RestartAppIfNecessary` against forcing `2239150`.
2. **Lobby Matchmaking & Handshake (`HostPanel`, `LobbyListPanel`, `Network`):** Hosts publish a Steam lobby tagged with `version = thronefall_mp_crossplay_1.4.0` (plus password & cheat flags). Clients filter lobbies on that exact version string, connect over Steamworks `SteamNetworkingMessages` across 7 typed channels, authenticate via `ApprovalPacket`, and spawn synchronized player pawns from `PeerListPacket`.
3. **Cross-Platform Save Isolation (`SaveSlot`):** Joining or hosting activates `SaveSlot.Use(true)`, writing a one-time solo backup to `BepInEx\save-backup` and redirecting `ISaveServices.GetFullSavePath` to `MP_`-prefixed save files (inside Xbox `VFS` on Game Pass or `AppData\LocalLow\Grizzly Games\Thronefall` on Steam). Client `ThroneSave` writes are blocked so joined players borrow host progression without modifying their own solo save.
4. **Overworld & Loadout Negotiation (`LevelDataSync`, `LoadoutFrames`, `PacketHandler`):** Hosts push map progress (`HostProgressPacket`), unlocks (`HostUnlocksPacket`), and saved mid-run state (`HostMatchSavePacket`). When opening a level pedestal, players independently select weapons (`LoadoutWeaponPacket`) while perks merge cleanly across players (`LoadoutSelectionPacket`), mutators stay host-only, and popup teardown closes frames in one pass before transitioning.
5. **Host-Authoritative Simulation (`SyncManager`, `BuildSlotPatch`, `CoopPatch`):** The host simulates waves, spawns, AI pathfinding, HP, day/night transitions, win/defeat states, and the shared gold pool (`GlobalData.Internal.Balance`). Clients stream inputs/positions/commands back and send build requests (`BuildOrUpgradePacket`), with linked wall segments (`ActivatorUpgradesThis`) applied atomically by the host as one transaction.
6. **Dawn Retry & Clean Teardown (`EndscreenRetryHelperPatch`, `SceneTransitionManagerPatch`):** On Retry Day, the host broadcasts its in-memory `CurrentSave` before restarting so clients who missed dawn resume the exact buildings and wave number with their own chosen weapon intact. Leaving back to the title menu clears lobbies and restores solo saves (`SaveSlot.Use(false)`).

---

## Install & Play (Players)

### Steam (Mod Manager or Manual)
- **Mod Manager (r2modman / Gale / Thunderstore):** Install **`ShareTheCrownCrossplay`** (automatically pulls `BepInExPack_Thronefall`), keep Steam running, and click **Play modded**.
- **Manual:** Install `BepInExPack_Thronefall` into your Steam Thronefall folder (`Thronefall_Data`'s parent folder), then drop `plugins\ThronefallMultiplayer\*` from the Thunderstore zip into `BepInEx\plugins\ThronefallMultiplayer\`.

### PC Game Pass / Xbox App
1. Close **Thronefall**.
2. Download `ShareTheCrown-v1.4.1-GamePass.zip` from [GitHub Releases](https://github.com/Dahshan228/share-the-crown/releases) (or use `BepInExPack_Thronefall` + **ShareTheCrownCrossplay** **Manual Download** from Thunderstore).
3. Extract the zip **outside** the game folder, then double-click `install.bat` (or copy the contents of `Content\` into `C:\XboxGames\Thronefall\Content`).
4. Open **Steam** and log in (a free account works; Steam shows you playing *Spacewar*).
5. Launch **Thronefall** from the Xbox App, verify `Share the Crown v1.4.1 (Crossplay)` in the bottom-right, and choose **Multiplayer** to host or join.

**Uninstall / Disable:** Delete `winhttp.dll` from your Thronefall folder.

---

## Building & Testing (Developers)

- **Requirements:** .NET SDK 8/9, Thronefall install (`C:\XboxGames\Thronefall\Content` by default, or pass `-p:ThronefallDir="C:\Program Files (x86)\Steam\steamapps\common\Thronefall"`), and `lib\Assembly-CSharp.dll` + `lib\MMHOOK_Assembly-CSharp.dll`.
- **Build:**
  ```powershell
  dotnet build Main\ThronefallMP.csproj -c Release -nologo
  ```
  Output: `bin\Main\Release\netstandard2.1\com.badwolf.thronefall_mp.dll`.
- **Automated Two-Instance Co-op Test (PC Game Pass host/client):**
  ```powershell
  powershell -NoProfile -File tools\run-two.ps1
  ```
  Launches two instances over real Spacewar / `127.0.0.1` (`TestDriver`) covering popup mirroring, per-player weapons, union perks, host-only mutators, client linked-wall builds, victory/defeat teardown, back-to-map, and mid-night dawn Retry Day. Pass `-Scenario fake` for the host+`FakeClient` suite.
- **Thunderstore Package:**
  ```powershell
  tcli build
  ```
  Produces the validated Thunderstore archive in `Packages\` using `thunderstore.toml`.
