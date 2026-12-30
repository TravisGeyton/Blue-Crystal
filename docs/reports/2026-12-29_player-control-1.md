# Player control, pass 1 (2026-12-29)

## How to play

1. Open the project in Unity and press **Play**. The **Play screen** appears.
2. Pick one of the 11 maps: the open field, Forest, Marsh, Highland, Grassland, Barrens, Cave, Cave:Flooded, Dungeon, Dungeon:Ruin or Dungeon:Crypt.
3. Set a **seed** (or press Random) and a number of **encounters**. PD, Rallies and cooldowns carry over between encounters.
4. Press **PLAY** to control the four PCs while the monsters keep the AI. **WATCH** runs AI vs AI, as before.
5. On a PC's turn the panel under the grid shows:
   - the PC's PD, Rallies, Heroic Opportunities, Speed and conditions;
   - what is left of the turn: **[STANDARD] [MOVE] [SIMPLE]**;
   - every ability, with its action, its cooldown, and why it can't be used right now if it can't.

Then act:

- **Move:** the reachable squares light up. Hover one to see the route and its cost, click to choose it, then **Confirm** (or click it again). You walk through allies but can't stop on one. Difficult terrain costs 2.
- **Combat Maneuver:** move 1 square without provoking opportunity attacks.
- **Stand:** get up from Prone (uses your Move).
- **Abilities:** click one and its valid targets light up. **Hover a target to see the odds**, for example `d20 + 7 AGI +2 (CS: flanking) −2 (Cover) vs AD 26 -> needs 19+ (10%)`. Click the target to attack.
  - **Blast:** follows the pointer; click to place it.
  - **Line:** points at the pointer.
  - **Area Burst:** click the enemy to centre it on.
  - **Self powers:** press **Confirm**.
- **Defend**, **Defiance** (shows its heal or its cooldown), **Heroic Opp.** (once your Standard is used: one more Standard), **Open Door** (step into an adjacent door), **End Turn**.
- **OAs: take / decline** sets whether your PCs take opportunity attacks.
- **Between encounters:** click a PC to spend one of their Rallies (+Rally value), then **Continue**.
- **Camera:** the mouse wheel zooms, dragging pans, Home resets the view. **Esc** or a right-click cancels what you're aiming.

The log on the right scrolls and shows the last 150 lines. The whole log is still written to `Documents\BlueCrystal\CombatLogs\`.

## What was built

The brief asked for one commit per step, and I made six, plus this docs commit:

| step | commit | |
|---|---|---|
| 1. Turn flow | `d648712` | The runner waits for input on a PC's turn. The panel shows the active PC, PD/Rallies/conditions, abilities with cooldown state, and the action economy. New layout: cards on the left, grid and panel in the centre, a scrollable log on the right. |
| 2. Movement | `8f44640` | Move with highlighted squares (cost-aware, through allies, never ending on one), route preview and confirm. Combat Maneuver. Stand. |
| 3. Attacks | `b97bb4a` | Valid targets; hover shows the to-hit with Cover, Concealment and every other modifier; click resolves. Blast side, Line direction and burst centre are the player's choice. The OA take/decline toggle. **Playable from here.** |
| 4. Other actions | `c7390e7` | Defend, Defiance, Heroic Opportunity, Open Door, Rallies between encounters, End Turn. |
| 5. Camera | `0a8c049` | Pan and zoom with the mouse; the map in the flat terrain colours; the grid title shows the map and seed. The right-hand log came with step 1. |
| 6. Play entry | `0029f86` | The Play screen: any of the 11 maps, a seed, the number of encounters; Play or Watch. |

**No new rules.** `CombatRunner.Human` (a `HumanPlayer`) switches a PC's turn to `HumanTurn`. That turn starts exactly like the AI's (injury saves, Stunned, Feared, zones to sustain). It then carries out each command the panel posts with the runner's own code:
- `MoveToward`, with the opportunity-attack hook;
- `StandUp`;
- `ResolveAttack`, after the same provoke, flanking and chokepoint steps as the AI's attacks;
- `UseDefend` and `UseDefiance`.

The panel only reads a read-only API on the runner (`MoveOptions`, `ValidTargets`, `WhyNot`, `PreviewAttack`, …) and posts commands. `PreviewAttack` duplicates the modifier list in `ResolveAttack`, so the two must be changed together; CLAUDE.md says so.

The rules left some UI decisions open. They are in RULES_GAP "Player control 1", P1–P6:
- **Opportunity attacks are a standing toggle.** The runner can't stop in the middle of a move to ask.
- **Heroic Opportunity after the Standard is used.** It buys one more Standard, so spending it earlier would gain nothing.
- **Open Door means entering the door,** as terrain pass 2 ruled.
- **What a 1-square Combat Maneuver may enter:** an adjacent square the PC could step into; difficult terrain needs Speed 2.
- **Rallies between encounters are the player's choice.** The AI never spends them.
- **Still decided by the runner:** teleport squares, the extra targets of "one or two creatures" powers, Charging, free re-rolls, death saves, and a failed Paranoia/Berserk turn.
- **Immediate actions:** PCs have no triggered abilities yet, so there was nothing to prompt.

## Checks

- **AI vs AI is unchanged.** After every step, `sim.ps1 10 42` and `sim.ps1 5 42 reset -biome Dungeon:Crypt` produced combat logs and summary.json identical to the pre-pass baseline (1,240 and 1,801 lines).
- **The command path, headless.** `sim.ps1 … -HumanBot` has a scripted player drive the PCs through `HumanTurn`: moves, Combat Maneuvers, standing, abilities with targets and areas, Defend, Defiance, Heroic Opportunity, doors, and Rallies between encounters. No exceptions, and no refused or looping commands.
  - The bot also logs each attack's preview. 177 of 204 previews matched the real roll exactly.
  - All 27 that didn't match were Skarrix's attacks re-rolled by Memory of the Extyn. The preview shows the roll before any re-roll, so these are expected.
- **The panel itself, batch mode** (`BlueCrystal.Sim.UiSmoke.Main`). It builds the real canvas, presses PLAY on the Play screen, and plays whole runs by pressing the panel's buttons and raising the grid's hover and click events. It checks every command the UI posts against what the bot meant.
  - Result: **753 of 753 matched** over four runs (open field, Dungeon:Crypt, Cave:Flooded, Forest; carry-over, Rallies between fights), the odds shown on 181 attack hovers, no exceptions.
  - The first run found one problem: the panel wasn't hooked to the grid on its first command. That turned out to be the test itself; in the real scene the panel re-hooks every frame.
- **What is NOT verified:** I can't open the Unity window, so nobody has seen this on screen yet. Unchecked:
  - the layout and its proportions;
  - real mouse clicks through the EventSystem and the new Input System module;
  - the pan and zoom feel;
  - typing in the seed field;
  - text that may not fit its button.

  The batch test checks the logic behind every button and cell, not the look. **Please press Play and try a fight;** I expect some layout tuning.
