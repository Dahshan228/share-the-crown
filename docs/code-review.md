# Code review notes

A review of the mod's own code (`Main/`, about 16,000 lines), done after real two-player sessions kept finding bugs that
tests of the host side alone could not see. This records what was read, what was found, and what was **not** covered, so
the next review starts from here instead of from zero.

## How it was done

- Read in full: the networking core (`Network.cs`, `PacketHandler.cs`, `Buffer.cs`, `BaseSync`/`BaseTargetSync`/`SyncManager`,
  `PlayerManager`), the join / loadout / level-start / victory / defeat / back-to-map flow, save and progress handling,
  and every packet's `CanHandle` and `ShouldPropagate`.
- Searched the whole tree for known bug patterns: `?.` on Unity objects, `First()/Max()` on possibly-empty sequences,
  unguarded `Parse`, swallowed exceptions, `Find*` calls in hot paths, static state that survives a session, event
  subscriptions without unsubscribes.
- Decompiled the game's assembly and searched it for every place it decides something from this machine's local state
  (see `host-authority.md`).
- Every fix that can be exercised on the host side has a check in the scripted test (`Main/Test/TestDriverFake.cs`).
  The test was also run with a fix switched off to confirm the check fails without it.

## Found and fixed

| Problem | Effect | Fixed |
|---|---|---|
| Level progress only registered on the machine whose player pressed the end-screen button | joined player could not open the next level | progress marked on every machine at victory, host's list mirrored |
| Each machine loaded its own saved run when a level popup opened | host and joined player could start different games | host's run is sent first |
| Host's unlock list sent only on join | items unlocked by winning never reached the joined player | re-sent each time the host reaches the map |
| Network buffer grew by one doubling at most | any large message crashed the sender | grows until it fits |
| Victory/defeat screen left visible under the "Level Up" screen when the host closed all menus | joined player stuck on the old screen over the map or the restarted day | `CloseAllFramesPatch` |
| Host accepted mutators from other players' loadout picks | a client could add a mutator to the run | dropped unless from the host |
| Enemies chased a pawn the mod had just destroyed during a level change | hundreds of errors per restart | `EnemyChaseGuardPatch` |
| A "missing" player pawn was broadcast as destroyed | receivers applied huge damage to their live pawn | not sent; ignored on receipt |
| "You died" banner read the wrong pawn | banner stuck while alive | banner hidden unless the local pawn is knocked out |
| `PlayerManager.Remove` unmapped a newer player with the same Steam id | reconnecting before the old entry timed out could orphan the new player | only removes its own mapping |
| Inverted, never-assigned player-cap check in `OnSessionRequest` | dead code that would reject joins if ever enabled | removed (the lobby limit enforces the cap) |
| `int.Parse` of the Players field | hosting threw on an empty or non-numeric value | `TryParse` with a default |
| Any player could send `VictoryPacket` | a client could end the match | only the host's is accepted |
| `go?.GetComponent<T>()` on possibly-destroyed units in four command handlers | one dead unit dropped the rest of a command | Unity null check |
| `BaseSync.Reset` left the non-per-peer state behind | stale "last sent" across sessions | cleared |

## Known issues, not fixed

- **Trust model.** Most packets are accepted from any joined player without checking who they claim to be about
  (teleport, day/night, position and health syncs, loadout `PlayerId`). Fine for friends in a password-protected lobby,
  not for strangers. Fixing it properly means validating the sender against the player a packet refers to, and the
  host relay re-sends a packet even if its handler rejected it.
- **Expansion content** that only one player owns cannot be loaded by the other.
- **Retry day** uses each machine's own last-dawn data; a player who joined mid-night has no earlier save.
- **`GetAllPlayers()`** returns a lazy view of the live dictionary. Removing a player while iterating it throws; no
  current caller does, but it is a trap.
- **Player ids** are random `ushort`s and can in principle collide with `0`, which the client uses for "not assigned yet".
- **Steam message ordering** across channels is not guaranteed; the code relies on same-channel ordering where it matters.
- **Spawn ids** only ever increase, so the spawn offset drifts after many rejoins.

## Not reviewed in depth

Read for bug patterns only, not line by line: `CommandUnitsPatch`, `EnemySpawnerPatch`, `BuildSlotPatch`,
`PositionSync`/`InputSync` (client prediction), the UI panels and controls, `Half.cs`. These are the next place to look,
and the place a real second-screen session is most likely to turn something up.

## What can only be seen in a real session

What the joined player's screen shows: menus and banners, the mutator buttons being inert, and that player's save file
staying unchanged. The scripted test player has no screen.

---

## Resolved later in Share the Crown (v1.3.0)

- **Retry day (`RestartLastDay`) for mid-night / missing-save peers:** Fixed via `EndscreenRetryHelperPatch` (guards `CurrentSave == null`), `LevelDataSync` streaming the host's in-memory `CurrentSave` before `RestartLevelPacket`, and `PacketHandler.HandleHostMatchSave` preserving the local player's weapon (`Equip.SetLocalWeapon`).
- **Linked wall builds on clients (`ActivatorUpgradesThis`):** `BuildSlotPatch` now skips dependent child segments when networking and upgrades children atomically with their activator for one single cost.
- **Overworld loadout overwrite & popup stack teardown:** `LevelDataSync` skips perk sync while in level-select scenes, and `LoadoutFrames.CloseAllPopupFrames` clears the frame stack via `CloseAllFrames()` after locking in `ResetLoadoutOnCancel` so `LevelSelectUIFrameHelper.OnShow()` does not wipe merged perks.
- **`GetAllPlayers()` & Player ID `0`:** `PlayerManager.GetAllPlayers()` now returns a snapshot list, and `GenerateID()` starts at `1`.
