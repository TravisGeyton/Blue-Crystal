# Headless combat sim

Runs the combat simulator in Unity batch mode with no UI and no delays, and writes a combat log and a
`summary.json` you can check from a script.

## Usage

Close the Unity Editor first: batch mode can't open a project the Editor has loaded. `sim.ps1` checks
for this and stops with exit code 2 if it does.

```powershell
.\sim.ps1 10 42      # 10 encounters, seed 42
.\sim.ps1 25         # 25 encounters, random seed
.\sim.ps1            # 10 encounters, random seed
.\sim.ps1 20 42 1    # 20 encounters, seed 42, reset between encounters
.\sim.ps1 10 42 reset -biome Forest           # a generated 24x16 Forest map every encounter
.\sim.ps1 10 42 reset -biome Forest+Marsh:20  # Forest with Marsh blended in on one side (20 %)
.\sim.ps1 10 42 0 -map Example_Crossing       # one map file, every encounter
```

**Battlemaps** (terrain pass 1; `-biome` and `-map` are named, give at most one):
- neither: the old open 16×10 field with the fixed placement (same log as before terrain).
- `-biome Dominant[+Secondary[:percent]]`: a new generated map per encounter (`MapGenerator`, biomes in
  `Core/Defs/BiomeDefs/Biomes.xml`: Forest, Marsh, Highland, Grassland, Barrens). Underground (terrain pass 2):
  `-biome Cave[:Flooded|Collapsed|Open]` or `-biome Dungeon[:Ruin|Intact|Crypt]` (`BiomeDefs/Underground.xml`;
  no blending). Map seed = run seed × 1000 +
  encounter, so the same run seed gives the same maps. Without `:percent` the blend is 0–30 % by the map seed.
  Each map is saved next to the log as `map_encNN.xml`; replay it with `-map <that path>`.
- `-map <name or path>`: `Core/Maps/<name>.xml` (or a file path), every encounter. Format: see a file in
  `Core/Maps/` — width, height, one row of cell codes per y, spawn zones per side.

The log prints each encounter's map as ASCII before initiative: terrain codes, PCs as `1`–`4`, enemies as
`A`, `B`, … with a legend.

The third argument picks the mode (default off):
- **off** (`0`, omitted): a **carry-over run** — the party keeps its PD, Rallies, cooldowns, injuries and
  Heroic Opportunities from one encounter to the next (only conditions and timed buffs end), and the run
  stops when the whole party is dead.
- **on** (`1` / `true` / `on` / `reset`): **reset between encounters** — before every encounter the party is
  rebuilt from its PcDefs: full PD, Rallies and Life Points, cooldowns clear, no injuries, Heroic
  Opportunities restored, dead PCs back. Each encounter is a fresh fight, so all of them run.

The script prints the path of `summary.json`. Unity's own output goes to `sim.log` in the project root
(gitignored). On failure the script prints the last 40 lines of `sim.log` and returns a non-zero exit code.

A run takes as long as Unity's batch-mode startup plus import, usually tens of seconds. The simulation
itself takes well under a second.

### Calling Unity directly

```
Unity.exe -batchmode -nographics -quit -projectPath "<project root>"
          -executeMethod BlueCrystal.Sim.Headless.Main -logFile sim.log
          [-encounterCount N]   default 10
          [-seed N]             default 0 = random (the seed actually used is recorded)
          [-resetBetweenEncounters]   fresh party every encounter (default: carry-over)
          [-biome spec]         a generated map per encounter (Forest, Forest+Marsh, Forest+Marsh:20)
          [-map name-or-path]   one map file every encounter
          [-outDir path]        default Documents\BlueCrystal\CombatLogs\headless
          [-humanbot]           test only (sim.ps1 -HumanBot): a scripted player drives the PCs through the
                                player-control command path (HumanPlayer / HumanBot); summary.json "pcControl": "humanbot"
```

Headless runs are always AI vs AI unless `-humanbot` is given: player control (pass 1) is the Unity scene's.

### Player-control tests

- `.\sim.ps1 5 42 reset -HumanBot` — the PCs' turns go through `CombatRunner.HumanTurn` with `HumanBot` posting
  commands (move, Combat Maneuver, stand, abilities with their targets / areas, Defend, Defiance, Heroic Opportunity,
  doors, Rallies between encounters). HumanBot also writes each attack's preview to `sim.log`
  (`[HumanBot] PREVIEW actor|ability|target|attack|bonus|defense|value|text`) to compare with the roll in the log.
