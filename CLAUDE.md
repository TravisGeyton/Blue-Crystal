# The Blue Crystal — agent guide

Roguelite tactical RPG. Unity **6000.0.73f1** (URP), C#, Windows. Design inspiration: 4E D&D + XCOM 2 for
combat. The ruleset is called **VoL** (Valley of Light) in the design docs; the game is The Blue Crystal.

## Hard rules

- **Never edit `.meta` files, `Library/`, `Temp/`, `Logs/`, `UserSettings/`, or anything under `ProjectSettings/`** unless the task is explicitly about them.
- **No TextMeshPro.** UI uses `UnityEngine.UI` (uGUI) `Text`. The `Assets/TextMesh Pro` folder is the package's imported essentials; do not reference `TMPro`.
- **No prefabs. No scene editing.** All UI and the combat grid are built procedurally in code (`CombatUI`, `GridVisual`). `Assets/Scenes/SampleScene.unity` is the only scene; leave it alone.
- **Scene setup (the one hand-made thing):** a `Canvas` GameObject (UI → Canvas, with its EventSystem) carrying both `CombatUI` and `CombatSimulator`. `CombatUI.Awake` calls `GetComponent<Canvas>()` on its own object and builds everything else from there. On an empty GameObject it throws `MissingComponentException: There is no 'Canvas'`.
- **Force Text serialization** is on. Any asset you must touch is YAML.
- **Game data lives in XML, not in C# — with one known exception.** Enemies, weapons, armour, races and damage types are defs under `Assets/StreamingAssets/Data/Core/Defs/`. (`ConditionDef` and `AbilityDef` exist as types, but `ConditionDefs/` and `AbilityDefs/` hold no XML yet.) The exception: the four protagonists' Level 11 ability sets are hard-coded in `Scripts/Combat/CharacterBuilder.cs`. That is tech debt, not a pattern to copy — new content goes in XML.
- **Commit before you start, commit when a step works.** Git is the undo button.

## Layout

```
Assets/Scripts/
  Abilities/   AbilityEffectSystem.cs   IAbilityEffect + Effect_* classes, AbilityEffectRegistry
  Combat/      CombatRunner.cs          the simulation (plain class): N encounters, party HP/Rallies carry over;
                                        animate=true -> coroutine with delays, animate=false -> RunSync() in one call
               CombatSimulator.cs       MonoBehaviour on the Canvas; wraps CombatRunner(CombatUI, animate: true)
               ICombatLog.cs            ICombatLog (everything the sim reports) + CombatLogFormat (shared line text)
               CombatUI.cs              ICombatLog: uGUI log + cards; writes combat logs to Documents\BlueCrystal\CombatLogs\
               FileCombatLog.cs         ICombatLog: text file only, for headless runs
               CombatGrid.cs / GridPosition.cs / GridVisual.cs   16x10 tactical grid, routing (BestStepToward), tokens
               Combatant.cs             Combatant, CombatAbility (~20 fields), ActiveCondition (Value for magnitude)
               CharacterBuilder.cs      the four PCs (Vorn, Grukka, Mosskin, Skarrix) built in code
               AIBehaviour.cs           IAIBehaviour, AIBehaviourRegistry; Aggressive/Predator/Prey/Mindless/Scout
  Database/    DefLoader.cs             load order: Core defs -> Mod defs -> Mod patches
               DefDatabase<T>.cs        static registry per def type, keyed by defName
               DefHotReloader.cs        watches the Data folder in play mode
  Defs/        BaseDef, AbilityDef, ArmourDef, WeaponDef, DamageTypeDef, RaceDef_EnemyDef (RaceDef + EnemyDef + ConditionDef)
  Patching/    PatchOperation.cs        Replace / AddToList / RemoveFromList — RimWorld-style XML patching
  Sim/         Headless.cs              BlueCrystal.Sim.Headless.Main — batch-mode entry point, writes summary.json
Assets/StreamingAssets/Data/
  Core/Defs/{ArmourDefs,DamageTypeDefs,EnemyDefs,RaceDefs,WeaponDefs}/*.xml
  Core/Defs/{AbilityDefs,ConditionDefs}/    empty — no XML yet
  Mods/ExampleMod/Patches/Example_Patches.xml
sim.ps1                                 runs the headless sim (see Verifying)
docs/HEADLESS.md                        headless sim usage and summary.json format
```

Namespaces follow the folders: `BlueCrystal.Combat`, `.Database`, `.Defs`, `.Patching`, `.Abilities`, `.Sim`.

## How combat works (the parts an agent gets wrong)

