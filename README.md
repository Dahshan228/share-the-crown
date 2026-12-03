# Share the Crown — Thronefall Multiplayer (PC Game Pass)

> **PC Game Pass / Xbox App co-op port** of [Bwarhness/thronefall_multiplayer](https://github.com/Bwarhness/thronefall_multiplayer) (**ThronefallMultiplayerContinued**), originally created by **Rikhardur Bjarni Einarsson (BadWolf)** in [MunWolf/thronefall_multiplayer](https://github.com/MunWolf/thronefall_multiplayer).
>
> All original credit goes to **BadWolf** (who archived the upstream repo in Feb 2024 and permitted forks with credit) and **Bwarhness / BiggestBlackest** for the Steam community continuation.

**Share the Crown** brings online co-op to the **PC Game Pass / Xbox App** release of *Thronefall* (`1.0.7.0`, Unity `6000.3.x`), including shared loadouts, per-player weapons & perks, host-only mutators, separate multiplayer cloud save isolation, and host-authoritative sync fixes.

> **Important:** This release is built specifically for **PC Game Pass (`XboxSaveServices`, Unity 6, AppID 480)** and is **not compatible with the Steam release**. Both players must use the exact same version (`v1.3.0`).

---

## Features & Changes (v1.3.0 vs upstream v1.2.2)

- **PC Game Pass (Xbox App) support (`1.0.7.0` / Unity 6):**
  - Bundles BepInEx 5 + `LighterPatcher` + `com.rlabrecque.steamworks.net` for UWP/Game Pass installs.
  - Initializes Steamworks P2P via Valve's public **Spacewar (`AppID 480`)** test app (`SteamBootstrap`), keeping Game Pass lobbies isolated via `VersionString`.
  - Isolates multiplayer campaign progress, perk XP, and per-level runs into prefixed `MP_` saves (`SaveSlot`) while leaving settings/keybinds shared and automatically backing up saves to `BepInEx\save-backup` on first MP session. (Drop an empty `BepInEx\reset-mp-save.flag` file to wipe/reset MP saves while keeping solo saves intact.)
- **Per-player weapons & perks + host-only mutators:**
  - Each player keeps their own weapon (all weapons mapped, including Craaghelm DLC items) while sharing the union of selected perks; only the host controls mutators.
  - Fixed overworld loadout wipes when entering levels or navigating the popup stack (`LoadoutFrames.CloseAllPopupFrames` / `LevelDataSync`).
- **Host authority & co-op sync fixes:**
  - Host shares map unlocks, level completions, and saved runs (chunked over `Channel.Game`), and respects New Run vs Continue (`OverwriteCurrentSave`).
  - **Retry Day (Night 2+ / mid-night joiners):** Fixed client `NullReferenceException` when retrying after missing dawn (`EndscreenRetryHelperPatch`), and streams the host's in-memory `CurrentSave` cleanly while preserving each player's own weapon.
  - **Client linked walls & buildings:** Fixed multi-segment walls (`ActivatorUpgradesThis`) sending one packet and charging once per segment—clients now build the entire wall atomically for a single cost.
  - **Combat & UI stability:** Guarded `CommandUnitsPatch` against destroyed unit entries on 1.0.7.0, cleared fake-null player `TaggedObject` entries on transitions, fixed player ID `0` reservation & `GetAllPlayers()` iteration safety, and closed end-of-match/popup frames cleanly on scene change.

---

## Install & Play (Players)

1. Close **Thronefall**.
2. Download the release archive from [GitHub Releases](https://github.com/Dahshan228/share-the-crown/releases) or [Thunderstore](https://thunderstore.io/c/thronefall/) (**Manual Download** — Thunderstore Mod Manager does not auto-manage Xbox App installs).
3. Extract the zip **outside** the game folder, then double-click `install.bat` (or copy the contents of `Content\` into your Thronefall `Content\` folder next to `thronefall.exe`, usually `C:\XboxGames\Thronefall\Content`).
4. Open **Steam** and log in (a free Steam account works; Steam will show you playing *Spacewar* during co-op).
5. Launch **Thronefall** from the Xbox App. Choose **Multiplayer** in the main menu to host or join.

**Uninstall / Disable:** Delete `winhttp.dll` from your `Thronefall\Content` folder.

---

## Building & Testing (Developers)

- **Requirements:** .NET SDK 8/9, PC Game Pass install of Thronefall at `C:\XboxGames\Thronefall\Content` (or pass `-p:ThronefallDir=...`), and `lib\Assembly-CSharp.dll` + `lib\MMHOOK_Assembly-CSharp.dll`.
- **Build:**
  ```powershell
  dotnet build Main\ThronefallMP.csproj -c Release -nologo
  ```
  Output: `bin\Main\Release\netstandard2.1\com.badwolf.thronefall_mp.dll`.
- **Automated Two-Instance Co-op Test:**
  ```powershell
  powershell -NoProfile -File tools\run-two.ps1
  ```
  Launches two Game Pass instances over `127.0.0.1` (`TestDriver`) covering popup mirroring, per-player weapons, union perks, host-only mutators, client linked-wall builds, victory/defeat teardown, back-to-map, and mid-night dawn Retry Day.
- **Thunderstore Package:**
  ```powershell
  tcli build
  ```
  Produces the validated Thunderstore archive in `Packages\` using `thunderstore.toml`.
