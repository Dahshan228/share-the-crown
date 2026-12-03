# Share the Crown — Thronefall Multiplayer (PC Game Pass)

> **PC Game Pass / Xbox App co-op port** of [ThronefallMultiplayerContinued](https://github.com/Bwarhness/thronefall_multiplayer) (**Bwarhness / BiggestBlackest**), originally created by **Rikhardur Bjarni Einarsson (BadWolf)** in [MunWolf/thronefall_multiplayer](https://github.com/MunWolf/thronefall_multiplayer).
>
> All credit for the original multiplayer mod goes to **BadWolf** (who archived the original in Feb 2024 and invited forks with credit).

Online co-op for the **PC Game Pass / Xbox App** version of *Thronefall* (`1.0.7.0`, Unity 6). Host or join lobbies through Steam's Spacewar P2P networking, pick your own weapon alongside shared team perks, build walls and defenses together, and keep your multiplayer saves separated from solo campaigns.

---

## Important — PC Game Pass Only (Manual Install)

* **Target build:** **PC Game Pass / Xbox App (`1.0.7.0`) only** — not compatible with the Steam release.
* **Do NOT use "Install with Mod Manager":** Thunderstore Mod Manager / r2modman only manages Steam installs. Click **Manual Download** on Thunderstore (or download from [GitHub Releases](https://github.com/Dahshan228/share-the-crown/releases)) and follow the steps below.
* **Version match required:** Every player in a lobby must run the exact same version (`v1.3.0`, displayed in the bottom-right of the main menu).

---

## Installation & How to Play

1. Close **Thronefall**.
2. Click **Manual Download** and extract the zip to a temporary folder (**not** directly inside the game folder).
3. Double-click **`install.bat`** — or copy everything inside **`Content\`** directly into your Thronefall `Content\` folder next to `thronefall.exe` (usually `C:\XboxGames\Thronefall\Content`).
4. Open **Steam** and log in (any free Steam account works; Steam will show you playing *Spacewar*, which the mod uses for P2P lobbies).
5. Launch **Thronefall** from the Xbox App.
6. Select **Multiplayer** on the main menu (**Host** or **Join**).

**Uninstall / Disable:** Delete `winhttp.dll` from your Thronefall `Content\` folder.

**Multiplayer Saves:** Progress, perk XP, and "continue" runs while in a lobby are isolated under `MP_` save entries in your Xbox save container, leaving solo saves untouched (a backup is saved once to `BepInEx\save-backup`). Drop an empty `BepInEx\reset-mp-save.flag` file before hosting/joining if you ever want to wipe multiplayer saves only.

---

## Issues & Source

* **GitHub / Issues:** [Dahshan228/share-the-crown](https://github.com/Dahshan228/share-the-crown)
* **Original Mod:** [MunWolf/thronefall_multiplayer](https://github.com/MunWolf/thronefall_multiplayer) (BadWolf)
* **Upstream Continuation:** [Bwarhness/thronefall_multiplayer](https://github.com/Bwarhness/thronefall_multiplayer)

---

## Changelog

See [CHANGELOG.md](./CHANGELOG.md) or the **Changelog** tab on Thunderstore for full release notes from `1.0.0` through `1.3.0`.