- **Attack roll:** d20 + attacker's best applicable stat vs target's weakest applicable defense; the attacker always picks the most favourable pair. Defenses: **Active Defense (AD)**, **Metal**, **Reflex**, **Moxie**. Stats: POW, AGI, STA, INT, CUN, PER.
- **PD** is the hit-point pool (Passive Defense). Minions have PD 1. **Shielding** is temporary PD. **Wounded** = half PD.
- **Rally / Resurgence:** a Rally is a resource; Resurgence spends one to heal, once per dungeon.
- **Cooldowns:** PCs tick a flat cooldown down each round (`CooldownType` "AtWill" / "CD3" / "CD5" / "CD10" / "CD3Esc" = escalating). NPCs roll **recharge** at the start of their turn (`RechargeOn`). Do not make PCs roll recharge dice — that was a bug once.
- **Conditions** are tracked in `ActiveCondition`; a condition with a magnitude stores it in `Value` (e.g. a Moxie penalty subtracted in `GetDefense`). A condition must be *applied mechanically*, not just logged — Feared/Weakened were once tracked but inert.
- **Forced movement:** Shunt = someone moves you; Combat Maneuver = you move yourself. Combat Maneuvers do not provoke.
- **Damage types:** 14 — Piercing, Slashing, Crushing; Acid, Air, Earth, Electricity, Fire, Star, Void, Water, Sonic; Mind, Poison. **Resistance applies only if the target resists every type the attack deals.** Weapon attacks take their type from the weapon; natural attacks declare their own. Instar attacks are Slashing.
- **Instar** are the antagonist faction (castes: Scout, Forager, Soldier, Spitter, Elite). Tier 1 = dungeon levels 1–4, `Instar_Tier1.xml` — but that file also holds the T3 variants the sim's hard-coded encounter uses (`Instar_Soldier_T3_Standard`, `Instar_Soldier_T3_Elite`, `Instar_Spitter_T3_Standard`).

The authoritative rules are in the design docs, not in this file. If they disagree with the code, **the docs win and the code has a bug** — but ask before changing a rule the sim depends on. Docs: `D:\VoL\docs\` (VoL_Monster_Math.md, VoL_Conditions.md, VoL_Action_Economy.md, VoL_Creature_Categories.md, VoL_Conversion_Baseline.md); the Combat GDD is `D:\VoL\BlueCrystal_CombatGDD_v13.docx` or later.

## Known debt (do not "fix" in passing; each is its own task)

- The Unity code predates most of the VoL conversion: Monster Math (stats from level + role + tier), the all-types resistance rule, the CD ladder for NPCs, Heroic Opportunities, the Downed/death-save loop. A rules re-sync is planned and needs a gap list first.
- `Assets/StreamingAssets/Data/Core/Defs/{WeaponDefs,ArmourDefs,...}` — a literal brace-named folder from a bad `mkdir`; and `Assets/Streaming Assets/` (with a space) is an empty stray. Both safe to delete, with their `.meta`.
- PC abilities in `CharacterBuilder.cs` should migrate to `AbilityDefs/*.xml`.
- `CombatUI.InitialiseGrid` adds a new `GridVisual` component every encounter, so grids from earlier encounters stack up on screen.
- Divider format strings `$"{'=',60}"` (`CombatLogFormat.RoundRule`) and `$"{'#',60}"` (encounter banner in `CombatRunner`) pad a single character to width 60 instead of drawing a 60-character line.

## Verifying your work

1. **Quick:** `dotnet build "Assembly-CSharp.csproj"` from the project root catches compile errors without Unity. (The `.csproj` is regenerated by Unity and gitignored; don't commit it.) It lists every file by name (`<Compile Include>`), so a **new** `.cs` file is not compiled until Unity regenerates it — open the Editor once, or add the `<Compile Include>` line locally.
2. **Real:** the headless sim — `.\sim.ps1 <encounterCount> <seed>` (defaults 10 and 0 = random). The Editor must be closed (it exits with code 2 if the project is locked). It prints the path of `summary.json` under `Documents\BlueCrystal\CombatLogs\headless\run_*\`, next to `combat_log.txt`; same seed = same run. The encounter is hard-coded in `CombatRunner.BuildEncounter`, so there is no encounter-file argument yet. See `docs/HEADLESS.md`. For the on-screen path: open the Editor, press Play, read `Documents\BlueCrystal\CombatLogs\`.
3. Read the log for the things that have gone wrong before: an ability dealing 0 or 1 damage (empty `damageFormula`), a token vanishing, melee units stopping after one step, conditions applied to dead targets, a duplicate XML root breaking def loading.

## Working with Travis

- Confirm before generating large outputs. Show the change and the reason together.
- Flag a disagreement between the docs and the code; don't silently pick one.
- Don't drop or rename a rule, ability, or def without asking. Propose; he rules.
