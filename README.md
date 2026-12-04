# Share the Crown Crossplay — Thronefall Co-op (Steam + PC Game Pass)

Play **Thronefall** online co-op with friends — including **full crossplay between Steam and PC Game Pass (Xbox App)** in the same lobbies!

> Built on **BadWolf**'s original [Thronefall Multiplayer](https://github.com/MunWolf/thronefall_multiplayer) mod and **Bwarhness / BiggestBlackest**'s [ThronefallMultiplayerContinued](https://github.com/Bwarhness/thronefall_multiplayer) Steam continuation, updated for the Craaghelm build and Steam ↔ PC Game Pass crossplay.

---

## Before You Play

* **PC only:** Works on Windows PC via **Steam** and **PC Game Pass / Xbox App**. *(Xbox consoles cannot run mods.)*
* **Everyone needs the same version:** Check the bottom-right of your title screen — every player must see **`Share the Crown v1.4.2 (Crossplay)`**. *(Thunderstore `1.4.3` includes the same `v1.4.2` mod plugin, so Steam `1.4.3` and Game Pass `v1.4.2` play together with no update needed on Game Pass.)*
* **Keep Steam open on every PC (even Game Pass!):** Game Pass players do **not** need to own Thronefall on Steam — just have the free Steam desktop app open and logged in so lobbies can connect.
  * *Why does Steam say I'm playing "Spacewar"?* That's normal! Both Steam and Game Pass players meet through Spacewar to connect seamlessly across platforms.
* **Craaghelm DLC:** Everyone can play all base-game maps together. To play **Craaghelm DLC** maps, everyone in the lobby needs to own the DLC.

---

## How to Install

### Steam (Easiest — Mod Manager)
1. In **Thunderstore Mod Manager**, **r2modman**, or **Gale**, search **`ShareTheCrownCrossplay`** and click **Install with Mod Manager** *(BepInEx installs automatically)*.
2. Make sure **Steam** is open and logged in, then launch modded **Thronefall**.
3. Confirm **`Share the Crown v1.4.2 (Crossplay)`** appears in the bottom-right corner of the title screen.

### PC Game Pass / Xbox App (1-Click Installer)
1. Close **Thronefall**.
2. Download **`ShareTheCrown-v1.4.2-GamePass.zip`** from [GitHub Releases](https://github.com/Dahshan228/share-the-crown/releases).
3. Extract the zip **outside** your game folder and double-click **`install.bat`**.
4. Keep **Steam** open and logged in, then launch **Thronefall** from the Xbox App.

### Manual Install (Steam or Game Pass)
1. Close **Thronefall**.
2. Install **[BepInExPack_Thronefall](https://thunderstore.io/c/thronefall/p/BepInEx/BepInExPack_Thronefall/)**: click **Manual Download** and copy everything inside `BepInExPack\` into your Thronefall game folder next to `Thronefall.exe` / `thronefall.exe` (usually `C:\Program Files (x86)\Steam\steamapps\common\Thronefall` or `C:\XboxGames\Thronefall\Content`).
3. Download **`ShareTheCrownCrossplay`** (**Manual Download**) and copy the contents of `plugins\` into `BepInEx\plugins\` (so `ThronefallMultiplayer\` sits inside `BepInEx\plugins\`).

**How to Uninstall / Disable:** Delete `winhttp.dll` from your Thronefall folder (or launch vanilla from your mod manager).

---

## How to Host & Join

1. Click **Multiplayer** on the main menu.
2. **To host:** Click **Host**, choose a lobby name, set an optional password and player limit (default 8), toggle **Friends Only** or **Enable Cheats** if you want, and click **Host**.
3. **To join:** Pick your friend's lobby from the list (use **Refresh** or the filter checkboxes if you don't see it) and click **Connect**.
4. **In-game chat:** Press **Enter** to open chat, type your message, and press **Enter** again to send.

---

## How Co-op Works

* **Pick your own weapon, share all perks:** Every player picks their own favorite weapon on the map screen (everyone's picks show along the bottom, and the host waits until the whole squad has picked). Perks chosen by different players **combine together** so everyone gets the whole team's perk setup!
* **Host shares unlocks & picks mutators:** While you're in a friend's lobby, you can use whatever weapons and perks the host has unlocked for that session. The host chooses mutators and starts the night.
* **Shared gold & building together:** All players share one gold treasury. Everyone can build and upgrade towers, economy buildings, and walls — and upgrading any segment of a connected wall upgrades the entire wall cleanly for one gold cost.
* **Every player gets full combat & buff support:**
  * Kingdom upgrades, weapon-speed/cooldown bonuses, and temple blessings apply to **every player**, not just the host.
  * Weapon perks and active effects (like Blood Wand's self-cost, Risk Taker's low-HP damage boost, shields, barrage, and beam/bouncing attacks) work independently for whoever is using them.
  * Nearby unit buffs (like Lead by Example) count around **any** living teammate, shadow-mode lights (Moth God) shine around **every** living king, and bosses target and react to all players.
  * Gold pickups pull toward the nearest player, and gold healing heals whichever player picks it up.
* **Unit commands, revives & Retry Day:** Every player can command units independently, your revive countdown only shows when **you** go down, and clicking **Retry Day** on Night 2+ restarts everyone on that morning with the same buildings, wave, and gold while keeping your own weapons.

---

## Your Solo Save Is Safe

* Multiplayer automatically uses a **separate save slot**, so your single-player campaign progress and solo high scores are never overwritten.
* The first time you join or host a lobby, your solo saves are also backed up once automatically inside `BepInEx\save-backup`.
* Your controls and keybindings stay shared between solo and multiplayer.
* **Want a fresh multiplayer save?** Drop an empty file named `reset-mp-save.flag` inside your `BepInEx` folder before joining or hosting a lobby.

---

## Quick Troubleshooting

* **"Multiplayer" is grayed out or no lobbies show up:** Make sure the **Steam** desktop app is open and logged in before launching Thronefall, and verify every player sees the same version (`v1.4.2 (Crossplay)`) on the title screen.
* **Want Steam-only lobbies without "Spacewar"?** On Steam, open `BepInEx\config\com.badwolf.thronefall_mp.cfg`, set `UseSpacewarForCrossplay = false`, and restart the game. *(Note: This disables crossplay with Game Pass players and only shows lobbies from Steam players using the same setting.)*

---

## Building & Testing (Developers)

- **Requirements:** .NET SDK 8/9, a Thronefall install (`C:\XboxGames\Thronefall\Content` by default, or pass `-p:ThronefallDir="C:\Program Files (x86)\Steam\steamapps\common\Thronefall"`), and `lib\Assembly-CSharp.dll` + `lib\MMHOOK_Assembly-CSharp.dll`.
- **Build:**
  ```powershell
  dotnet build Main\ThronefallMP.csproj -c Release -nologo
  ```
  Output: `bin\Main\Release\netstandard2.1\com.badwolf.thronefall_mp.dll`.
- **Automated Two-Instance Co-op Test:**
  ```powershell
  powershell -NoProfile -File tools\run-two.ps1
  ```
  Pass `-Scenario fake` for the host + fake-client suite.
- **Thunderstore Package:**
  ```powershell
  tcli build
  ```
  Produces the validated Thunderstore archive in `Packages\` using `thunderstore.toml`.
