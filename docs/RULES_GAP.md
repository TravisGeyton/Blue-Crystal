# Rules gap list — Unity code vs `docs/VOL_RULES.md`

Compared 2026-12-08, at commit `1ce0468`. **VOL_RULES.md is the target; the code is wrong wherever they
disagree.** This list is the input to the rules re-sync.

**Updated 2026-12-08 after pass 1** (commits `600f043`..`3e8f046`), and for the VOL_RULES revision of the
same day (Defence Formula, crit chance and effect, no recharge dice for anyone, Feared, Wounded at or below
half, flanking +2, Instar damage per attack, a role on every EnemyDef, Injury Table player-only). Rows
pass 1 closed are marked **CLOSED (pass 1)**; rows the revision settled are marked **RULED**. Line numbers
in rows pass 1 didn't touch still refer to `1ce0468`.

## Pass 1 — what it closed

| commit | closed | what changed |
|---|---|---|
| `600f043` | G6.1, G6.2, R5, R13; must-not "roll recharge dice" | Every cooldown is a countdown for everyone: use sets CD = N, ticks once per round at end of round, usable at 0. `<rechargeOn>` converts at load by the ladder (5–6 → CD 3, 6 → CD 6). The d6 recharge roll, `IsAvailable` and `LogRecharge` are gone. Seed 42: Champion's Swarm Assault (CD 3) used R3, R6 |
| `07a9765` | G2.6 | `Dice` helper: NdM rolls N dice of any size; bad notation throws. Champion Strike/Swarm Assault roll 2d8, Crushing Charge 3d8, Acid Volley 2d8. A formula with no dice rolls none (was a d6) |
| `7ce71c9` | G4.1, X.18, R4 | `DamageTypes.All` = the 14; `DamageFormula.Types` checks every enemy damage formula, resistance key and minion type at load. Unknown type = load error (def not registered, headless exit 1); never a fallback to Slashing. PC damage types are checked when the party is built |
| `aacc0e1` | G5.1, G5.2; G10.1 for monsters | Monsters spend the Move action closing to the ability's reach, then attack. Monster reach comes from "Range N" in the def, else melee 1. Predator AI uses cooldown powers too. Artillery prefers ranged and backs away from an adjacent target. Seed 42, 2 encounters, after `725b418`: 11 enemy moves (was 0); Spitters 17 attacks, 7 of them Acid Volley (was 0) |
| `725b418` | G2.3 (role only), R10 (role only) | `EnemyDef.role` required (missing/unknown = load error). Soldier caste = Soldier, Spitter = Artillery; Scout = Skirmisher and Forager = Brute **provisional** (R14) |
| `3e8f046` | CLAUDE.md disagreements | Defiance (CD 5) replaces Resurgence; Wounded = at or below half; cooldown, damage-type and role text updated |

Not touched by pass 1 (pass 2 and 3): conditions and saving throws, monster stat derivation, PC stat formulas.

## Injury Table pass — what it closed (VOL_RULES §8, `VOL_INJURY_TABLE.md` RULED 2026-12-12)

| commit | closed | what changed |
|---|---|---|
| `52a3b0d` | data | `InjuryDefs/Injuries_All.xml`: one `InjuryDef` per d89 row (89), with tier, table group, log text, `simImplemented` + `notInSim`, and the effect fields the sim acts on. `InjuryTable.SelfCheck`: exactly one def per row 1–89, at load |
| `f70d4b9` | G8.7, R6 | Every Life Point a PC loses rolls d89 (equal weights); rows 12 and 14 cost another Life Point and roll again (recursion); Killing Blow kills; at 0 Life Points the PC dies without a roll (R39). NPCs and monsters never roll |
| `d2b3fbd` | the rows' combat effects | Attack penalties, Speed, Prone-on-move saves, start-of-turn / after-attack / after-Standard / Immediate-action saves, Open wound, Internal bleeding (−1 PD a round; a forced death save per point while Downed), Catatonic, Blood in eyes, New phobia, death-save modifiers, boons, Easy Prey / Finish It (the monster spends its next action on the PC), Left for Dead and Exaggerated wound (ignored), Unexpected KO / KO+ / Adrenaline rush (up, Prone). Durations: Minor = 10 rounds, a Rally or the encounter's end; until-conscious rows end when the PC is up; Between-Encounters rows at the encounter's end; boons after the next encounter; everything else lasts the run (no town, so no recovery) |
| `a00770f` | §7 Poisoned, Fatigued, Deafened | Poisoned = Weakened + Vulnerable 5 Poison (RULED). Fatigued −2 POW and AGI; Deafened −4 Initiative, −2 AD, −4 PER (VoL_Conditions) — attribute modifiers apply where combat reads an attribute (R40) |
| `e2e0b81` | summary.json | `injuries` (encounter, round, PC, row, name, tier, simImplemented), `pcDeathsByCause`, `pcDeaths` |

Every row that can come up in the sim was checked with a throwaway hook that forced the rows in turn
(PCs at 99 Life Points, 10 encounters): each effect fired as written. Rows 40 and 63 (Immediate actions)
can't fire — no PC has an Immediate Action.

**Sim after the Injury Table (not retuned):** seed 42 — wins 2 of 3, wiped in encounter 3, mean 13.0 rounds
(pass 5: 12.7); 13 injuries rolled, PC deaths 1 Killing Blow + 3 Life Points exhausted. Seed 7 — wins 1 of 2,
wiped in encounter 2, mean 16.0 (17.0); 20 injuries, deaths 1 + 3. Attacks on Downed PCs 18 % / 37 % of monster
attacks (34 % / 39 %): on seed 42 Mosskin's Exaggerated wound kept the Champion off them. Vorn had 1 Life Point
and Skarrix 2 (Life Points = STA) — superseded in pass 6b (R41).

### Injury rows the sim can't represent (`simImplemented=false`, 23)

| row | name | why |
|---|---|---|
| 3, 4, 5 | Lose nose / ear / teeth | Influence and Awareness are skill checks; the sim has none |
| 6, 8, 18, 30 | Lose an arm / a hand, Broken arm, Fractured hand | the hard-coded PCs carry no weapon items: no one-handed / two-handed / bow distinction |
| 25, 32, 33, 34, 44, 53, 61, 64 | Concussion, Mild / Minor concussion, Broken nose, Pulled bicep, Tremble, Ringing ears, Headache | INT / POW / AGI checks and Awareness — no skill checks |
| 48, 49 | Insomnia, Nightmares | take effect at the start of an expedition; the sim's run is one expedition |
| 54 | Nervous twitch | no weapon items, no Simple actions |
| 72, 73 | Break item, Activate item | no inventory or consumables |
| 80, 81, 82 | Memorable scar, Impressive scar, Storied Armour | no Fear-tagged PC ability; Influence; armour keywords |

Rows the sim runs only in part (`notInSim` in the XML): every Severe / Major row's town recovery and Anatomy
checks; the skill-check halves of rows 2, 16, 17, 28, 29; Running / Charging in 21, 27, 43; Internal bleeding's stabilisation (R42); Catatonic's and the dislocations' Anatomy checks;
Blood in eyes' Simple action; Broken spine's retirement.

## Player control 1 — a human plays the PCs, 2026-12-29

No rule changed: every command goes through the runner's own code. Where the UI had to decide something the rules
leave open, it did this (report: `docs/reports/2026-12-29_player-control-1.md`):

| id | the UI does | why |
|---|---|---|
| P1 | Opportunity Attacks by PCs are a standing choice (the panel's "OAs: take / decline" toggle, default take), not a prompt per attack | an OA happens mid-move inside the runner, which can't stop there to wait for input; declining is a legal choice |
| P2 | A Heroic Opportunity is spent once the turn's Standard Action is used, and gives one more; not while Stunned or Dazed (as the AI's) | VoL §9 says "an extra Standard Action"; spending it earlier would buy nothing |
| P3 | "Open door" = moving into the adjacent door (Move Action + the Simple Action that opens it) — there is no open-without-entering | terrain pass 2: a door is "opened by entering it — a Simple action" |
| P4 | A Combat Maneuver is one adjacent square the PC could step into with its Speed (difficult terrain needs Speed 2); not into a door or pit; Feared: not closer to its source | VoL §5 "a 1-space Combat Maneuver"; the cost of difficult terrain for a 1-space move isn't stated |
| P5 | Between encounters of a carry-over run a human may spend any number of Rallies (no action); the AI never does | VOL_RULES §5: "Never automatic — always the player's choice" — the AI runs were already this way |
| P6 | Not yet the player's choice: teleport squares (Fold Space), the extra targets of a "one or two creatures" power, Charging, free re-rolls (Memory of the Extyn), death saves, a failed Paranoia/Berserk turn — the runner decides as for the AI | pass 1 scope |

## Terrain pass 2 — underground layouts (Cave / Dungeon), 2026-12-29

Door and Pit cells, the Cave and Dungeon generators (`BiomeDefs/Underground.xml`), doors in routing, hold-the-chokepoint
AI. Report: `docs/reports/2026-12-29_terrain-2.md`.

**RULED 2026-12-29 — underground light** (VOL_RULES §5): caves and dungeons are always lit enough to fight — no default
obscurement, no torches, no dark-vision, no time of day in this build. Terrain pass 2b removed the LightObscured that
Dungeon:Ruin put around its breaches (light leaking in doesn't obscure); a breach is now just a broken wall (rubble).
Underground maps carry no obscured cells at all.

**RULED 2026-12-29 — moving through allies** (VOL_RULES §5): a creature may move through an ally's space but may not end
its movement there; never through an enemy's. Terrain pass 2b: routing passes allies' squares at the cell's cost and never
picks one as a destination; a run of allies' squares plus the free square after it is one hop (all affordable this move,
or the walker stays put); Opportunity Attacks are checked for every square left. Before it, PCs queued in 1-wide passages
(35–357 "couldn't reach (blocked)" per 10 fights; the 2b report has the after).

**Interpretations the code makes:**

| id | the code does | why |
|---|---|---|
| T9 | Opening a door costs the opener's Simple Action (one per turn), only on its own turn; with no Simple left it stops in front of the door. Monsters use their Simple Action for it too (monster Simple Actions are otherwise unconverted debt). Doors never close again; no diagonal step through a doorway | the brief: "opened by entering it — a Simple action" |
| T10 | Pit fall = 1d6 Crushing, save for half (VOL_RULES §5 Falling, 1 space); the creature is Prone in the pit, can stand, can attack and be attacked from adjacent squares, cannot walk out; a pit already holding someone is a collision with them | the brief + §5 |
| T11 | A line that runs along an edge, or through a corner point, with a blocking square on **both** sides is blocked (one side still leaves it open, as the corner rule says). Pass 1 let sight through the seam between two wall squares | geometry: VoL_Conditions only says "a line along the edge of an obstacle is not blocked" |
| T12 | Hold the chokepoint: a melee creature whose side is outnumbered (standing foes > standing allies incl. itself) and that can't reach its target goes to a doorway / 1-wide passage square / passage mouth reachable this move (no farther from the foes, by walking, than one square more) and waits there; it fights normally once a foe is in reach | sim tactics |
| T13 | PCs target the nearest enemy they can walk up to (cheapest route), not the nearest as the crow flies | sim tactics; the old choice stalled them behind walls |
| T14 | Passing through allies applies to walking only: forced movement into an ally is still a collision, Charging's straight line still needs empty squares, and backing away (MoveAwayFrom) steps only into empty squares. A walker downed by an Opportunity Attack while passing through allies stays in the last free square it stood in | the ruling covers a creature's own movement; a creature can't be left sharing a square |

## Terrain pass 1 — generated battlemaps (VOL_RULES §5; VoL_Conditions Cover & Concealment), 2026-12-29

Maps (`Core/Maps/<name>.xml`, `BattleMap`), the generator (`MapGenerator`, `BiomeDefs/Biomes.xml`), and the rules in
`CombatGrid`: cheapest-path movement with difficult terrain at 2, line of sight, Cover by the corner rule, Concealment
from obscured squares, collisions into Walls/Obstacles. Report: `docs/reports/2026-12-29_terrain-1.md`.

**Interpretations the code makes (no rule states them — confirm or rule):**

