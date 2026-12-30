# The Blue Crystal — agent guide

Roguelite tactical RPG. Unity **6000.0.73f1** (URP), C#, Windows. Design inspiration: 4E D&D + XCOM 2 for
combat. The ruleset is called **VoL** (Valley of Light) in the design docs; the game is The Blue Crystal.

## Hard rules

- **Never edit `.meta` files, `Library/`, `Temp/`, `Logs/`, `UserSettings/`, or anything under `ProjectSettings/`** unless the task is explicitly about them.
- **No TextMeshPro.** UI uses `UnityEngine.UI` (uGUI) `Text`. The `Assets/TextMesh Pro` folder is the package's imported essentials; do not reference `TMPro`.
- **No prefabs. No scene editing.** All UI and the combat grid are built procedurally in code (`CombatUI`, `GridVisual`). `Assets/Scenes/SampleScene.unity` is the only scene; leave it alone.
- **Scene setup (the one hand-made thing):** a `Canvas` GameObject (UI → Canvas, with its EventSystem) carrying both `CombatUI` and `CombatSimulator`. `CombatUI.Awake` calls `GetComponent<Canvas>()` on its own object and builds everything else from there. On an empty GameObject it throws `MissingComponentException: There is no 'Canvas'`.
- **Force Text serialization** is on. Any asset you must touch is YAML.
- **Game data lives in XML, not in C#.** Enemies, weapons, armour, races, damage types, the Injury Table, PC abilities (`AbilityDefs/`, one file per tree), the test PCs (`PcDefs/`) and the map generator's biomes (`BiomeDefs/`) are defs under `Assets/StreamingAssets/Data/Core/Defs/`; battlemaps are `Core/Maps/<name>.xml` (not defs: `BattleMap.Load`). (`ConditionDef` exists as a type, but `ConditionDefs/` holds no XML yet.) AbilityDef and PcDef reject unknown fields. New content goes in XML.
- **Commit before you start, commit when a step works.** Git is the undo button.

## Layout

```
Assets/Scripts/
  Abilities/   AbilityEffectSystem.cs   IAbilityEffect + Effect_* classes, AbilityEffectRegistry
  Combat/      CombatRunner.cs          the simulation (plain class): N encounters, party HP/Rallies carry over;
                                        animate=true -> coroutine with delays, animate=false -> RunSync() in one call
               CombatSimulator.cs       MonoBehaviour on the Canvas; the Play screen, then CombatRunner(CombatUI, animate: true)
               PlayerControl.cs         HumanPlayer (commands from the UI, CombatRunner.Human), PlayerCommand, AttackPreview
               PlayerPanel.cs           the player-control panel under the grid (uGUI, procedural)
               ICombatLog.cs            ICombatLog (everything the sim reports) + CombatLogFormat (shared line text)
               CombatUI.cs              ICombatLog: uGUI log + cards; writes combat logs to Documents\BlueCrystal\CombatLogs\
               FileCombatLog.cs         ICombatLog: text file only, for headless runs
               CombatGrid.cs / GridPosition.cs / GridVisual.cs   the grid: occupancy, cheapest-path routing, line of sight,
                                        Cover, Concealment, forced movement; GridVisual draws terrain and tokens, takes
                                        cell clicks / hover, GridCamera pans and zooms
               BattleMap.cs             Terrain (cell types) + TerrainRules, BattleMap (load/save Core/Maps XML, spawn zones, ASCII)
               MapGenerator.cs          seed + biome spec + size -> BattleMap (biomes are BiomeDefs)
               Combatant.cs             Combatant, CombatAbility (~20 fields), ActiveCondition (Value for magnitude)
               InjuryTable.cs           the d89 table (InjuryDefs, checked at load) + ActiveInjury
               CharacterBuilder.cs      PcFormula + builds a PC from its PcDef (R25 allocation, weapon, abilities by tree);
                                        SelfCheck compares each PcDef's <selfCheck> L1/L11 numbers
               AIBehaviour.cs           IAIBehaviour, AIBehaviourRegistry; Aggressive/Predator/Prey/Mindless/Scout
  Database/    DefLoader.cs             load order: Core defs -> Mod defs -> Mod patches
               DefDatabase<T>.cs        static registry per def type, keyed by defName
               DefHotReloader.cs        watches the Data folder in play mode
  Defs/        BaseDef, AbilityDef, PcDef, ArmourDef, WeaponDef, InjuryDef, RaceDef_EnemyDef (RaceDef + EnemyDef + ConditionDef)
               DamageTypeDef.cs         DamageTypeDef + ConditionDef, and the parsers: DamageTypes (the 14),
                                        DamageFormula (load-time check of enemy damage formulas), Dice (NdM)
  Patching/    PatchOperation.cs        Replace / AddToList / RemoveFromList — RimWorld-style XML patching
  Sim/         Headless.cs              BlueCrystal.Sim.Headless.Main — batch-mode entry point, writes summary.json;
                                        HumanBot (-humanbot) and UiSmoke (batch-mode UI test)
Assets/StreamingAssets/Data/
  Core/Defs/{ArmourDefs,DamageTypeDefs,EnemyDefs,InjuryDefs,RaceDefs,WeaponDefs}/*.xml
  Core/Defs/AbilityDefs/{Racial_<race>,Tree_<tree>}.xml   PC abilities, one file per tree
  Core/Defs/PcDefs/Pc_<name>.xml           the four test PCs
  Core/Defs/ConditionDefs/                 empty — no XML yet
  Core/Defs/BiomeDefs/Biomes.xml           Forest, Marsh, Highland, Grassland, Barrens (generator densities, water styles)
  Core/Maps/<name>.xml                     battlemaps (hand-made; the generator writes the same format)
  Mods/ExampleMod/Patches/Example_Patches.xml
sim.ps1                                 runs the headless sim (see Verifying)
docs/HEADLESS.md                        headless sim usage and summary.json format
docs/VOL_RULES.md                       the VoL rules the code must match (extracted from D:\VoL\docs\)
docs/VOL_INJURY_TABLE.md                the Injury Table (d89), RULED 2026-12-12
docs/RULES_GAP.md                       gap list: where the code disagrees with VOL_RULES.md
```

