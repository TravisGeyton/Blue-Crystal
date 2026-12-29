# Reset mode — 2026-12-28

Commit `c6aaf2d` (pushed `b36361b..c6aaf2d`).

## What changed

- `.\sim.ps1 <count> <seed> 1` (Headless `-resetBetweenEncounters`; default off): before every encounter the
  party is rebuilt from its PcDefs — full PD, Rallies and Life Points, cooldowns clear, no injuries, Heroic
  Opportunities restored, dead PCs back. Off = the carry-over run, unchanged: seed 42, 10 encounters gave a
  combat log identical to the pass 8c run. summary.json records `"mode"`.
- summary.json `encounters[].stats`, per creature per encounter: damage dealt and taken (PD actually removed,
  no overkill), Rallies spent, attack rolls and hits (also vs standing targets), ability uses.

## Runs

`sim.ps1 20 42` and `20 7`, each in both modes. Carry-over stops when the party is wiped — seed 42 after 3
encounters, seed 7 after 4 — so 47 fights in all, not 80.

| | Carry-over (7 fights) | Reset (40 fights) |
|---|---|---|
| Win rate | 5 of 7 = **71 %** (seed 42 2/3, seed 7 3/4) | 39 of 40 = **98 %** (seed 42 19/20, seed 7 20/20) |
| Mean rounds | 9.7 | 8.0 |
| PC PD lost per fight, % of party max | 80 % | 60 % |
| Rallies spent per fight (whole party) | 7.0 | 5.5 |
| PC deaths | 8 (both runs ended in a wipe) | 6 |
| Monster hit rate vs standing PCs | 85 / 149 = 57 % | 375 / 693 = 54 % |
| Damage share | Skarrix 48 %, Grukka 36 %, Mosskin 11 %, Vorn 5 % | Skarrix 40 %, Grukka 37 %, Vorn 13 %, Mosskin 10 % |

A fresh party wins almost every fight; attrition is what kills it. Vorn's share is low in both modes; in
carry-over he died in encounter 2 of both runs.

## Abilities never used in any of the 47 fights

| PC | Racial at-will | Tree at-will | Cooldown |
|---|---|---|---|
| Grukka | Claw | Unavoidable Blow | Avalanche |
| Mosskin | Thorn | Measured Blow, Physician's Strike | — |
| Skarrix | Sting | Voidblast | Darkness of the Void |
| Vorn | Snap | Cleaving Strike | Devastation |

The cause is the AI's ability picker, not the abilities: it takes the first available at-will, and racials
come before the tree in each PC's list, so Punch, Grasping Roots and Bite win every time. The same ordering
leaves Avalanche, Darkness of the Void and Devastation behind earlier cooldowns. No retuning.