| id | the code does | why |
|---|---|---|
| T1 | "Blocked by an obstacle **or an enemy**": the attacker's enemies (the target's side, the target itself excluded) block cover lines; the attacker's allies don't | VoL_Conditions says "an enemy" without saying whose |
| T2 | **LowCover** blocks a cover line only when it is adjacent to the target; low cover alone gives at most Cover (−2), never Superior | the brief's "Cover to adjacent" |
| T3 | Cover applies to every attack roll from the attacker's square — melee, ranged, close bursts, blasts, lines — but **not an area burst** (its origin square is the target's) | the Cover table has no exclusions; Concealment's does |
| T4 | Line of sight is needed for anything beyond adjacent (ranged, reach 2+, area burst centre, every creature an area catches); adjacent creatures always see each other. Obscured squares never block sight | the brief: "LoS for ranged/area targeting (Walls/Obstacles block)" |
| T5 | A diagonal step may not cut the corner of a Wall or Obstacle (DeepWater corners are fine) | a sim choice: VoL has no squeezing rule (§10 "Squeezing: no rule") |
| T6 | **DeepWater** stops forced movement with no collision (a creature is never pushed into it); forced movement ignores difficult terrain's cost | the brief: DeepWater "impassable, blocks nothing else" |
| T7 | Concealment from a square and the Concealment condition (Stalk) don't add: the worse applies | Partial/Total are degrees, not stacking modifiers |
| T8 | Artillery's firing position maximises (its Cover from the target) − (the target's Cover against its shot) | sim tactics, not a rule |

**The open field changed too.** With no `-biome`/`-map` the map is the old open 16×10 field, but routing is now
cheapest-path and enemies give Cover on it, so the open-field log is not identical to before step 2 (it was through
step 5).

## Pass 8c — the ten §12 rulings of 2026-12-28 (after pass 8b)

One commit; each ruling is a separate change. Every RULING NEEDED note they resolve is gone from the XML.

| ruling | what changed |
|---|---|
| Unavoidable Blow + Crushing passive stack | Miss damage adds each weapon passive's to the ability's own: 2 × POW on a miss (`[MISS DAMAGE] … 30`) |
| Avalanche | `<burst>1</burst>` (the target and every enemy adjacent to Grukka; one roll). New timed buff (`<buffTurns>` + `<buffRegenStat>` / `<buffAdBonus>` / `<buffSaveBonus>` / `<buffAdjacentStartDamage>` / `<buffAdjacentStartCondition>`, `Combatant.Buffs`): starts on use, hit or miss, lasts five of the user's turns (not the one it starts in); Regeneration STA, +1 AD, +1 to all saves; an enemy starting its turn adjacent takes 1[W] + POW and is Slowed until the end of the user's next turn. The old Regeneration-while-on-cooldown is gone |
| Natural-attack types | Snap Slashing → Piercing; Grasping Roots and Entangle Piercing → Crushing; Claw, Frenzy, Bite, Prey, Thorn already matched. Physician's Strike's ongoing takes the weapon's type (`<ongoingWeaponType>`) |
| Alternate Dimensional Knowledge | The passive Vulnerable lands before the attack's own damage (every Void hit on a target that isn't already Vulnerable takes +5) |
| Entropic Leach | `<selfGainDice>` / `<selfGainStat>` / `<damageEqualsGain>`: Skarrix spends a Rally and gains Rally value + 1d6 + INT; the target loses that total as Void (resist / Vulnerable apply). No damage line otherwise, so no crit |
| Void Step | Passive `<moveDefenseBonus>2` / `<moveDefenseSpaces>3`: "AD Bonus (Void Step)" until the start of the next turn once the PC has moved 3+ spaces on its own turn. AD Bonus conditions from different sources now stack (Fold Space + Void Step). The AI doesn't seek it |
| Stalk | Gains Concealment 2 (Partial) until the end of its next turn (`<selfCondition>`) |
| Memory of the Extyn | Free-action trigger on any turn including your own (already so); the AI now uses it on the first miss or failed save each cooldown — no longer only when the die could turn it |
| Battlefield Medicine | Resets Defiance's cooldown on self or an adjacent ally (already so; note updated) |