Namespaces follow the folders: `BlueCrystal.Combat`, `.Database`, `.Defs`, `.Patching`, `.Abilities`, `.Sim`.

## How combat works (the parts an agent gets wrong)

- **Attack roll:** d20 + attacker's best applicable stat vs target's weakest applicable defense; the attacker always picks the most favourable pair. Defenses: **Active Defense (AD)**, **Metal**, **Reflex**, **Moxie**. Stats: POW, AGI, STA, INT, CUN, PER.
- **PD** is the hit-point pool (Passive Defense). Minions have PD 1. **Shielding** is temporary PD. **Wounded** = at or below half max PD (`IsBloodied`).
- **Rally / Defiance:** a Rally is a resource (Rally value = max PD ÷ 4). **Defiance** is universal: Standard Action, **CD 5**, spend a Rally, recover PD = Rally value, +2 all defenses until the start of your next turn; not while Downed. It replaces Resurgence (and 4E Second Wind). Implemented as `Combatant.Defiance`; PCs use it when Wounded. Rallies per Expedition = 5 + highest attribute ÷ 3.
- **Cooldowns:** nobody rolls recharge dice — players and monsters alike. Using an ability sets `CD = N` (`CooldownType` "AtWill" / "CD<N>" / "CD<N>Esc" = escalating), it ticks down once per round at the end of the round, and it is usable at 0. Monster `<rechargeOn>` in the XML is converted at load by the VoL ladder (4–6 → CD 2, 5–6 → CD 3, 6 → CD 6); `<cooldown>N</cooldown>` is read directly. Cooldowns carry over between encounters.
- **Conditions** are tracked in `ActiveCondition`; a condition with a magnitude stores it in `Value` (e.g. a Moxie penalty subtracted in `GetDefense`). A condition must be *applied mechanically*, not just logged — Feared/Weakened were once tracked but inert.
- **Forced movement:** Shunt = someone moves you; Combat Maneuver = you move yourself. Combat Maneuvers do not provoke. A forced move stopped by a creature, a Wall or an Obstacle is a collision (1d6 Crushing per prevented space); the grid edge is not a wall — movement just stops there, and so it does at DeepWater.
- **Terrain (terrain pass 1):** a map is the open 16×10 field (no `-biome`/`-map`), a file, or generated per encounter. Cells: Open, Wall, Obstacle (block movement and sight), LowCover / Difficult / ShallowWater (difficult: 2 squares to enter), LightObscured / HeavyObscured (Concealment −2; heavy −5 at range), DeepWater (impassable, blocks nothing else), Door (blocks like a Wall until a creature steps in with its Simple Action; then Open), Pit (no walking in or out; forced in = 1d6 fall, Prone). Generator families: Wilderness (pass 1), Cave and Dungeon (pass 2, `-biome Cave[:Flooded|Collapsed|Open]`, `Dungeon[:Ruin|Intact|Crypt]`). Underground is always lit (RULED 2026-12-29: no light model). Routing is cheapest-path for everyone. **Cover** is the attacker-side −2/−5 from VoL_Conditions' corner lines (Walls, Obstacles, the attacker's enemies, low cover next to the target) — on the open field too, from creatures. The interpretations the code makes are RULES_GAP "Terrain pass 1" T1–T8 and "Terrain pass 2" T9–T14; an outnumbered melee creature holds a doorway or passage (sim tactics). Walkers pass through allies' squares but never end there; enemies block (RULED 2026-12-29; forced movement and Charging still stop at an ally).
- **Triggered abilities** (`Combatant.Triggered`, from EnemyDef `triggeredAbilities`): Interrupt / Reaction are Immediate Actions (one per round, never on your own turn, not while Dazed/Stunned/Downed); Free and Passive triggers fire every time. A trigger's `<action>` states its type; without one it is read from the text. `OnHit` = when the owner hits, `OnHitBy` = when it is hit. **Heroic Opportunities:** PCs 1 per run, Elite 1 / Prime 2 per encounter. **Prime Action Recovery** and **monster Defiance** (`<defiance>true</defiance>`) are in; **auras** (`<auras>`) stack per `AuraMath`. Counts land in summary.json `events`.
- **Injury Table** (`InjuryDefs/Injuries_All.xml`, `InjuryTable.cs`; rules in `docs/VOL_INJURY_TABLE.md`): every Life Point a PC loses rolls d89; rows 12/14 recurse; Killing Blow kills; at 0 Life Points the PC dies with no roll; a condition or injury penalty never takes an attribute below 1 (`GetStat`). Rows in effect live in `Combatant.Injuries` (kept across encounters; an injury's condition answers `HasCondition`). A row the sim can't represent still exists, flagged `simImplemented=false`. **Poisoned** = Weakened + Vulnerable 5 Poison; Fatigued and Deafened are per VoL_Conditions. summary.json lists every roll and PC deaths by cause.
- **Player control (pass 1):** in the Unity scene a human plays the PCs (Play screen → PLAY; WATCH = AI vs AI). `CombatRunner.Human` (a `HumanPlayer`) set = a PC's turn runs `HumanTurn`, which waits for commands from `PlayerPanel` and carries each out with the runner's own code (MoveToward + OA hook, StandUp, ResolveAttack, UseDefend, UseDefiance, HumanRest for Rallies between encounters). **Input and display only — no rule lives in PlayerPanel.** The UI reads the runner's read-only player API (`MoveOptions`, `ManeuverOptions`, `RouteFor`, `ValidTargets`, `WhyNot`, `PreviewAttack`, `DoorOptions`, `CanHeroic`, `StandardLeft`…); `PreviewAttack` mirrors ResolveAttack's modifiers — change both together. Headless never sets Human (except `-humanbot`). UI choices the rules don't settle: RULES_GAP "Player control 1".
- **Monster targeting of Downed PCs is the sim's tactics, not a rule** (`CombatRunner.MonsterTargets`): legal, but skipped while a standing PC is reachable this turn.
- **Damage types:** 14 — Piercing, Slashing, Crushing; Acid, Air, Earth, Electricity, Fire, Star, Void, Water, Sonic; Mind, Poison. **Resistance applies only if the target resists every type the attack deals** (`DamageMath`; a multi-typed attack's type string is "Fire · Poison"). Vulnerable and Shielding are highest-wins, never added. Weapon attacks take their type from the weapon; natural attacks declare their own — Instar damage type is per attack, from its `damageFormula`. A damage formula naming an unknown type is a load error, never a fallback to Slashing.
- **Instar** are the antagonist faction (castes: Scout, Forager, Soldier, Spitter, Elite). Tier 1 = dungeon levels 1–4, `Instar_Tier1.xml` — but that file also holds the T3 variants the sim's hard-coded encounter uses (`Instar_Soldier_T3_Standard`, `Instar_Soldier_T3_Elite`, `Instar_Spitter_T3_Standard`).
- **Monster defenses, PD, attack and damage come from `MonsterMath`** (level + role + tier, VoL §2, band tax included; `MonsterMath.SelfCheck` at load), never from attributes; the EnemyDef's defenses, pd and gear are flavour. **Monster attributes are real** and are set on the Combatant: anything a rule or ability names ("Ongoing INT Acid" = its INT) reads them — never zero them. **Monsters have no Life Points** (0 PD is death; `Combatant.Dead`); PC Life Points = 3 + floor(STA ÷ 5). Monster crit is a flat 5 %. Every EnemyDef needs a `<level>`. PC numbers come from `PcFormula` in `CharacterBuilder.cs`, applied to a `PcDef`; `CharacterBuilder.SelfCheck` checks all four PCs' L1 and L11 numbers (each PcDef's `<selfCheck>`) at load. An AbilityDef's `kind` decides the list (AtWill → `AtWills`, Cooldown → `CooldownAbilities`, Passive → bonuses at build) and the PcDef's order is the list order (the OA basic attack is the first melee at-will). **The PC attack picker is for coverage, not tactics:** among usable Standard abilities, the one that PC has used least this run (a ready cooldown wins a tie; then random); summary.json `abilitiesNeverUsed` shows the gap. `CombatAbility.Description` stays null for PCs: `Reach` guesses from it.
- **PC abilities (pass 8a, 8b):** the source of truth for ability text is the tree workbook `D:\VoL\<Tree>_vNN.xlsx` and `BlueCrystal_RacialGDD_v03.docx`, not the XML; every AbilityDef does what that text says (pass 8b) unless it carries a `<!-- RULING NEEDED -->` note (listed in RULES_GAP "Pass 8b"). An AbilityDef's `<treeLevel>` is its row in that sheet (0 = a base passive with no row). A `Weapon`-keyword ability states only `<weaponDice>N`: the die and damage type come from the PcDef's `<weapon>` when it resolves (`DieFor` / `DamageTypeFor`); natural attacks carry their own. Shapes: `<burst>` (around the user), `<blast>` (N×N square adjacent to the user, AI picks the side with most enemies), `<line>`, `<areaBurst>` (centred within range), `<targets>N` (one or two creatures) — one attack roll for the whole area. **No behaviour may hang on an ability's or actor's name** — it is a def field (`missDamageStat`, `healRallyValue`, `engages`, `allyTarget`, `zone`, `rerollOn`, `conditionCascade` … see `AbilityDef.Known`; PcDef `healsAllies`, `Combatant.AIBehaviour`). `<action>` Standard/Move/Simple/Free: the PC AI picks only Standard abilities as its attack. **Engaged** (VoL §7): −2 to hit on an attack that does not include the engager; Prey `<engages>`. **Zones** are sustained with a Move Action (Combat GDD §8.8); their cooldown starts when they end (`CombatAbility.Sustaining`). **Charging** (GDD §8.7) exists, but only a PC with a charge passive uses it.
- **Every EnemyDef needs a `<role>`** (Brute, Soldier, Skirmisher, Controller, Lurker, Artillery); a missing one is a load error. Soldier caste = Soldier, Spitter = Artillery. Scout = Skirmisher and Forager = Brute are provisional until Travis rules. Artillery AI prefers ranged abilities and, before firing, moves to a reachable square with line of sight that is not adjacent to a foe, best net Cover (its own from the target minus the target's from it); with no such square it backs away from an adjacent target as before.

The authoritative rules are in the design docs, not in this file. If they disagree with the code, **the docs win and the code has a bug** — but ask before changing a rule the sim depends on. The extract the code is checked against is `docs/VOL_RULES.md`. Docs: `D:\VoL\docs\` (VoL_Monster_Math.md, VoL_Conditions.md, VoL_Action_Economy.md, VoL_Creature_Categories.md, VoL_Conversion_Baseline.md); the Combat GDD is `D:\VoL\BlueCrystal_CombatGDD_v13.docx` or later.

## Known debt (do not "fix" in passing; each is its own task)

- Still unconverted from VoL: the Injury Table's town recovery (no town yet: Severe/Major/Trauma rows last the whole run) and its 23 `simImplemented=false` rows (skill checks, weapon items, inventory — listed in `docs/RULES_GAP.md`), Simple/Free Actions for monsters, Running, Charging for anyone without a charge passive, binary-state aura effects. The gap list is `docs/RULES_GAP.md` ("What's left after pass 5" has each blocker); the Injury Table pass, passes 1 (cooldowns, dice, damage types, monster movement, roles), 2 (conditions, saves, action economy, Defiance), 3 (PC formulas, `MonsterMath`), 4 (`DamageMath`, immediate actions and triggers, Heroic Opportunities, DEFEND, collision) 5 (band tax, Action Recovery, monster Defiance, auras, Crushing collision, Skarrix's passive, the Instar triggers, Downed targeting) 7 (PC abilities and builds moved to `AbilityDefs/` and `PcDefs/`, no behaviour change) 8a (weapon [W], blast/line/targets, no name hacks, treeLevel, Engaged, descriptions from the sheets), 8b (every PC ability per its sheet; Simple Actions, zones, re-rolls, Charging, ally effects) 8c (the ten §12 rulings of 2026-12-28: timed buffs, Void Step, Entropic Leach, natural-attack types) terrain pass 1 (maps, generator, line of sight, Cover, Concealment, difficult terrain) and terrain pass 2 (Cave/Dungeon generators, doors, pits, chokepoints) and player control pass 1 (a human plays the PCs in the scene) are done. Not yet: elevation, falling, a Ruins/cover-dense modifier, Squeezing, sizes above Medium. The PC abilities still waiting on a ruling carry a `<!-- RULING NEEDED -->` note.

## Verifying your work

1. **Quick:** `dotnet build "Assembly-CSharp.csproj"` from the project root catches compile errors without Unity. (The `.csproj` is regenerated by Unity and gitignored; don't commit it.) It lists every file by name (`<Compile Include>`), so a **new** `.cs` file is not compiled until Unity regenerates it — open the Editor once, or add the `<Compile Include>` line locally.
2. **Real:** the headless sim — `.\sim.ps1 <encounterCount> <seed> [reset] [-biome Forest|Forest+Marsh[:20]] [-map <name>]` (defaults 10, 0 = random, and off; `1` = reset between encounters — a fresh party every fight — instead of the carry-over run; summary.json `mode` says which; `-biome` = a generated map per encounter, `-map` = one map file, neither = the open field; the log prints each map as ASCII). The Editor must be closed (it exits with code 2 if the project is locked). It exits 1 if any def fails to load (bad XML, unknown damage type, missing role). It prints the path of `summary.json` under `Documents\BlueCrystal\CombatLogs\headless\run_*\`, next to `combat_log.txt`; same seed = same run. The encounter is hard-coded in `CombatRunner.BuildEncounter`, so there is no encounter-file argument yet. See `docs/HEADLESS.md`. For the on-screen path: open the Editor, press Play, pick a map on the Play screen, read `Documents\BlueCrystal\CombatLogs\`. Player control without the Editor: `.\sim.ps1 5 42 reset -HumanBot` (the command path) and `BlueCrystal.Sim.UiSmoke.Main` (the panel, batch mode; docs/HEADLESS.md).
3. Read the log for the things that have gone wrong before: an ability dealing 0 or 1 damage (empty `damageFormula`), a token vanishing, melee units stopping after one step, conditions applied to dead targets, a duplicate XML root breaking def loading.

## Working with Travis

- Confirm before generating large outputs. Show the change and the reason together.
- Flag a disagreement between the docs and the code; don't silently pick one.
- Don't drop or rename a rule, ability, or def without asking. Propose; he rules.
- **Every pass ends with a written report:** the final report (the same text you print) goes to `docs/reports/YYYY-MM-DD_<pass>.md`, committed with the pass.
