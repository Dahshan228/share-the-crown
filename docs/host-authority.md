# Host authority audit

**Rule:** in a multiplayer session the host is the only source of truth. Anything the game decides from *this machine's*
save, settings or static state must either be sent by the host, or be provably irrelevant to the shared game. A joined
player's own progress is never used and never written while they are in someone else's game.

The bugs that prompted this audit all had the same shape: vanilla code reads something local, each machine reads a
different answer, and the two players end up in different games.

| State | Where vanilla keeps it | How it reaches a joined player | Check |
|---|---|---|---|
| Level beaten / next level unlocked | `LevelData.beatenBest`, set only when the end-screen button is pressed on that machine | Marked on every machine at victory (`MarkBeaten`); `HostProgressPacket` sent on join and every time the host reaches the map; the host's list **replaces** the client's | fake test: "counts as beaten at victory", "received the host's progress" |
| Items unlocked (campaign / XP) | `Equippable.IsUnlocked` | `HostUnlocksPacket` on join, on popup replay, and every time the host reaches the map | fake test: "host unlocks re-sent" |
| Saved run ("Continue" / day N) | `MP_<level>.json`, loaded per machine when the level popup opens (`LevelSelectUIFrameHelper.OnShow`) | `HostMatchSavePacket` (chunked) before every popup open and at level start; "host has none" forces a fresh start on the client | fake test: "saved-run packet matches the host" |
| Perks | `PerkManager.CurrentlyEquipped`, per machine | each player picks their own; host equips the union at level start; synced to all | fake test: union, no duplicates |
| Mutators | same list | host-only: client clicks are ignored, a mutator sent by a client is dropped | fake test: "refused the other player's mutator" |
| Weapons | same list | per-player, pre-filled from the popup | fake test |
| Progress / perk-XP save file | `MP_ThroneSave.sav` | a joined player's write is skipped (`SaveSlot.JoinedPlayerKeepsNoProgress`) | needs a real session: file unchanged after playing |
| Victory / defeat | `LocalGamestate` decides locally | host decides, broadcasts `VictoryPacket` / `ResignPacket`; client never self-declares defeat | fake test (host side) |
| Game mode (Classic vs Eternal Trials) | static `LocalGamestate.SelectedGameMode`, survives from the last thing the machine played | forced to Classic on every multiplayer scene change | none (code only) |
| Gold, health, positions, enemies, day/night | per machine simulation | host simulation + sync packets | existing syncs |
| Respawn banner | `RevivePanel` reads one local `AutoRevive` | hidden unless the local pawn is knocked out | fake test: no banner; real session for the joined side |

## Not shared on purpose (cosmetic, per machine)

Quest completion display, highscores, achievements, tips and tutorial flags, UI settings (screen shake, colour blind,
arachnophobia, UI scale), audio. A joined player's copies of these never feed back into the shared game.

## Known residual risks

- **DLC.** `DlcConfiguration.IsDlcAvailable` differs per machine. If only one player owns an expansion, that player
  can't load its levels. Not handled; both players should own the same content.
- **Joined side on screen.** The scripted test player (`Main/Test/FakeClient.cs`) has no screen, so what a joined player
  actually sees (stuck victory screen, death banner, mutator buttons greyed) is only covered by the guards in the code
  and by real sessions.
- **Retry day** uses each machine's in-memory run from its own last dawn. Both machines save at the same dawns, so they
  match in a normal session, but a player who joined mid-night has no earlier save.
- **Steam lag and drops** are not simulated.

## Adding a feature: checklist

1. Does any code path read a save, `PlayerPrefs`, a static, or a setting to decide something that affects the shared
   match? If yes, the host must send it, or the client must ignore it.
2. Does the client act on a local *button press* to finish something (like the end-screen button that marks a level
   beaten)? Then the other player never presses it: do it when the host declares the event instead.
3. Does it add a packet? Append the id at the end of `PacketId`, register it in `PacketHandler.Handlers` **and**
   `Network.PacketTypes`, and bump `Plugin.VersionString`.
4. Add a check to `Main/Test/TestDriverFake.cs` for the host side, and note the joined-side part here.

## Running the host-side test

Launch the game with `-tfmp-role host -tfmp-scenario fake` (small window; audio muted; saves are never written in this
mode). It hosts, joins a scripted second player over a local socket, and plays three rounds (two victories, one defeat)
with back-to-map pressed by each side. Results go to `BepInEx\tfmp-test-results-host.log`. Normal launches never run any
of this.

Two real copies: `powershell -File tools\run-two.ps1` starts a host and a client copy on this PC, joined over
127.0.0.1, and runs `Main/Test/TestDriver.cs` on both (four rounds: both sides opening, picking, backing out, plus
mid-night dawn Retry Day from the client).
Results go to `BepInEx\tfmp-test-results-host.log` and `-client.log`. Launching `thronefall.exe` a second time goes
through GameLaunchHelper, which hands off to the running copy and exits. The runner uses
`Invoke-CommandInDesktopPackage` to start the exe inside the package directly. Unity's `single-instance=` line in
`thronefall_Data\boot.config` also stops a second copy, so the runner removes it while the copies start and then
restores the file. `-Scenario fake` runs the single-copy test the same way.