Seen in the logs: seed 42 (2 encounters) — Void Step 4×, Entropic Leach (Skarrix gains 34, the Champion takes 34 Void),
ADK's Vulnerable before each Void hit, Memory of the Extyn; slot-1 trees first (seeds 42, 7) — Unavoidable Blow misses
for 30, Avalanche on a hit and a miss, its adjacent ticks (Slowed to the end of Grukka's next turn), Regeneration 14,
ending after five of Grukka's turns. Not observed: Stalk (the AI reaches it rarely), Physician's Strike's ongoing.

**Sim after pass 8c (not retuned):** seed 42, 10 encounters — wins 2 of 3, wiped in encounter 3, mean 10.7 rounds;
12 injuries, PC deaths 0 Killing Blow + 4 Life Points exhausted; attacks on Downed PCs 19 %. Seed 7 — wins 3 of 4,
wiped in encounter 4, mean 9.0; 12 injuries, deaths 0 + 4; 9 %.

## Pass 8b — every PC ability does what its sheet says (VOL_RULES §12, 2026-12-28)

Sources: `Two_Handed_v05`, `Crushing_v04`, `Healing_v03_full`, `Void_v04`, the Racial GDD v0.3; §12 wins where
it differs. Every `<!-- Code vs sheet -->` note is gone: each was implemented, or became a
`<!-- RULING NEEDED -->` note (listed below). The mechanics are AbilityDef fields, none matched by name.

| commit | tree | what changed |
|---|---|---|
| `186a424` | Two-Handed | **Simple Actions** (`<action>` Standard/Move/Simple; `TurnBudget.Simple`): Unstoppable. `<pushOnHitWhileOnCooldown>` (Expertise, while on cooldown). `<regenFlat>` while on cooldown (Unstoppable Attacks: Regeneration 3). Devastation and Expertise lose the pushes the sheet doesn't have |
| `7e6e48e` | Crushing | "With a [type] weapon" passives (`<weaponDamageType>` + `<weaponMissDamageStat>` / `<weaponCritBonus>`): miss deals POW, +5 % crit. `<hitsAllies>`: Hammer Slam hits all creatures in Burst 3 |
| `0eb7b14` | Healing | `<allyTarget>` + `<range>` (self or one ally within N; no roll): Get Up and Fight (the target Rallies), Battlefield Medicine (`<resetsDefiance>`: "Second Wind" is Defiance; now CD3 Escalating), Triage (the user's Rally value). A Downed target that regains PD is up. Passive `<saveBonus>`/`<saveBonusAgainst>`: new **Healing_PassiveBonus** (+2 vs ongoing Poison). Untyped ongoing damage is supported (no `<ongoingType>`) |
| `486efc4` | Void | `<conditionEnds>` (incl. `EndOfTargetsNextTurn`) and `<conditionValueStat>` ÷ `<conditionValueDivisor>` (ceil); typed **save penalties** ("Moxie Save Penalty") and "&lt;Defense&gt; Bonus" conditions — the MoxiePenalty special case (RULES_GAP X.11) is gone; `<selfCondition>`; `<teleport>` with Move-action use; `<areaBurst>` within range + `<damageCentreOnly>`; **zones and Concentration** (Combat GDD §8.8: `<zone>`, `<zonePull>`, `<zoneCondition>`; Move Action to sustain; the cooldown starts when it ends); passive `<rangeBonus>` (Wormhole +10, `CombatRunner.ReachOf`); passive Vulnerable `<vulnerableOnMissToo>` / `<vulnerableEnds>` (Alternate Dimensional Knowledge per §12). Darkness of the Void (ceil(INT÷3) to Moxie saves, until the end of your next turn), Fold Space (Move, teleport 5, AD +2), Black Hole (burst 5 within 10, centre-only damage, Slowed + Pull 2, sustained zone) |
| `ef93df3` | Actolia | `<damageFlat>`, `<hitBonusVsTarget>` (Punch: +2 vs the same target until the end of your next turn), `<onHitRepeat>` (Claw: one free second Claw), `<attacksWith>`/`<attackCount>` + `<bonusIfAllHitDice>`/`<bonusIfAllHitStat>` (Crush: 2 Claws, both hit +4d10+STA), passive `<pdBonus>`: new **Unyielding** (+10 PD; Grukka's `<selfCheck>` PD 38/108, Rally value 9/27, by hand) |
| `da89c0c` | Lycopex | **Charging** (Combat GDD §8.7: Move + Standard, straight clear line, +2) with passive `<chargeBonusDice>`/`<chargeCondition>`: new **Predator's Charge**. `<conditionNeedsCS>` (Snap). `<selfMove>` (Stalk moves 3; now kind Cooldown CD3 Escalating). `<alliesAttack>`/`<allyShift>`/`<allyAttackVs>` (Bloodthirsty Pack: 2 allies shift 1 and make their basic attack vs AD). A "Concealment" condition (−Value to melee/ranged attacks against it). Vicious Howl 1d6 + 3 |
| `44afdd0` | Verdanthos | `<conditionCascade>` (Fragrance: Stunned → Dazed → Slowed → ends; no damage line). Grasping Roots / Spore Cloud conditions until the end of your next turn. Thorn Melee 1. Healing Spores: self or an ally within 5 Rallies; **Pc_Mosskin drops `<healsAllies>`** (that tactic healed every turn with no ability behind it). Fix: the attack picker could use an allyTarget ability as an attack |
| `57e0f12` | Extyn | **Re-rolls** (`<rerollOn>` Save/Attack + `<rerollBonusDice>`, action Free; all PC saves go through `CombatRunner.SaveRoll`): Memory of the Extyn. Individuality +2 vs Dominated. Bite/Sting Melee 1 |

Seed 42, 2 encounters, after each tree (log): Two-Handed — Unstoppable as a Simple Action from round 1,
Regeneration 3 ticks, Expertise pushes on later hits; Crushing — the miss passive fires (15 Crushing on a miss);
Hammer Slam fires only with the slot-1 trees listed first (seed 42) — Grukka's racials come first; Healing —
Get Up and Fight / Triage / Battlefield Medicine on self and on Vorn, Vorn healed up from Downed; Void — Black
Hole zone ticks 7 times (pull + Slowed, one collision), sustained 5 rounds, ends with the encounter; Fold Space
teleports Skarrix away and gives AD +2; Actolia — Grukka 108 PD, Crush's two Claws, Punch's +2; Lycopex —
Vorn charges (7 spaces), Bloodthirsty Pack sends Grukka and Mosskin; Verdanthos — Spore Cloud's Dazed, Healing
Spores on allies (Fragrance's cascade seen on seed 6); Extyn — Memory of the Extyn re-rolls 5 misses. Physician's
Strike, Snap and Claw's own repeat never came up (the AI reaches them rarely).

**Sim after pass 8b (not retuned):** seed 42, 10 encounters — wins 2 of 3, wiped in encounter 3, mean 11.0
rounds; 12 injuries, PC deaths 0 Killing Blow + 4 Life Points exhausted; attacks on Downed PCs 22 %. Seed 7 —
wins 3 of 4, wiped in encounter 4, mean 9.8; 12 injuries, deaths 0 + 4; 23 %.

### RULING NEEDED (each has a `<!-- RULING NEEDED -->` note on its AbilityDef)

Pass 8b raised 11; the VOL_RULES §12 rulings of 2026-12-28 closed eight of them (pass 8c, below). Still open:

1. **Black Hole's Slowed** ("no save", no duration), implemented as read: the Hit's lasts until the end of the
   target's next turn; the zone's until the end of the turn it starts in. The zone (the Special) starts on a hit or a miss.
2. **Crush**, implemented as read: its two Claws don't make Claw's own free second Claw.
3. **"Each tree's row-2 base ability"** vs **"NOT the Alone signatures"** (in the pass 8b brief): on every tree
   sheet, row 2 *is* the Alone signature. None added.

### Out of scope (not added)

The "– Alone" signatures at the top of each tree sheet: **Executioner's Focus** (Two-Handed), **Menace** and
**Menacing Fury** (Crushing), **Healing Burst** (Healing), **Collapsing Star** (Void). The Racial GDD has none.
Secreted Resin's construction use (not designed).

### AI shortcuts (sim tactics, not rules)

- Simple abilities: used at the start of the turn whenever off cooldown and not held to one action; a Shielding
  one only if it could raise the current Shielding.
- allyTarget heals: the user or an ally within reach (+ a Move) below 60 % PD or Downed (a Rally needs one to
  spend); the Defiance reset for a Wounded, standing creature with Defiance on cooldown. Never used as attacks.
- Hammer Slam (`<hitsAllies>`): only when no living ally is within the burst (checked before moving).
- Black Hole: centred on the enemy whose burst holds the most enemies; sustained while an enemy is inside; the
  AI **never moves the centre** with a Standard.
- Fold Space: only when adjacent to a standing enemy, to the free square farthest from the enemies.
- Stalk: only when the nearest enemy is beyond a Move and a melee attack.
- Void Step: never sought — it applies when the PC happens to move 3+ spaces.
- Bloodthirsty Pack: only when an ally could attack; allies use their first melee at-will.
- Charging: only a PC with a charge passive (Vorn) charges; no one else does yet.
- Memory of the Extyn: on the first failed save or missed attack each cooldown (pass 8c; it does not save itself
  for death saves).
- The sim's saves against conditions are untyped, so Darkness of the Void's Moxie Save Penalty reaches only
  typed Moxie saves (Injury Table rows, Easy Prey / Finish It). Nothing in the sim deals disease or dominates,
  so the Healing passive's disease half and Individuality's save bonus never fire.

## Pass 8a — PC ability structure (VOL_RULES §7 Engaged, §12 2026-12-28 rulings)

| commit | closed | what changed |
|---|---|---|
| `4964661` | [W] ruling | `<keywords>` on AbilityDef; a `Weapon` ability states only `<weaponDice>N` — die and type from the equipped WeaponDef at resolve time (`CombatAbility.UsesWeapon`). `<weaponDie>`/`<damageType>` on one, or one on a PC with no `<weapon>`, is a load error. New `Weapons_Crushing.xml` Maul (d10 here, d12 since the ruling below); Grukka equips it. Punch is 1[W] in the GDD, so it uses the Maul |
| `1d87bf2` | G10.2 | `<blast>N` (N×N square adjacent to the user; the AI picks the placement with the most enemies, ties to its target), `<line>N` (Bresenham through an enemy, stops at the edge), `<targets>N`. Blasts: Exothermic Reaction, Incessant Buzzing, Vicious Howl, Fragrance. Line 10: Secreted Resin. 2 targets: Grasping Roots, Spore Cloud |
| `7bb0a77` | name hacks | Cleave → `<targets>2`; Unavoidable → `<missDamageStat>POW`; Triage → `<healRallyValue>`; Mosskin's ally heal → PcDef `<healsAllies>`; the monster AI key → `Combatant.AIBehaviour` from the EnemyDef. Log labels `[CLEAVE]` → `[2 TARGETS]`, `[CRUSHING PASSIVE]` → `[MISS DAMAGE]` |
| `de5c1c7` | slots ruling | `<slot>` → `<treeLevel>` (sheet row); PcDef groups are `<li>` lists. Combat Reflexes → `TwoHanded_CombatReflexes` (level 4). Jailbreak added (CD3, 2[W] + POW + 1 per enemy within STA: `<bonusPerEnemyWithin>`) |
| `37f7207` | §7 Engaged | `<engages>` / `<opportunityWhenEngagedMoves>`; Engaged = −2 to hit on attacks that don't include the engager. Prey carries both |
| `0e57a8e` | descriptions | `<description>` = sheet text; 38 `<!-- Code vs sheet (pass 8b) -->` notes replace the old comment-vs-code ones |

Seed-42 log per step (2 encounters): step 1 — two Grukka hits bigger (d6 → d10); step 2 — 981 lines
differ, area attacks catch fewer enemies, encounter 2 lost in round 16 (was won in 12); step 3 —
identical (also seed 7; with the slot-1 trees listed first, only the `[CLEAVE]` label differs);
step 4 — identical (the AI never reaches Jailbreak); step 5 — Prey Engages the Champion, two of its
attacks take −2; step 6 — identical.

**Sim after pass 8a (not retuned):** seed 42 — wins 1 of 2, wiped in encounter 2 (16 rounds), mean
12.5 rounds; 12 injuries, PC deaths 0 Killing Blow + 4 Life Points exhausted. Seed 7 — wins 1 of 2,
wiped in encounter 2 (13 rounds), mean 11.0; 12 injuries, deaths 0 + 4. Attacks on Downed PCs 30 % /
25 % of monster attacks.

**RULED 2026-12-28 (Travis, after pass 8a):**
- **Void is a STA tree.** Voidblast, Darkness of the Void and Black Hole roll STA vs Reflex, Entropic
  Leach STA vs Moxie, as `Void_v04.xlsx` says (damage lines unchanged). **Skarrix (INT 15, STA 2) on a
  STA tree is not a gap:** an INT character on a STA tree is a legitimate bad roll and the sim should
  show it. Don't "fix" his build or the tree.
- **Maul is d12** (the weapons workbook), not the brief's d10.
- **After the ruling (Void STA, Maul d12; not retuned):** seed 42 — wins 3 of 4, wiped in encounter 4,
  mean 9.0 rounds; 12 injuries, deaths 0 Killing Blow + 4 Life Points exhausted; attacks on Downed PCs
  14 %. Seed 7 — wins 1 of 2, wiped in encounter 2, mean 10.0; 12 injuries, deaths 0 + 4; 30 %.
  Skarrix's Void attacks (+2 to hit now): 0 hits in 3 (seed 42) and 0 in 1 (seed 7) — the AI mostly
  uses his racial Bite and cooldowns, so the change reaches him rarely.
- These readings stand as RULED: Punch rolls the equipped weapon; one attack roll per area; Prey's
  two uses as below; Opportunity Attacks use the first melee at-will; Void Step is `treeLevel` 0.

Readings recorded in pass 8a (all RULED above except where noted):
- **Punch** is `1[W] + 1d6 + POW + 1` in the GDD, so it rolls Grukka's Maul.
- **Area attacks keep one attack roll** against the target (or the first enemy in the area), shared by
  every creature in it — the bursts already worked this way. 4E rolls per target.
- **Blast side** (not ruled; sim tactics): the AI places a blast where it catches the most enemies, preferring one that holds its
  chosen target; a placement may run off the grid edge.
- **Prey:** the Standard use attacks *and* Engages (the GDD's Special may mean Engage only); the
  Opportunity use needs Prey off cooldown and puts it on cooldown; the Engagement has no stated end
  (here: until Vorn Engages another, or the encounter ends; no effect while he is Downed).
- **Opportunity Attacks use the first melee at-will**, so Mosskin's OA is Grasping Roots and now hits two
  targets.
- **Void Step** has no row on the Void sheet (Fold Space names it as the "base bonus"): `treeLevel` 0.
- **Defs the sheets list that the PCs don't have:** Unyielding (Actolia passive, +10 PD), Predator's
  Charge (Lycopex passive), the Healing passive (+2 saves vs poison/disease) — added in pass 8b — and each
  tree's row-2 base ability (Executioner's Focus, Menace / Menacing Fury, Healing Burst, Collapsing Star) —
  the "Alone" signatures, out of scope (pass 8b, RULING NEEDED 11).
- **The Void sheet's attacks use STA** — done after the ruling (see above).
- The pass 7 rulings asked for are answered: Combat Reflexes is Two-Handed, slots are `treeLevel`,
  weapons are read.
- `GridVisual` still picks token labels by name (cosmetic, on screen only).

## Pass 7 — PC abilities and builds into XML (refactor, no behaviour change)

| commit | closed | what changed |
|---|---|---|
| `416a042` | data | `AbilityDef` rewritten to mirror the old `AW()`/`CD()` helpers (+ tree, slot, kind, passive bonuses); `AbilityDefs/` — 8 files by tree, 45 actives + 8 passives. Unknown fields are a load error |
| `5d4b6bf` | G1.9 (abilities), CLAUDE.md debt | `PcDef` + `PcDefs/Pc_{Vorn,Grukka,Mosskin,Skarrix}.xml`; `CharacterBuilder.Build(PcDef, level)` = R25 allocation + `PcFormula` + the abilities in def order. No stat or ability literals left in C# |
| `627cd25` | SelfCheck | all four PCs' L1 and L11 numbers in each PcDef's `<selfCheck>`, worked out from the defs by a separate script |
| `363ba45` | comments | each AbilityDef keeps the old C# comment as `<description>`; 32 carry a `<!-- Comment vs code -->` where the text claims more than the code does |

Every step: `sim.ps1 2 42` and `2 7` byte-identical to the baseline logs taken before the pass (the
`Session:` timestamp line aside). A throwaway check also compared all 45 abilities field by field.

**For Travis to rule (data the move had to place):**
- Combat Reflexes (+1 AD, +1 Reflex) had no tree in the C#: placed in **Lycopex, Passive**.
- Slot names: the slot-1 trees' cooldown powers are `Tier1` (the first after Utility: Unstoppable
  Attacks, Hammer Slam, Battlefield Medicine, Entropic Leach), `Tier2` (Surgical Slice) and `Tier3`
  (the CD10). The extra passives are `Passive2` / `Passive3`.
- Weapons (listed, checked to exist, **not read** — abilities carry their own dice): Vorn
  **Greatsword** (d12), Mosskin **Shortsword** (d6). Grukka has none (no Crushing WeaponDef exists;
  the tree's [W] is d6) and Skarrix none.
- **Stalk** is built with CD3Esc but sits with the at-wills, so its cooldown never limits it, and
  a self utility applies no condition, so it never gains Concealment (G10.4). Kept as is.
- The `<!-- Comment vs code -->` notes list 32 abilities that do less than their text — the
  biggest: Punch, Claw, Crush, Bloodthirsty Pack, Memory of the Extyn, Fold Space, Void Step,
  Wormhole, Black Hole, Avalanche, and the healers' self-only Rally powers.

## Pass 6b — what it closed (VOL_RULES §8 and `VOL_INJURY_TABLE.md` §1, RULED 2026-12-16)

| closed | what changed |
|---|---|
| R41 | PC Life Points = 3 + floor(STA ÷ 5) (`PcFormula.LifePoints`): Vorn 3, Skarrix 3, Grukka 5, Mosskin 5. Monsters have no Life Points: `Combatant.Dead` marks death (monster at 0 PD, PC at 0 Life Points or Killing Blow); `BuildEnemy` no longer sets them; `EnemyDef.lifePoints` is flavour |
| R39 | The Life Point that reaches zero is death, no roll; a row that doesn't bring the PC up leaves them Downed and saving — unchanged, now RULED |
| R40 | An attribute never drops below 1 from a condition or injury penalty (`GetStat`) |
| R43 | Pulled thigh (45): −2 to saves vs Prone only; forced-movement clause dropped (XML) |
| R42, R44 | Closed; readings stand (R42: Internal bleeding still can't be stabilised in the sim) |

**Sim after pass 6b (not retuned):** seed 42 — wins 3 of 4, wiped in encounter 4, mean 10.5 rounds; 12 injuries,
PC deaths 0 Killing Blow + 4 Life Points exhausted. Seed 7 — wins 1 of 2, wiped in encounter 2, mean 10.0;
12 injuries, deaths 0 + 4. Attacks on Downed PCs 8 % / 30 % of monster attacks.

## Pass 5 — what it closed (VOL_RULES 2026-12-12 rulings)

| commit | closed | what changed |
|---|---|---|
| `110a51a` | G2.10 band tax | ×0.75 for Brute/Soldier/Skirmisher/Lurker at range and Artillery in melee; Controllers never; Minion flat damage takes no band tax (§B.3). `MonsterMath.SelfCheck` at load |
| `a2e9975` | G2.8, G9.2 (Action Recovery), R30 | Prime Action Recovery: when a Prime ends its turn, Dazed / Stunned / Dominated on it end (before its saves); Elites don't get it. Monster Defiance on a block that carries it (`<defiance>true</defiance>`): no Rally, once per encounter, +0.50 × max PD, +2 all defenses until the start of its next turn; used as the Standard when Wounded (R35). Both checked at load; no Prime or Defiance block is in the sim, so both were checked with a throwaway hook |
| `0e77e31` | §2 auras | `EnemyDef <auras>` → `Combatant.Auras`; a creature ending its turn in an enemy's damage aura takes its damage (R36). `AuraMath`: same-named auras from different creatures stack, never with themselves, binary-state auras once; `AuraMath.SelfCheck`. **No def carries an aura — Gnashing Horde is not in the Instar defs** |
| `970de46` | R27, R29 | Resistance to a multi-typed attack: the lowest (already so since pass 4, now RULED). Collision damage is **Crushing** (resistance applies: Mosskin's Resist 5 Crushing). The grid edge is not a wall — forced movement just stops there, no collision |
| `c06c053` | G4.3 (Skarrix), R32 | Alternate Dimensional is live: every target Skarrix hits gains Vulnerable 5 Void after that hit's damage, save ends, highest-wins |
| `93b4859` | G5.6 (all four), R31 | Defs state the action type: `<action>` Reaction / Interrupt / Free / **Passive** (new). Scatter (Free, OnDeath: shift 1 away from the killer, then dies); Alert Pheromone (Free: Scout + Instar within 10 gain +2 Initiative, re-sorted at the next round; allies shift 1); Carapace Brace (Passive: forced movement 2 shorter); Press the Line (Reaction: adjacent ally dies → shift 1 toward the killer, free Blade Strike if in reach). Alert Pheromone's `triggerCondition` was `OnHit` (= "when it hits" in the runner) though its text says "When hit" — now `OnHitBy`. None is in the sim's encounter; checked with a throwaway encounter |
| `a0389f3` | sim tactics (not a rule) | Monsters don't attack a Downed PC while a standing PC is within reach this turn (Speed + reach); the Downed only when no standing PC is reachable or none is left standing (R38) |

**Sim after pass 5 (not retuned):** seed 42 — wins 2 of 3, wiped in encounter 3 (mean 12.7 rounds); seed 7 —
wins 1 of 2, wiped in encounter 2 (mean 17.0). Attacks on Downed PCs are still 34 % / 39 % of monster attacks,
but 75 of those 77 come after the whole party is Downed: killing a Downed PC takes many rounds (each hit is one
forced death save), so a lost fight ends in a long clean-up. Hit rate vs standing PCs: Champion 51 % / 55 %,
Spitters 65 % / 72 %. Skarrix's passive fired 20 times; Corrosive Shell once.

### What's left after pass 5, and what blocks it

| gap | blocker |
|---|---|
| ~~G8.7 Injury Table on Life Point loss~~ | **closed** by the Injury Table pass (above); 23 rows not representable yet |
| Injury Table recovery (Severe / Major / Trauma / Rest days, healer buildings) | **code + design**: a town / downtime layer; until then every such row lasts the run |
| G2.12 cooldown ×1.5 "never on a power that makes more than one attack" (new in §2) | **ruling**: does Swarm Assault (the Champion and every adjacent ally attack) count? It keeps ×1.5 today (R37) |
| R33 Alert Pheromone stacking; R34 Scatter direction; R35 monster Defiance AI; R36 aura shape | **ruling** each (code made a choice; see the rulings table) |
| Binary-state auras (Concealment, immunity) | no content, and no concealment rule in the sim |

## Pass 4 — what it closed (the remaining rules)

| commit | closed | what changed |
|---|---|---|
| `6dc0533` | G4.2, G4.3 (rule) | `DamageMath`: an attack may deal several types ("Fire · Poison"); resistance only if **every** type is resisted (then the lowest, R27); untyped damage never resisted. Vulnerable (innate or a `Vulnerable <type>` condition) and Shielding are highest-wins; damage comes off Shielding before PD. Multi-typed monster attacks load. `DamageMath.SelfCheck` at load. No def uses Phantom/Mechanid, so the packages (G4.6) and Immune (G4.7) were not added |
| `41604e6` | G5.6 (Corrosive Shell, Rally the Swarm) | Triggered abilities reach the Combatant. Interrupt / Reaction / "as a free action" (Free, RULED 2026-12-09) from the text; no type = Reaction. Immediates: one per creature per round, never on its own turn, not while Downed, Dazed (RULED 2026-12-09) or Stunned; Interrupts resolve before the attack roll and can invalidate it, Reactions after. Corrosive Shell = Reaction: melee attacker takes the Spitter's INT (8) Acid. Rally the Swarm = Free: every Champion hit, allies within 5 shift 1. summary.json gains per-encounter `events` |
| `7e33988` | G9.1, G9.2 (not Action Recovery) | Heroic Opportunities: PCs 1 per Expedition (the run), Elite 1 / Prime 2 per encounter. Spent at the end of the turn for an extra Standard Action when an attack from where it stands would Down a standing PC or kill a monster at average damage (R28). Prime Action Recovery not in VOL_RULES — skipped (R30) |
| `ae43b1f` | G5.9 | DEFEND: Standard, +4 all four defenses until the start of your next turn, ends when you attack. AI: a Wounded PC whose Standard would otherwise do nothing Defends |
| `ddceb4c` | G5.8 (collision) | Forced movement stopped by a creature or the grid edge: 1d6 per prevented space, save for half; the creature hit takes the full roll, no save. Untyped; the edge counts as a wall (R29). Restrained still can't be force-moved. Falling needs elevation (none on the grid) |
| — (no change) | G5.5 wording | Artillery backing away from melee **already** provokes (pass 2, `6e7ee00`: `MoveAwayFrom` runs the OA hook each step). Seed 7: Spitter-2 "backs away 5" draws OAs from Vorn and Skarrix. Only the row's text was stale |
| `8a977d2` | G8.6 | A successful death save logs "success - still Downed" |
| `4d3378b` | CLAUDE.md debt | Brace-named Defs folder and `Assets/Streaming Assets/` deleted with their `.meta` |

**Sim after pass 4 (not retuned):** seed 42 — party wins 2 of 3, wiped in encounter 3 (mean 11.0 rounds);
seed 7 — wins 4 of 5, wiped in encounter 5 (mean 10.8). Monster hit rate vs the party: Champion 52 % / 67 %,
Spitters 66 % / 62 %; 35–43 % of monster attacks are against Downed (Helpless, CS +2) PCs.

### Still open from pass 4 (carried into pass 5's list above)

Pass 5 closed G9.2 Action Recovery (R30), the four triggers (R31) and Skarrix's passive (R32). Still open:

| gap | blocker |
|---|---|
| G3.1 "POW vs AD or AGI vs Reflex" keeps only the first pairing | none — code task (parse both pairings) |
| G3.5 start-of-turn saves given to Primes, not UNBOUND | none — code task (no UNBOUND/Prime content) |
| G4.4 weapon attacks take type from the weapon Group | PC abilities move to XML (CLAUDE.md debt; out of scope) |
| G4.5 Poison category Elemental → Other | none — data fix |
| G4.6 / G4.7 Phantom, Mechanid packages; Immune | no content uses them |
| G5.4 Simple and Free Actions | none — code task (action budget); changes who acts when → ask first |
| G5.7 Combat Maneuver (shift) as a PC/monster choice | AI decision rules (only Rally the Swarm shifts today) |
| G5.11 Running, Charging | GDD §8.6 / §8.7 text not in VOL_RULES |
| G5.12, G10.3, G10.4 terrain, size, cover/concealment; falling | grid has no terrain, elevation or sizes |
| G6.3 monster encounter/daily powers | no such monster content |
| G7.10–G7.12 unused conditions; ConditionDefs | no content uses them |
| G8.3 Rally spending between encounters | needs a player-choice policy for the sim (never automatic, §8) |
| G8.5 healing a Downed PC | none — Mosskin's heal filters Downed PCs out; code task |
| G10.1, G10.2 PC reach guesses; blasts/lines as bursts | PC abilities move to XML |
| G11.1 envelope-aware low-damage check | none — headless summary task |
| X.7, X.9, X.11–X.13, X.16, X.17 | unruled behaviours; see the X table |

## Pass 3 — what it closed (stat derivation)

| commit | closed | what changed |
|---|---|---|
| `a8c7fff` | G1.1, G1.2, G1.4, G1.10 (PCs) | PcFormula: Defence Formula for the three, AD with armour bonus and Max-AGI cap (uncapped: no armour carries one, R22), PD 20 + 2 STA + 5 (L−1), initiative d20 + PER÷3, Rallies. Attributes 34 at L11 from RaceDef + allocation (R25) |
| `6c25502` | G2.1–G2.5, G2.7 (all but HO), G2.8 (PD ×4, 3 attacks, +5 saves), G2.9, G2.10 (modifiers), R10, R20 | `MonsterMath`: AD, hard/middling/easy, PD, damage per hit with recharge/multi-target/Artillery-melee modifiers, attack rows (UNDER REVIEW, one line each), tier traits. `EnemyDef.level` required (= dungeonLevel). ~~Monster attributes are flavour (0 on the Combatant)~~ — wrong, reverted in pass 3b |
| `47608f2` | X.1, X.2 | PC +1 to hit and +2 damage removed |
| `d32ab42` | X.8, G3.3/G8.4 in practice | Monsters target Downed PCs; hits crit (Helpless). Damage to an already-Downed PC does nothing — R21 (pass 3b: now forces a death save) |
| pass 3b | R21, R23, R24 (crit) | VOL_RULES §2 corrected: monster attributes are real. Restored on the Combatant from the EnemyDef (still never used for defenses/PD/attack/damage); Life Points = STA; "Ongoing INT Acid" uses the monster's INT (Spitter: 8); `MonsterMath.OngoingFromEnvelope` removed. Damage to a Downed PC is applied and forces an immediate death save (§8). Monster crit flat 5 % |
| `3edf4cb` | G1.7, G1.8, G1.9 (numbers) | Speed = RaceDef.baseSpeed + armour; no stat literals left in CharacterBuilder; `SelfCheck` asserts Vorn L1 against the formula at load. PC *abilities* are still in code (CLAUDE.md debt) |

**L11 numbers now:** PCs (AD / Reflex / Metal / Moxie, PD, Speed) — Vorn 30/27/25/26, 72, 7 · Grukka 28/24/27/24, 98, 6 ·
Mosskin 26/26/26/25, 94, 7 · Skarrix 25/27/24/26, 74, 8. Champion (Soldier Elite) AD 26, Metal 28 / Moxie 24 /
Reflex 21, PD 128, +18 vs AD / +15 vs the three, 2 attacks. Spitter (Artillery) AD 22, Moxie 28 / Reflex 24 /
Metal 21, PD 51, ranged +20 vs AD / +17 vs the three.

**Sim after pass 3 (not retuned):** seed 42 — party wins 5 of 6, wiped in encounter 6 (16 rounds); seed 7 —
wins 2 of 3, wiped in encounter 3 (29 rounds). Monster hit rate vs the party: Champion 56 % / 61 %, Spitters
63 % / 65 % (target ≈ 55 %; includes CS +2 against Prone/Downed PCs).

## Pass 2 — what it closed (conditions and action economy)

| commit | closed | what changed |
|---|---|---|
| `736a3fe` | G3.4, G7.13 | *Save ends* = d20 11+ at the **end of the affected creature's turn**; success removes it. Stated durations ("until the end/start of X's next turn") use that boundary instead. Nothing expires at end of round. `TickConditions`/`RoundsRemaining` gone |
| `4c88a29` | G3.6, G7.1–G7.9, G7.14, G5.10, G3.3, G8.4 | Dazed (one action, CS, no OAs), Stunned (no actions, CS, can't flank), Immobilized (no move, still acts), Restrained (CS, no move, −2 attacks), Slowed (Speed 2), Prone (CS, −2 attacks, +2 defenses vs non-adjacent, standing = whole Move), Weakened (half damage), Blinded (−5, CS, can't flank), Helpless (all hits crit; Downed counts as Helpless). Feared: moves away at full Speed by the most direct route, never closer, stays put if cornered. CS = +2 to hit from flanking or a condition |
| `576bfc7` | X.10, R12 | Ongoing N [type] at start of turn (resist applies per tick, save ends; same type highest, different types stack), incl. monster description text. Regeneration N at start of turn, not while Downed |
| `ac8728f` | G3.2, G3.7 | Hit first, then crit on a hit only at 5 % + floor(CUN×2÷7); crit = max damage (dice at max + modifiers); natural 20 not special |
| `a2b089c` | X.19 (and the "No damage" half of the Shove data note) | No damage line → zero damage on a hit (no min-1, no PC +2). Also fixed: "Push1"-style forced movement was never parsed, so nothing was ever pushed/pulled |
| `b94c691` | G5.3 | Standard Action spent as a second Move when one Move can't reach (monster AI and PCs) |
| `6e7ee00` | G5.5; G10.1 for PCs (stated reaches) | OAs: leaving adjacency voluntarily or a ranged attack while adjacent; one per enemy turn; not by forced movement; Dazed/Stunned/Downed can't make them; melee basic at full bonus. PC abilities with a stated Melee/Close/Range now use it |
| `6671a9b` | G8.2, G1.5, G1.6, G8.1 | Defiance (Standard, CD 5, spend a Rally, +Rally value, +2 all defenses until start of next turn, not while Downed); Rally value = maxPD÷4; Rallies = 5 + highest÷3 |

**Seed 42 (2 encounters) after pass 2:** Party wins both, 15 and 10 rounds; saves, CS, Prone/stand-up,
Feared flight, Ongoing Acid ticks, max-damage crits, second-Move, OAs and Defiance all appear in the log.

**Flags from pass 2 (R16–R19 — all RULED 2026-12-08, closed):** no stated duration → save ends; Feared vs Metal (§7)
vs Chest Thump vs Moxie (§12); Aggression Weakened vs −2 attacks; §3 doesn't yet state the crit order the
pass-2 brief gave (hit first, then crit).

**Now more visible:** with the Spitters acting, Acid Volley's Weakened on PCs (G7.7) and their missing
Corrosive Shell (G5.6) matter more; monsters that can't reach after one Move now say "couldn't reach",
because a Standard can't be spent as a second Move (G5.3).

**Scope:**
- **Code:** everything in `Assets/Scripts`. Under `Combat/` that's `CombatRunner`, `Combatant`,
  `CharacterBuilder`, `CombatGrid`, `GridPosition` and `AIBehaviour`; plus `Abilities/AbilityEffectSystem`,
  `Defs/*` and `Database/DefLoader`.
- **Defs:** every XML file under `Assets/StreamingAssets/Data/Core/Defs`.
- **Paths:** file references are relative to `Assets/Scripts/Combat/` unless they say otherwise.

**Severity:**
- **HIGH:** changes who wins or how much damage lands.
- **MEDIUM:** wrong, but rarely matters, or matters only for content the sim doesn't run yet.
- **LOW:** naming or flavour.

**What the sim actually runs:**
- **Party:** four hard-coded level-11 PCs.
- **Enemies:** one Champion (`Instar_Soldier_T3_Elite`) and two Spitters (`Instar_Spitter_T3_Standard`),
  fixed in `CombatRunner.BuildEncounter` (`CombatRunner.cs:771`).
- **Severity basis:** severities are judged against that encounter. Evidence comes from the seed-42
  headless run (`.\sim.ps1 10 42`).

**Assumptions** (these need a ruling too — see the last section):
- **Monster level:** `EnemyDef.dungeonLevel` is taken as the monster's Level, since there is no level field.
- **Monster role:** ~~EnemyDefs have no role field~~ — RULED and added in pass 1 (`<role>`): Soldier caste =
  Soldier, Spitter = Artillery.
- **Rounding:** VOL_RULES gives none, so results are rounded down.

---

## Top of the list (HIGH, by likely impact)

| # | gap | where |
|---|---|---|
| ~~G2.1~~ | ~~Monster numbers from attributes~~ — **CLOSED (pass 3)** | `CombatRunner.BuildEnemy`, `Instar_Tier1.xml` |
| ~~G1.2~~ | ~~PC defenses off the Defence Formula~~ — **CLOSED (pass 3)** | `CharacterBuilder.cs` (per PC) |
| ~~G6.1~~ | ~~A monster recharge power is never spent~~ — **CLOSED (pass 1)** | |
| ~~G2.6~~ | ~~`2d8`/`3d8` roll as `1d8`~~ — **CLOSED (pass 1)** | |
| ~~G5.1~~ | ~~A monster's Move action moves 0 spaces~~ — **CLOSED (pass 1)** | |
| ~~G1.4~~ | ~~PC PD off-formula~~ — **CLOSED (pass 3)** | `CharacterBuilder.cs` (per PC) |
| ~~G7.x~~ | ~~Conditions inert~~ — **CLOSED (pass 2)** | |
| ~~X.1–X.3~~ | ~~PC +1/+2; Mosskin's heal~~ — **CLOSED (pass 3; X.3 RULED intended)** | `CombatRunner.cs:472,534,299-311` |
| ~~G3.4~~ | ~~No saving throws~~ — **CLOSED (pass 2)** | |
| ~~G9.1~~ | ~~No Heroic Opportunities~~ — **CLOSED (pass 4)**; Prime Action Recovery still open (R30) | — |

---

## Gaps by VOL_RULES section

### §1 Attributes and derived numbers (LOCKED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G1.1 — **CLOSED (pass 3)** | `CharacterBuilder.cs:114,188,266,350` | Level-11 PCs have 15 attribute points each, from the old "+1 at L3/6/9" progression in the comments | baseline 6 + species 6 + 2 free + 2 per level → **34** at L11 | HIGH |
| G1.2 — **CLOSED (pass 3)** | `CharacterBuilder.cs:116-119, 189-192, 267-270, 351-354` | Every defense is **10 + attribute** (+ armour). AD / Reflex / Metal / Moxie: Vorn 19/16/12/14, Grukka 16/12/17/11, Mosskin 13/14/15/12, Skarrix 12/16/12/14 | **Defence Formula** (RULED revision): 14 + (L−1) + floor(attr ÷ 5), AD adds min(AGI ÷ 5, armour cap) + armour. With the code's own attributes at L11: Vorn 28/25/24/24, Grukka 28/24/25/24, Mosskin 26/24/25/24, Skarrix 25/25/24/24 — **8 to 13 higher** | HIGH |
| ~~G1.3~~ | — | ~~Metal = 10 + max(POW, STA)~~ | **RULED: the attribute choice is correct** (Reflex max(AGI, INT), Metal max(POW, STA), Moxie max(CUN, PER)). The base is wrong — folded into G1.2 | — |
| G1.4 — **CLOSED (pass 3)** | `CharacterBuilder.cs:122,195,273,357` | PD hard-coded from old dice: Vorn 91, Grukka 123, Mosskin 134, Skarrix 102 | **20 + 2×STA + 5×(L−1)**. With the code's STA: 72 / 78 / 80 / 74. With rule-correct attributes STA rises, but the gap stays large | HIGH |
| G1.5 — **CLOSED (pass 2, `6671a9b`)** | `CharacterBuilder.cs:125,198,276,360` | Rally value = maxPD/4 + STA + 11: 34 / 45 / 49 / 38 | **maxPD ÷ 4**: 22 / 30 / 33 / 25, on the code's own maxPD | HIGH |
| G1.6 — **CLOSED (pass 2, `6671a9b`)** | `CharacterBuilder.cs:124,197,275,359` | Rallies = max(STA, 2): 2 / 4 / 5 / 2 | **5 + highest attribute ÷ 3**: 6 / 7 / 6 / 7 | HIGH |
| G1.7 — **CLOSED (pass 3)** | `CharacterBuilder.cs:277` | Mosskin (Verdanthos) Speed 8. Armour is +2 AD, which fits Gambeson (Extra Light, +2 Speed) | Verdanthos 5 + Extra Light 2 = **7** | MEDIUM |
| G1.8 — **CLOSED (pass 3)** | `RaceDef_EnemyDef.cs:11-79`, `Races_All.xml` | RaceDef has no base Speed; Speed is a hand-set number per PC | Speed by species (Verdanthos 5, Theranyx 7, others 6) plus armour | LOW |
| G1.9 — **CLOSED (stats pass 3; abilities and builds pass 7: `AbilityDefs/`, `PcDefs/`)** | `CharacterBuilder.cs:*` (all PCs) | PCs are built in code, not from RaceDef + ArmourDef + level; the AD, Speed and PD formulas are never applied | stats are derived by the §1 formulas | MEDIUM (structural: the cause of G1.1–1.8) |
| G1.10 — **CLOSED (pass 3)** | `Combatant.cs` (`Initiative`); `CombatRunner.RunCombat` | Initiative = d20 + AGI + PER (was X.6) | **d20 + floor(PER ÷ 3)**; AGI does not contribute. Monster initiative not yet rebuilt | MEDIUM |

Correct already: which attribute each defense uses (max of the pair). Vorn's +1 AD / +1 Reflex from
Combat Reflexes is a passive, not a gap.

### §2 Monster numbers from Level + Role + Tier (LOCKED; attack rows UNDER REVIEW → see rulings)

Target at L11 (STEP 1):
- **Soldier:** AD 26 · Metal / Moxie / Reflex 28 / 24 / 21 · PD 64 (Elite 128) · damage/hit ≈ 13.5.
- **Artillery:** AD 22 · Moxie / Reflex / Metal 28 / 24 / 21 · PD 52 · damage/hit ≈ 19.5.

| id | code | now | rule | sev |
|---|---|---|---|---|
| G2.1 — **CLOSED (pass 3)** | `CombatRunner.cs:788-794`; `RaceDef_EnemyDef.cs:109-125`; `Instar_Tier1.xml` | Every monster number is read from hand-entered XML: pow…per, ad/reflex/moxie/metal, pd. Damage is "die + attribute" | **Monsters are not built from attributes.** All numbers come from Level, Role and Tier | HIGH |
| G2.2 — **CLOSED (pass 3)** | `Instar_Tier1.xml:335-340, 409-415, 573-578` | Veteran Soldier AD 18, R/M/M 14/14/16, PD 28. Champion AD 19, 14/14/17, PD 56. Spitter AD 16, R/M/M 18/16/14, PD 24 | Soldier AD 26, 21/24/28, PD 64; Elite PD 128. Artillery AD 22, 24/28/21, PD 52 | HIGH |
| G2.3 — **CLOSED (pass 3)** | `RaceDef_EnemyDef.cs` (`EnemyDef`) | ~~No Role field~~ — role **added and required in pass 1**. Still no Level (only `dungeonLevel`), and nothing reads the role except the Artillery AI | Role drives defenses, PD, damage and hard/middling/easy defense | HIGH (the root cause of G2.2) |
| G2.4 — **CLOSED (pass 3)** | `Instar_Tier1.xml:428-461, 589-622` | Damage per hit (as written): Champion 2d8+6 (15), Spitter Acid Spit 1d8+8 (12.5) | Soldier ≈ 13.5; Artillery ≈ 19.5 | HIGH |
| G2.5 — **CLOSED (pass 3)** | `Instar_Tier1.xml:458-461, 619-623` | Recharge powers deal the same as at-wills: Swarm Assault = Champion Strike = 2d8+6 | recharge/encounter power **×1.5** damage | HIGH |
| G2.6 — **CLOSED (pass 1, `07a9765`)** | `CombatRunner.cs:757` (`ExtractDie`) | The dice parser knows only `2d6`/`2d4` as multi-dice; `2d8`, `3d8`, `2d10`, `4d10` match `d8`/`d10` and roll **one** die (`WeaponDieCount = 1`, `:823,834`). Champion Strike, Swarm Assault, Crushing Charge and Acid Volley lose half or more of their dice. Seed 42: the highest of 21 non-crit Swarm Assault hits was 13 (1d8+6 max 14) | damage as the rule's numbers (and the XML) state | HIGH (bug) |
| G2.7 — **CLOSED (pass 3) except Heroic Opportunity (G9.2)** | `CombatRunner.cs` (no tier handling except PD from XML and Prime saves) | Elite: no second attack per round, no +2 saves, no Heroic Opportunity | Elite: PD×2, **2 attacks per round**, +2 saves, 1 HO | HIGH |
| G2.8 — **CLOSED (pass 3: PD ×4, 3 attacks, +5 saves; pass 4: HO; pass 5: Action Recovery)** | `CombatRunner.cs:279-281`; `RaceDef_EnemyDef.cs:170-174` | Prime: saves vs every condition at the start of its turn, with no bonus | Prime: PD×4, 3 attacks per round, **+5 saves**, 2 HO, Action Recovery. Start-of-turn saves are an `UNBOUND` trait (§3), not a Prime one | MEDIUM (no Primes in the sim) |
| G2.9 — **CLOSED (pass 3)** | `Instar_Tier1.xml:49`; `CombatRunner.cs:484-487` | Tier-1 minion fixed damage 3 at L1 | Minion damage = half baseline, flat: (4+1)/2 = 2.5 | MEDIUM (no minions in the sim) |
| G2.10 — **CLOSED for the modifiers (pass 3; band tax for every role, pass 5); area shapes are G10.2** | `CombatRunner.cs:504-513` | No multi-target modifier on monster area attacks (none exist yet in the sim) | multi-target **−2 to hit, ×0.75 damage**; Artillery melee ×0.75 | MEDIUM |
| G2.11 — **moot (pass 3): the XML pd is flavour now** | `Instar_Tier1.xml:414` | Comment: "Elite = ×4 PD of Tier 1 Standard" | Elite = PD ×2 of the same-level Standard | LOW (comment) |
| G2.12 (new, pass 5) | `MonsterMath.DamagePerHit`; `CombatRunner.SetMonsterDamage` | Every cooldown power gets ×1.5, including Swarm Assault | cooldown ×1.5 on **Standard-Action powers only, never on a power that makes more than one attack** (§2, 2026-12-12). Whether Swarm Assault counts is R37 | MEDIUM (Champion damage) |

### §3 The attack roll (LOCKED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G3.1 | `CombatRunner.cs:811-813` (`ParseAbility`) | `"POW vs AD or AGI vs Reflex"` is split on `" vs "`; only `POW vs AD` survives, so the second pairing is silently dropped (Champion Strike, Blade Strike) | the attacker chooses the **most favourable pairing** the ability allows | MEDIUM (~±5–15 % hit chance per target) |
| G3.2 — **CLOSED (pass 2, `ac8728f`)** | `CombatRunner.ResolveAttack` (`isCrit`) | Crit = flat 5 % random roll **on a hit** (`Random.value < 0.05f`); CUN plays no part | **5 % + floor((CUN × 2) ÷ 7)** % (RULED revision; 15 % at the attribute ceiling), CUN applies to every attack | MEDIUM |
| G3.7 — **CLOSED (pass 2, `ac8728f`)** | `CombatRunner.ResolveAttack` (`dmg *= 2`) | A crit doubles the whole damage roll, stat bonus included (was X.4) | a crit deals **maximum damage**: all dice at max, plus modifiers (VOL_RULES §3, RULED 2026-12-08) | MEDIUM |
| G3.3 — **CLOSED (pass 2, `4c88a29`: Downed counts as Helpless)** | `CombatRunner.cs:495`; nothing applies Helpless | Helpless → crit is implemented, but no code ever applies Helpless (Downed should, §8) | every hit against a Helpless target crits | MEDIUM (enemies never target Downed PCs; see X.8) |
| G3.4 — **CLOSED (pass 2, `736a3fe`)** | `Combatant.cs:51-59`; `CombatRunner.cs:256-258` | **No saving throws** for *save ends*. Every condition is removed by a duration counter at the end of the **round** (duration 1, `CombatRunner.cs:543`), so a condition applied after the target's turn expires before the target ever acts under it | *save ends* = d20 11+ at the **end of the affected creature's turn** | HIGH (decides whether Stunned/Immobilized do anything) |
| G3.5 | `CombatRunner.cs:279-281` | Start-of-turn saves are given to Primes | start-of-turn saves are for `UNBOUND (…)` creatures | MEDIUM |
| G3.6 — **CLOSED (pass 2, `4c88a29`)** | `CombatRunner.cs:473`; `CombatGrid.cs:113-159` | Combat Superiority only from flanking; Dazed, Stunned, Restrained, Prone, Blinded, Helpless and Unconscious grant none. Stunned/Blinded allies still count for flanking | CS (+2 to hit, RULED) from those conditions too; Stunned and Blinded **cannot flank** | HIGH |

Correct already: d20 + stat ≥ defense to hit (`CombatRunner.cs:469-475`), and saves are d20 11+ (`Combatant.cs:61`).

### §4 Damage types and resistance (LOCKED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G4.1 — **CLOSED (pass 1, `7ce71c9`)** | `CombatRunner.cs:759` (`ExtractDmgType`) | Parser knows 8 types. **Acid, Air, Earth, Electricity, Star and Water fall back to Slashing**: the Spitter's Acid attacks resolve as Slashing, so Mosskin's Resist 5 Slashing applies to them | 14 types, as declared | HIGH (bug) |
| G4.2 — **CLOSED (pass 4, `6dc0533`)** | `Combatant.cs:32-33`, `CombatAbility.DamageType` (single string) | An attack has exactly one type; the all-types resistance rule can't be expressed. Since pass 1, a multi-typed monster formula is refused when the encounter is built rather than silently losing a type | resistance applies only if the target resists **every** type the attack deals; dual-typing bypasses | MEDIUM (no dual-typed content yet) |
| G4.3 — **CLOSED (pass 4, `6dc0533`: the rule; pass 5, `c06c053`: Skarrix's passive)** | `Combatant.cs:132-136` (fields exist), never read | Vulnerable not implemented. Skarrix's "Vulnerability 5 Void on hit" passive (`CharacterBuilder.cs:392`) is a comment | Vulnerable, highest-wins; `Vulnerable N all` is a floor | MEDIUM |
| G4.4 | `AbilityDefs/*.xml`; `WeaponDef.cs:15` | PC weapon attacks state their type per ability (`<damageType>`); the PcDef's `<weapon>` is not read. WeaponDef is never used and has `damageType`, not `Group` | a weapon attack takes its type **from the weapon (its Group)**; ability text never names one | MEDIUM (values happen to agree today) |
| G4.5 | `DamageTypes_All.xml:102` | Poison `category` = Elemental | Poison is **Other** (with Mind) | LOW |
| G4.6 | — | No Phantom/Mechanid packages | Phantom: natural Void, Immune Disease/Poison, Resist 10 Void, Vuln 5 Star; Mechanid: Immune Disease/Poison | LOW (no such creatures) |
| G4.7 | — | No Immune keyword at all (only Resist) | packages use Immune | LOW |

Correct already: Shielding is highest-wins (`CombatRunner.cs:580-590, 632-641`) and comes off before PD
(`CombatRunner.cs:677`). The 14 DamageTypeDefs exist.

Instar damage type is **per attack** (RULED 2026-12-08, R4 closed): Piercing stingers, Crushing mandibles
and charge, Acid for the Spitter, as the defs declare (VOL_RULES §4).

### §5 Action economy (STATED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G5.1 — **CLOSED (pass 1, `aacc0e1`)** | `AIBehaviour.cs:109-111, 164, 213, 315`; `CombatRunner.cs:428-429`; `CombatGrid.cs:207-214` | A monster Move decision targets the next square (`StepToward`), and `MoveToward` stops 1 square from its destination. **The monster never moves.** Seed 42: 68 move decisions, 0 moves | Move = up to your Speed | HIGH (bug) |
| G5.2 — **CLOSED (pass 1, `aacc0e1`)** | `AIBehaviour.cs:209`; `CombatRunner.cs:717-719` | Predator AI (Spitters) attacks only when adjacent, even with a "Range 8" power | ranged powers use their range | HIGH (with G5.1, the Spitters barely act) |
| G5.3 — **CLOSED (pass 2, `b94c691`)** | `CombatRunner.PlayerTurn`, `EnemyTurn` | A PC who can't reach after moving ends the turn ("moved but still out of range"); since pass 1 monsters do the same ("couldn't reach"). A Standard can't become a second Move | Standard may be spent as a **second Move** | MEDIUM |
| G5.4 | — | No Simple Action, no Free Actions; each turn is move plus one power | Standard + Move + Simple (once per round) + Free | MEDIUM |
| G5.5 — **CLOSED (pass 2, `6e7ee00`)** | — | No Opportunity Attacks. Artillery backing out of adjacency now provokes (checked in pass 4: `MoveAwayFrom` calls the OA hook) | OAs: any number per round, max one per enemy turn; provoked by leaving adjacency voluntarily or by a ranged attack while adjacent; CMs, teleports and forced movement never provoke; Dazed/Stunned/Surprised can't make them | MEDIUM |
| G5.6 — **CLOSED (pass 4, `41604e6`: Corrosive Shell, Rally the Swarm; pass 5, `93b4859`: Scatter, Alert Pheromone, Carapace Brace, Press the Line)** | — | No Immediate Actions. EnemyDef `triggeredAbilities` are loaded but **never given to the Combatant** (`CombatRunner.cs:788-794`): Corrosive Shell (8 Acid to every melee attacker of a Spitter), Rally the Swarm and Press the Line never fire | Immediate Interrupt/Reaction, one per round, not on your own turn; untyped triggers = Reactions | HIGH (Corrosive Shell is damage that should land) |
| G5.7 | — | No Combat Maneuver (shift) | 1-space CM instead of a Move; doesn't provoke | LOW (matters once G5.5 exists) |
| G5.8 — **CLOSED (pass 4, `ddceb4c`): collision** (Crushing, edge not a wall: pass 5); falling has no elevation to fall from; Slide is still a Pull | `CombatGrid.cs:259-299` | Forced movement stops at an obstacle with no damage; Slide is implemented as a Pull | Collision 1d6 per space prevented (save half; the obstacle takes the same, saves for none); Falling 1d6 per space | MEDIUM |
| G5.9 — **CLOSED (pass 4, `ae43b1f`)** | — | No DEFEND action | universal Standard: +4 all four defenses until your next turn; ends if you attack | MEDIUM |
| G5.10 — **CLOSED (pass 2, `4c88a29`)** | — | Prone has no effect, so standing costs nothing (see G7.6) | standing from Prone costs the **whole Move Action** | MEDIUM |
| G5.11 | — | No Running, no Charging (Crushing Charge's "charges up to 4 spaces" is description only) | per GDD §8.6 / §8.7 | MEDIUM |
| G5.12 | — | No terrain on the grid | one undifferentiated difficult terrain | LOW |

Correct already: forced movement doesn't provoke (it bypasses the OA hook since pass 2); Restrained can't be force-moved
(`CombatGrid.cs:262`); movement isn't split around the Standard.

### §6 Cooldowns and recharge (STATED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G6.1 — **CLOSED (pass 1, `600f043`)** | `Combatant.cs:152-164` (`Use`); `CombatRunner.cs:796-806` (`ParseAbility` leaves `CooldownType` = "AtWill"); `AIBehaviour.cs:118` | After a monster uses a recharge power, `Use()` does nothing for CooldownType "AtWill", so `IsAvailable` stays true. **Once recharged it is available every turn.** Only AI_Scout clears it by hand (`AIBehaviour.cs:296`). Seed 42: Champion used Swarm Assault 45 times off 17 recharges | a used recharge power is spent until it recharges | HIGH (bug) |
| G6.2 — **CLOSED (pass 1, `600f043`)** | `RaceDef_EnemyDef.cs` (`EnemyRechargeAbility`); `Instar_Tier1.xml` (`rechargeOn` 5/6) | Defs store 4E-style "recharge on 5–6 / 6"; now converted at load by the ladder. The XML still says `rechargeOn` (`<cooldown>N</cooldown>` is also accepted) | the converted ladder: 5–6 → **CD 3**, 6 → **CD 6**, a countdown (RULED) | — |
| G6.3 | — | No encounter-power / daily distinction on monsters | 4E encounter = CD 3 player / **CD 6 monster**; daily = CD 10 | LOW (no monster encounter powers in the defs) |

Correct since pass 1: nobody rolls recharge; every cooldown, PC or monster, is set to N on use, ticks
once per round (end of round) and is usable at 0 (`CombatAbility.Use`, `CombatRunner.RunCombat`). A CD 3
power used in round 1 is usable again in round 4 (R13). `CD3Esc` escalates. Cooldowns carry over between
encounters (a CD 10 outlasts one).

### §7 Conditions (every one must be applied mechanically)

**Pass 2 (`736a3fe`, `4c88a29`):** G7.1–G7.9, G7.13 and G7.14 are CLOSED. Conditions are checked on every
creature's turn through `Combatant` helpers (`CombatSuperiorityReason`, `CanMove`, `EffectiveSpeed`,
`CanFlank`, `CanTakeOpportunityActions`, `AttackPenalty`, `IsHelpless`) and the `TurnBudget`. The "now"
column below is the pre-pass-2 state.

| id | condition | applied by (sim content) | now | rule | sev |
|---|---|---|---|---|---|
| G7.1 — **CLOSED (pass 2)** | **Dazed** | Spore Cloud, Incessant Buzzing | inert | grants CS · 1 action · no Opportunity Actions | HIGH |
| G7.2 — **CLOSED (pass 2)** | **Stunned** | Fragrance | enemy skips its whole turn ✓; PCs unaffected; no CS; can still flank | grants CS · no actions · cannot flank | MEDIUM |
| G7.3 — **CLOSED (pass 2)** | **Immobilized** | Grasping Roots (Mosskin at-will), Secreted Resin | enemy **skips its whole turn** (`CombatRunner.cs:371`) | cannot move; **can still act** (and teleport; may be force-moved) | HIGH |
| G7.4 — **CLOSED (pass 2)** | **Restrained** | — | blocks forced movement ✓; nothing else | CS · Immobilized · can't be force-moved · −2 to attacks | LOW (unused) |
| G7.5 — **CLOSED (pass 2)** | **Slowed** | Entangle, Avalanche, Black Hole, Champion's Twin Stinger | inert | Speed is 2 | MEDIUM |
| G7.6 — **CLOSED (pass 2)** | **Prone** | Vicious Howl, Staggering Smash, Expertise, Snap, Crushing Charge, Stinger Jab | inert | CS · +2 all defenses vs non-adjacent · −2 to attacks · standing = whole Move | HIGH |
| G7.7 — **CLOSED (pass 2)** | **Weakened** | Acid Volley (on PCs), Surgical Slice, Aggression | inert | deals **half damage** | HIGH |
| G7.8 — **CLOSED (pass 2)** | **Blinded** | — | not implemented | CS · −5 to your attacks · cannot flank | LOW (unused) |
| G7.9 — **CLOSED (pass 2)** | **Helpless** | nothing (Downed should) | auto-crit ✓, but never applied; no CS | CS · all hits crit | MEDIUM |
| G7.10 | Dominated, Insubstantial, Unconscious, Petrified, Transformed | — | not implemented | see VOL_RULES §7 | LOW (unused) |
| G7.11 | Confused, Dazzled, Deafened, Engaged, Exhausted, Fatigued, Nauseated, Shaken, Surprised, Invisible | — | not implemented | defined on the sheet | LOW (unused) |
| G7.12 | `ConditionDef` (`DamageTypeDef.cs:41-104`) | — | the def type exists, but there is no ConditionDefs XML, and the sim hard-codes the few checks it makes | conditions defined once, applied everywhere | MEDIUM (structural) |
| G7.13 — **CLOSED (pass 2)** | durations | all | duration 1, removed at end of **round** (G3.4); conditions are wiped between encounters (`CombatRunner.cs:158`) | *save ends* at end of the affected creature's turn; Petrified ends at end of encounter | HIGH (with G3.4) |

| id | condition | applied by (sim content) | now | rule | sev |
|---|---|---|---|---|---|
| G7.14 — **CLOSED (pass 2)** | **Feared** | Chest Thump (Grukka) | inert | RULED 2026-12-08: on its turn moves away from the source at full Speed by the most direct route; never moves closer while Feared; targets Metal | MEDIUM |

(R8 closed: Feared is now defined.)

### §8 Rallies, Downed, death (LOCKED / STATED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G8.1 — **CLOSED (pass 2, `6671a9b`)** | see G1.5 / G1.6 | Rally value and Rallies count off-formula | maxPD ÷ 4; 5 + highest ÷ 3 per Expedition | HIGH |
| G8.2 — **CLOSED (pass 2, `6671a9b`)** | — | **No Defiance** | universal Standard, CD 5: spend a Rally, regain Rally value, +2 all defenses until your next turn; not while Downed | HIGH |
| G8.3 | `CombatRunner.cs:154-159` | Rallies are never spent between encounters (correctly never automatic), but there is no choice point either | between encounters each character may spend any number of Rallies at base value | MEDIUM (matters in multi-encounter runs) |
| G8.4 — **CLOSED (pass 2: `IsHelpless` includes Downed)** | `CombatRunner.cs:686`; `Combatant.cs:26` | PD 0 → Downed ✓, but Helpless is not applied | Downed = Downed **+ Helpless** | MEDIUM |
| G8.5 | `CombatRunner.cs:302` | No one can heal a Downed PC: Mosskin's heal filters `!p.IsDowned`, and Rally/Shielding effects are self-only | healing a Downed character skips the Injury Table (they are healed up) | MEDIUM |
| G8.6 — **CLOSED (pass 4, `8a977d2`)** | `CombatRunner.cs:709-711`; `ICombatLog.cs` (`DeathSave` text) | Success is logged as **"Stabilised"** (mechanically nothing changes ✓) | no stabilise state; success = still Downed, still Helpless | LOW (wording) |
| G8.7 — **CLOSED (Injury Table pass, `f70d4b9`..`a00770f`)** | `CombatRunner.LoseLifePoint` / `RollInjury`; `InjuryDefs/` | A failed death save costs 1 Life Point and nothing else; no Injury Table | RULED: every time a PC takes Life Point damage they roll on the Injury Table (d89, equal weights) | HIGH |

Correct already: death save d20 11+ (`CombatRunner.cs:709`); a success changes nothing; there's no "Dying"
state and no three-strikes. NPCs and monsters at 0 PD are simply out of the fight with no injury roll
(`ApplyDamage`), which matches the RULED player-only Injury Table (R7 closed).

### §9 Heroic Opportunities (RULED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G9.1 — **CLOSED (pass 4, `7e33988`)** | — | not implemented | PC: 1 per Expedition, spend for an extra Standard Action | HIGH |
| G9.2 — **CLOSED (pass 4, `7e33988`; Action Recovery pass 5, `a2e9975`)** | — | not implemented (affects the Champion) | Elite 1, Prime 2 per encounter; Prime Action Recovery | HIGH |

### §10 Grid, size, reach (STATED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G10.1 | `CombatAbility.Reach` | **Monsters fixed in pass 1** (stated "Range N", else melee 1; Crushing Charge is now melee, not range 10). **PCs unchanged:** range is guessed: any power that attacks with PER or INT, or mentions "spaces", gets range 10. Vorn's melee Bite / Prey / Vicious Howl (PER) and Mosskin's Melee 3 powers hit from 10 squares. **Pass 2 (`6e7ee00`):** PC powers with a stated Melee/Close/Range use it (`CharacterBuilder.Kind`; since pass 7 `<attackKind>`/`<range>` in the AbilityDef); Thorn, Darkness of the Void and Black Hole state none and keep range 10 (assumed) | Small/Medium reach **1**; powers use their stated range | LOW (residual) |
| G10.2 | `CombatGrid.BestBlast` / `BestLine` | **Closed in pass 8a (`1d87bf2`):** `<blast>` and `<line>` are their own shapes (Vicious Howl, Exothermic Reaction, Incessant Buzzing, Fragrance: blasts; Secreted Resin: Line 10); one attack roll per area remains | blast/burst/line shapes per their keyword | closed |
| G10.3 | — | No size; every creature is 1×1, reach 1 | size → space and reach table | LOW (all sim creatures are Medium) |
| G10.5 | `CombatGrid` (terrain pass 1) | **Closed:** Cover (corner rule, −2/−5) and Concealment (obscured squares, −2/−5) on maps; line of sight; difficult terrain; collisions into Walls/Obstacles. Interpretations T1–T8 above | VoL_Conditions Cover & Concealment; VOL_RULES §5 | closed |
| G10.4 | `AbilityDefs/Racial_Lycopex.xml` (Stalk) | Stalk names a "Concealed" condition, but a self utility applies no condition (pass 7 note), so nothing happens; no cover or concealment | Total Concealment: attacker −5 (no miss chance) | LOW |

### §11 Monster conditional-damage envelope (design-time)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G11.1 | `Sim/Headless.cs`; `CombatRunner.cs:690-703` | The summary only flags damage applications of 0–1 | the sim's low-damage check should know the envelope: typical round ≤ 2.0× baseline, peak ≤ 2.5×; ongoing 0.60 × D, etc. | LOW (tooling) |

### "Things the code must NOT do" — status

| rule | status |
|---|---|
| Derive monster defenses/PD/attack/damage from attributes, or zero them | not violated since pass 3b (`MonsterMath`; attributes live) |
| Resistance on a multi-typed attack unless all types resisted | not violated (pass 4, `DamageMath.Resistance`); no content deals two types yet |
| Add Vulnerables or Shieldings together | not violated (pass 4: both highest-wins; checked by `DamageMath.SelfCheck`) |
| Roll recharge dice for anyone (revised) | not violated since pass 1. Before it, monsters rolled a d6 every turn |
| Roll injuries for NPCs or monsters, or let a PC take Life Point damage without an injury roll (new) | not violated since the Injury Table pass. The Life Point that reaches zero is death with no roll — RULED 2026-12-16, so not a violation |
| Treat a successful death save as progress | not violated; the log says "still Downed" since pass 4 |
| "Dying" exists | not violated |
| Half a Move to stand from Prone | not violated: standing costs the whole Move (pass 2) |
| Deal damage from an ability that has no damage line (§12) | not violated since pass 2 (`a2b089c`) |

---

## Rules the code doesn't implement at all

Collected from the tables above:

| rule | sev |
|---|---|
| Binary-state auras (Concealment, immunity) — the stacking rule is in, the effect isn't | LOW (no content) |
| Simple Action; Free Actions | MEDIUM |
| Falling damage (no elevation on the grid) | LOW |
| Running, Charging | MEDIUM |
| Immune | LOW |
| Rally spending between encounters (player choice) | MEDIUM |
| ~~Injury Table on Life Point loss~~ (closed); its town recovery, and the 23 rows listed above | MEDIUM |
| Healing a Downed character | MEDIUM |
| Combat Maneuver (shift) | LOW |
| Creature size and reach; cover and concealment; terrain | LOW |
| Conditions not used by sim content (Dominated, Insubstantial, Unconscious, Petrified, Transformed and the "others" list) | LOW |
| Phantom / Mechanid packages | LOW |

`AbilityEffectSystem.cs` deserves a note. It looks like an implementation of conditions, forced movement,
Shielding and Rally, but every `Effect_*` is a stub that only writes a log line (`:184-311`).
`RegisterCoreEffects` is never called and the sim never uses the registry. `AbilityDef`/`ArmourDef`/
`WeaponDef`/`RaceDef` load from XML, but nothing in combat reads them.

---

## What the code does that no rule covers

| id | code | behaviour | impact |
|---|---|---|---|
| ~~X.1~~ — **CLOSED (pass 3)** | `CombatRunner.cs:472` | PCs get **+1 to hit** on every attack | HIGH |
| ~~X.2~~ — **CLOSED (pass 3)** | `CombatRunner.cs:534` | PCs get **+2 damage** on every hit ("tree damage bonus") | HIGH |
| ~~X.3~~ — **RULED: intended** (VOL_RULES §12, the 4E healing-word pattern: target spends a Rally) | `CombatRunner.cs:299-311` | On Mosskin's turn, if any non-Downed ally is under 60 % PD, that ally spends a Rally and heals by its Rally value. It costs Mosskin's whole turn, but uses no power, cooldown or rule | HIGH (it's the party's main healing) |
| ~~X.4~~ | — | moved to G3.7 (a crit is now RULED: maximum damage) | — |
| ~~X.5~~ | `CombatRunner.cs:473` | Flanking gives +2 to hit — **matches the RULED +2** (R2 closed) | — |
| ~~X.6~~ | — | moved to G1.10 (Initiative is now ruled) | — |
| X.7 | `CombatRunner.RollDamage` | Any damage roll *with a damage line* is at least 1 (no-damage abilities deal 0 since pass 2) | LOW |
| ~~X.8~~ — **CLOSED (pass 3)** | `CombatRunner.cs:386`; `AIBehaviour.cs:91,196` | Monsters never target a Downed PC | MEDIUM — hides G3.3/G8.4 |
| X.9 | `CombatRunner.cs:516, 611, 653` | Powers keyed by **name substring**: "Cleave", "Unavoidable" (miss deals POW), "Triage" | LOW |
| ~~X.10~~ — **CLOSED (pass 2, `576bfc7`)** | `CombatRunner.cs:550-555, 602-603` | Ongoing damage and Regen add a condition or log line but never deal or heal anything (Thorn, Sting, Physician's Strike, Unstoppable Attacks, Avalanche) | MEDIUM — ongoing damage isn't in VOL_RULES §7 at all |
| X.11 | `CombatRunner.cs:539-548, 747-752` | **CLOSED (pass 8b, `486efc4`):** "MoxiePenalty" condition lowered the Moxie **defense** by 1 + INT — now a "Moxie Save Penalty" of ceil(INT ÷ 3) on Moxie saves until the end of Skarrix's next turn (VOL_RULES §12) | — |
| X.12 | `CombatRunner.cs:216` | Combat ends after 30 rounds | LOW |
| X.13 | `CombatRunner.cs:154-159` | Between encounters: conditions cleared, PC cooldowns **not** reset, enemy cooldowns irrelevant | LOW |
| X.14 | `CombatRunner.cs:673-677` | Resistance is applied before Shielding | LOW — order unstated |
| ~~X.15~~ | `Combatant.cs:27` | "Wounded" is `IsBloodied` and uses ≤ half — **matches the RULED "at or below half"**; only the name is the 4E term | — |
| X.16 | `CombatRunner.cs:375-381` | Enemy AI looks up its def by **name substring** ("Champion" → `Instar_Soldier_T3_Elite`) | LOW |
| X.17 | `GridPosition.cs:22` | Distance is Chebyshev (diagonals cost 1) | LOW — not stated in VOL_RULES |
| ~~X.18~~ | — | ~~Every monster power defaulted to Slashing~~ — **CLOSED (pass 1)** | — |
| ~~X.19~~ — **CLOSED (pass 2, `a2b089c`)** | `CombatRunner.ResolveAttack`, `RollDamage` | PC powers with no damage (Chest Thump, Aggression) still deal **3 untyped damage** on a hit: the minimum-1 roll (X.7) plus the PC +2 (X.2). Seed 42 logs "takes 3  dmg" with a blank type | MEDIUM |

Data notes, which disagree with their own descriptions rather than with VOL_RULES:
- Stinger Jab says "Ongoing 3/8 Poison" but its effect is `ApplyCondition_Prone` (`Instar_Tier1.xml:281-284, 363-366`). Since pass 2 the description's ongoing damage is applied too, so it does both.
- Twin Stinger says Weakened on a crit but applies Slowed on every hit (`:439-442`).
- Pheromone Burst's "Close Burst 3" isn't parsed, so it's single-target (`:143`).
- Crushing Charge ("charges up to 4 spaces") is melee reach 1 since pass 1; charge rules are G5.11.
- Monster powers with `attackFormula` "Self" / "Free — Self" / "Self — Move" have no `" vs "`, so if used they resolve as an attack with stat 1 vs AD (`CombatRunner.cs:809-814, 734-745`).

---

## Needs a ruling from Travis (OPEN / UNDER REVIEW / unstated — not counted as gaps)

| id | question | why it matters to the code |
|---|---|---|
| R1 | **§2 attack rows UNDER REVIEW** (they conflict with `VoL_Defence_Formula`). Code: the monster attack bonus is an attribute (Champion POW +6; Spitter INT +8). Table at L11: +18 vs AD and +15 vs the three (Artillery ranged +20 / +17) | Implementing §2 means choosing an attack row. VOL_RULES says implement as written and flag it — confirm that's still the plan |
| R2 | ~~Flanking modifier~~ — **RULED: Combat Superiority = +2 to hit**, from flanking or a granting condition (VOL_RULES §3). Code already gives +2 for flanking | closed; CS from conditions is gap G3.6 |
| R3 | ~~Crit damage~~ — **RULED: maximum damage**; chance 5 % + floor((CUN × 2) ÷ 7); rolled only on a hit, natural 20 not special (pass-2 brief) | closed by pass 2 — but see R19 |
| R4 | ~~Instar damage type~~ — **RULED: per attack** | closed |
| R5 | ~~Monster recharge vs CD~~ — **RULED: countdown for everyone, no dice** | closed by pass 1 |
| R6 | ~~§8 OPEN: the Injury Table's weights and die size~~ — **RULED 2026-12-12: d89, equal weights** (`VOL_INJURY_TABLE.md`) | closed (built) |
| R7 | ~~Injury Table for NPCs~~ — **RULED: player-only** | closed (code matches) |
| R8 | ~~Feared~~ — **RULED** (see G7.14) | closed |
| R9 | **Squeezing** — no rule | Not used yet |
| R10 | ~~Monster Level~~ — **RULED: `<level>` = dungeonLevel, required (pass 3).** — EnemyDefs have only `dungeonLevel`. Is Level = dungeonLevel? (Role is RULED and in the defs since pass 1.) | Required for G2.x |
| R11 | **Rounding** in "highest attribute ÷ 3", "maxPD ÷ 4" and the role multipliers | Small, but the numbers above assume rounding down |
| R12 | ~~Ongoing damage and Regen~~ — **RULED (VOL_RULES §7)**, implemented in pass 2. are used by PC powers and monster descriptions, but VOL_RULES §7 doesn't define them (only §11's envelope) | Needed for X.10 |
| R13 | ~~What CD N means~~ — **RULED** (§6: set N on use, tick once per round, usable at 0). The code does exactly that: a CD 3 power used in round 1 is usable in round 4. (This row previously said "every 4th round"; that was wrong.) | closed |
| R16 | ~~Default condition duration~~ — **RULED (§3): no stated duration = save ends**; the code already does this. A monster power that names a condition without a duration ("until the end of its next turn") is treated as **save ends**; PC powers likewise unless coded otherwise | Every Prone/Slowed/Weakened without stated text depends on it |
| R17 | ~~Feared target defense~~ — **RULED (§7): whatever the ability says**; Chest Thump stays vs Moxie. VOL_RULES §7 says Feared attacks target Metal; §12 says Chest Thump is STA vs **Moxie**. Code keeps Moxie (the ability's own line) | Grukka's Chest Thump hit chance |
| R18 | ~~Aggression's secondary~~ — **RULED (§12): Weakened**; the "−2 to attacks" comment was stale and is removed. code applies Weakened (half damage), the ability comment says −2 to attacks (§12 open). `// RULING NEEDED` in `CharacterBuilder.cs` | Champion damage output while Aggression lands |
| R19 | ~~Crit order text~~ — **RULED (§3): hit first, only a hit rolls crit, natural 20 not special**; matches the code. The pass-2 brief says "resolve the hit, then roll crit on a hit; natural 20 not special" and the code does that, but VOL_RULES §3 on disk states only the chance and max damage | Add the order to §3 so the doc and code agree |
| R20 | ~~Elite/Prime saves~~ — **CLOSED (pass 3)**. (G2.7, G2.8) not applied; saves are a flat d20 11+ for everyone | Pass 3 (tier traits) |
| R21 | ~~Damage to a Downed PC~~ — **RULED (§8, 2026-12-09): applied normally and forces an immediate death save**, in addition to the turn's own; implemented in pass 3b. Was: **Damage to a PC who is already Downed.** §8 states no effect (Life Point loss is only stated for failed death saves), so the code applies none; since X.8 monsters do hit Downed PCs (always crit) | Without an effect, monsters waste attacks on Downed PCs |
| R22 | **Armour Max-AGI caps.** `ArmourDef.maxAgiCap` added; no armour XML carries a value, so AD's AGI term is uncapped | Matters once AGI ≥ 5 in heavy armour |
| R23 | ~~Monster ongoing named by an attribute~~ — **not a gap: VOL_RULES was wrong** (§2 corrected 2026-12-09: monster attributes are real). "Ongoing INT Acid" = the monster's INT; envelope removed in pass 3b. Was: **Monster ongoing named by an attribute** ("Ongoing INT Acid"): attributes are flavour, so it uses the §11 envelope, 0.60 × damage per hit (Spitter: 11) | Spitter ongoing Acid output |
| R24 | **Monster initiative** (crit half **RULED §2, 2026-12-09: flat 5 %**, pass 3b). Still open: initiative d20 + 0 (VOL_RULES §1: "monster initiative not yet rebuilt") | Turn order; monster crits |
| R25 | **PC attribute allocation (PROVISIONAL, Travis 2026-12-08):** free +1/+1 to the first two priority stats; each level +1 to two different priority stats in rotation; cap level + 5. Priorities = the old builds' increases (Vorn AGI/PER/POW, Grukka POW/STA, Mosskin INT/STA/CUN, Skarrix INT/CUN) | All PC numbers |
| R27 | ~~Multi-typed resistance amount~~ — **RULED (§4, 2026-12-12): the lowest** of the resistances; the code already did this (pass 4) | — |
| R28 | **Heroic Opportunity timing and AI.** §9 says "an extra Standard Action on your turn". Code: at the end of the turn, from where it stands (no move), only when an attack would Down a standing PC / kill a monster at **average** damage on a hit (hit chance ignored); not while Dazed (one action) or Stunned. Downed PCs are never the HO target | How often HOs fire (sim: PCs mostly in encounter 1; Champion ≤ 1 per encounter) |
| R29 | ~~Collision details~~ — **RULED (§5, 2026-12-12): Crushing; the grid edge is not a wall** (movement stops, no collision). Pass 5. Still the code's reading: the pushed creature's save uses its save bonus (Elite +2); "the same" for the creature hit = the full roll | — |
| R30 | ~~Prime Action Recovery~~ — **STATED (§2, Monster Math §B.1), built in pass 5**: end of a Prime's turn ends Dazed / Stunned / Dominated; not Elites | — |
| R31 | ~~Unwired triggers~~ — **RULED (§12, 2026-12-12)**: Scatter free, Alert Pheromone free (+2 Initiative re-sorts from the next round), Carapace Brace passive, Press the Line Reaction. Wired in pass 5 | — |
| R32 | ~~Skarrix's Vulnerable 5 Void passive~~ — **RULED (§12, 2026-12-12): live**. Wired in pass 5; duration unstated → save ends (the code's reading) | — |
| R33 | **Alert Pheromone stacking.** Code: every time the Scout is hit, it and each Instar within 10 gain another +2 Initiative (no cap; the Scout counts itself). Once per creature per encounter instead? | Turn order with Scouts |
| R34 | **Scatter direction / Press the Line reach.** Scatter "shift 1 space" — code shifts away from the killer (then the Scout dies, so only the corpse's square changes; "allies must spend an action to pursue" has no sim meaning). Press the Line's free Blade Strike happens only if the attacker is in reach after the 1-space shift | Scout Minion, Soldier content |
| R35 | **Monster Defiance AI.** Code: used as its Standard Action the first turn it starts Wounded; an Elite/Prime's extra attacks still follow. The def flag is `<defiance>true</defiance>` (no Instar has one) | Converted creatures with Defiance |
| R36 | **Aura shape.** Code: a damage aura hits an enemy that **ends its turn** in it (the 4E wording on every Bestiary aura); not while Downed (like ongoing). Damage is the def's flat number | Gnashing Horde and other aura content |
| R37 | **Cooldown ×1.5 scope (new §2 text):** "Standard-Action powers only; never on a power that makes more than one attack". Swarm Assault (CD) makes one Champion attack plus a free attack from each adjacent ally in the text, but one roll in the code, and keeps ×1.5. Not changed — it lowers the Champion's damage | Champion damage |
| R39 | ~~The Life Point that kills, and what happens after a row~~ — **RULED (§8, 2026-12-16): as the code does it.** The Life Point that reaches zero is death, no roll; a row that doesn't bring the PC up leaves them Downed and saving. Pass 6b | — |
| R40 | ~~Attribute penalties from conditions~~ — **RULED (§8, 2026-12-16): attributes never drop below 1** from a condition or injury penalty (`CombatRunner.GetStat`). Pass 6b. Still the code's reading: the penalties are not fed back into the defenses, PD or Initiative derived at build time | — |
| R41 | ~~PC Life Points = STA~~ — **RULED (§8, 2026-12-16): PC Life Points = 3 + floor(STA ÷ 5); monsters have no Life Points** (0 PD is death; the monster Life Point tracking is gone, `Combatant.Dead` marks death). Vorn 3, Skarrix 3, Grukka 5, Mosskin 5. Pass 6b | — |
| R42 | ~~Internal bleeding (row 20)~~ — **closed in pass 6b, no ruling on the check.** The sim still can't stabilise it (no skill checks): it bleeds every combat round for the rest of the run. Its stabilisation stays in the row's `notInSim` | — |
| R43 | ~~Readings the code had to pick~~ — **closed in pass 6b.** Pulled thigh (row 45) RULED (2026-12-16): −2 to saves vs Prone only; the forced-movement clause is dropped from the table and the XML. The other readings stand as the code has them: "your attacker" = the last enemy to damage the PC; New phobia's creature type = the caste ("Instar Soldier"); Easy Prey / Finish It = the monster's next action, lapsing if the PC gets up; "Feared of / away from all enemies" = from the nearest; Paranoia / Berserk's nearest creature includes allies; Blood in eyes wiped free at the next conscious turn; "hand-held weapon" = any PC attack with weapon dice; Speed halved twice halves once; Minor rows end at the encounter's end | — |
| R44 | ~~Tiers~~ — **closed in pass 6b**: `BetweenEncounters` (rows 50–58) stays; `NextEncounter` valid but unused; rows 15 and 46 `Permanent`; Survivability rows `UntilConscious` | — |
| R38 | **Monster targeting of Downed PCs — the sim's choice, not a rule (pass 5).** "In reach" = grid distance ≤ Speed + the reach of the ability it picked. A lost fight still ends with every monster hitting Downed PCs for many rounds | How long a wipe takes |
| R26 | **Armour save bonuses** (`metalSaveBonus`, `reflexSaveBonus`): VoL saves are untyped d20 11+, so these have nowhere to apply; the old code added Scale's +1 to the Metal *defense*, now removed | Grukka Metal 27 (would be 28) |
| R14 | **Provisional roles** added in pass 1 so loading doesn't fail: `Instar_Scout_Minion` and `Instar_Scout_Standard` = **Skirmisher**, `Instar_Forager_Standard` = **Brute**. Marked PROVISIONAL in the XML | Confirm or change; none is in the sim's encounter |

---

## Where CLAUDE.md disagrees with VOL_RULES

Both fixed in pass 1 (`3e8f046`): CLAUDE.md now describes **Defiance** (CD 5) instead of Resurgence,
and Wounded as **at or below** half max PD. Its cooldown, damage-type and role text was updated in the
same commit.