- The UI itself, in batch mode (no window; nothing drawn, no coroutines — it tests the panel's logic):
  ```
  Unity.exe -batchmode -nographics -projectPath "<project root>" -executeMethod BlueCrystal.Sim.UiSmoke.Main
            -logFile uismoke.log [-seed N] [-encounterCount N] [-biome spec]
  ```
  It builds the real canvas, presses PLAY on the Play screen, and plays the run by pressing the panel's buttons and
  raising the grid's hover / click events; every command the UI posts is checked against HumanBot's. The log line
  `UISMOKE_RESULT=driven=… matched=… previewsShown=… problems=…` sums it up (problems listed under it).

## Output

Each run writes to its own folder: `<outDir>\run_<yyyy-MM-dd_HH-mm-ss>_seed<seed>\`

- `combat_log.txt` — the lines CombatUI writes to its log file, in the same `[R<round> <actor>] text`
  format. There is one file for the whole run, and it also keeps the encounter headers and initiative
  lines, which CombatUI's per-encounter file drops.
- `summary.json`:

```jsonc
{
  "seedRequested": 42, "seedUsed": 42,
  "encountersRequested": 10,
  "encountersRun": 10,          // carry-over: fewer if the whole party died first (the sim stops there)
  "mode": "carryOver",          // "carryOver" | "resetBetweenEncounters"
  "biome": "Forest",            // the -biome spec ("" = none)
  "map": "",                    // the -map argument ("" = none)
  "logFile": "...combat_log.txt",
  "encounters": [{
    "index": 1,
    "winner": "Party",          // "Party" | "Enemies" | "None (round limit)" (30 rounds; the log says DEFEATED)
    "rounds": 4,                // last round started
    "map": { "name": "gen_Forest_42001", "biome": "Forest", "secondaryBiome": "", "mixPercent": 0,
             "water": "Pond", "seed": 42001, "width": 24, "height": 16 },   // biome/water/seed empty on a hand-made map
    "combatants": [{ "name": "...", "side": "Party|Enemy", "status": "Up|Downed|Dead",
                     "finalPD": 0, "maxPD": 0, "rallies": 0 }],
    "damageByAbility": { "Blade Strike": 57 },   // PD actually lost, after resistance and shielding
    "events": { "Corrosive Shell (Reaction)": 2, "Rally the Swarm (Free)": 5 },   // special actions fired
    "stats": {                  // per creature, by name, this encounter
      "Vorn  (Lycopex/2H)": {
        "side": "Party",
        "damageDealt": 120,     // PD removed from enemies (after resistance and Shielding; no overkill)
        "damageTaken": 80,      // PD this creature lost (same rules)
        "ralliesSpent": 2,
        "attacks": 9, "hits": 5,                       // attack rolls (an area attack is one roll)
        "attacksVsStanding": 9, "hitsVsStanding": 5,   // ... against a target that was not Downed
        "abilityUses": { "Bite (Racial)": 4 }          // attacks, OAs, self/ally utilities, re-rolls
      } },                      //   (not Crush's sub-attacks or Claw's free repeat)
    "lowDamageAttacks": [{       // each damage application that dealt 0 or 1
      "round": 2, "attacker": "...", "target": "...", "ability": "...", "damageType": "Slashing",
      "raw": 1, "resisted": 0, "absorbedByShielding": 0, "dealt": 1, "onHit": true }]
  }],
  "abilitiesNeverUsed": [{ "pc": "...", "ability": "..." }],   // PC at-wills and cooldowns never used this run (target: empty)
  "injuries": [{                // every Injury Table roll this run, in order (VoL §8)
    "encounter": 3, "round": 6, "pc": "...", "row": 31, "name": "Fractured foot", "tier": "Major",
    "simImplemented": true }],  // false = the row's effect is not represented in the sim (RULES_GAP)
  "pcDeathsByCause": { "Killing Blow": 1, "Life Points exhausted": 2 },
  "pcDeaths": [{ "encounter": 3, "round": 9, "pc": "...", "cause": "Killing Blow" }],
  "partyFinal": [ /* same shape as combatants, after the last encounter */ ]
}
```

In `lowDamageAttacks`, a `raw` of 1 usually means an empty `damageFormula` (RollDamage clamps to 1).
`dealt` 0 or 1 with a high `raw` means resistance or Shielding soaked the hit, which is not a bug.
Minion-on-minion kills don't pass through damage, so they don't appear.

`events` keys: `"<trigger> (<Reaction|Interrupt|Free|Passive>)"` for triggered abilities,
`"Heroic Opportunity: <name>"`, `"Defend: <name>"`, `"Defiance: <monster>"`, `"Action Recovery: <prime>"`,
`"Aura: <aura>"`, `"Vulnerable on hit: <name>"` (Skarrix's passive), `"Collision"`, and the Injury Table's
`"Injury: …"` keys — `failed save (<row>)`, `forced attack (Easy Prey / Finish It)`, `back up (<row>)`,
`internal bleeding tick`, `attacks the nearest creature`, `Downed PC ignored`. Terrain: `Attack rolls (by PCs|by monsters)`,
`Cover -2|-5 (…)`, `Concealment -2|-5 <LightObscured|HeavyObscured|condition> (…)`, `Artillery: moves to a firing position`,
`Collision (Obstacle|Wall|Door)`, `Door opened (…)`, `Pit fall`, `Chokepoint: holds (…)`, `Chokepoint: fights from it (…)`.

## How it fits together

- `Combat/CombatRunner.cs` — the simulation, as a plain class. `new CombatRunner(log, animate, host)`.
  - `animate: true` → `host.StartCoroutine(runner.Run())`. Delays and nested steps behave as they did
    in the old CombatSimulator.
  - `animate: false` → `runner.RunSync()` runs every encounter in one call and skips every delay.
  - The same seed gives the same dice either way: both paths run the same statements in the same order.
- `Combat/ICombatLog.cs` — the interface the runner reports through, plus `CombatLogFormat`, the
  line text shared by both implementations.
  - `CombatUI` is the on-screen implementation.
  - `FileCombatLog` writes text only. Card, grid and status calls are no-ops.
- `Combat/CombatSimulator.cs` — the MonoBehaviour on the Canvas. It wraps the runner with
  `animate: true` and CombatUI, and copies its inspector fields to the runner every frame.
- `Sim/Headless.cs` — `BlueCrystal.Sim.Headless.Main`: parses arguments, seeds `UnityEngine.Random`,
  calls `DefLoader.LoadAll()`, runs the sim and writes the summary. It prints
  `SUMMARY_PATH=<path>` to the Unity log, which is how `sim.ps1` finds the file.

The encounter is still fixed in code (`CombatRunner.BuildEncounter`: Champion Elite plus two Spitters),
so there's no encounter file argument yet.
