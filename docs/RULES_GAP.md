# Rules gap list — Unity code vs `docs/VOL_RULES.md`

Compared 2026-12-08, at commit `1ce0468`. **VOL_RULES.md is the target; the code is wrong wherever they
disagree.** Nothing in the code or defs has been changed. This list is the input to the rules re-sync.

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
- **Monster role:** EnemyDefs have no role field. The Soldier caste is assumed to be role Soldier, and the
  Spitter role Artillery.
- **Rounding:** VOL_RULES gives none, so results are rounded down.

---

## Top of the list (HIGH, by likely impact)

| # | gap | where |
|---|---|---|
| G2.1 | Monster numbers come from hand-entered attributes, not Level+Role+Tier. PD is ~45 % of target, AD is 7 short, and damage dice are halved. | `CombatRunner.cs:788-794`, `Instar_Tier1.xml` |
| G6.1 | A monster recharge power, once recharged, is **never spent**. The Champion used Swarm Assault 45 times in 10 encounters off 17 recharge rolls. | `Combatant.cs:152-164`, `CombatRunner.cs:796-806` |
| G2.6 | Damage-formula dice counts are dropped: `2d8`/`3d8` roll as `1d8`. | `CombatRunner.cs:757` |
| G5.1 | A monster's Move action moves **0 spaces**: 68 move decisions, 0 moves in the log. The Spitters attacked 6 times in 10 encounters. | `AIBehaviour.cs:109-111,213`, `CombatRunner.cs:428` |
| G1.4–1.6 | PC PD, Rally value and Rallies per Expedition are all off-formula. PD is +20 to +54 over the rule, Rally value about +12, Rallies 2–5 instead of 6–7. | `CharacterBuilder.cs:122-125` (and per PC) |
| G7.x | Dazed, Prone, Slowed and Weakened are applied but do nothing. Immobilized wrongly cancels the whole enemy turn. | `CombatRunner.cs:371`; no other checks |
| X.1–X.3 | Code with no rule: PCs get +1 to hit and +2 damage on everything, and Mosskin heals for free with an ally's Rally. | `CombatRunner.cs:472,534,299-311` |
| G9.1 | No Heroic Opportunities, and Elites don't get 2 attacks per round. | — |

---

## Gaps by VOL_RULES section

### §1 Attributes and derived numbers (LOCKED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G1.1 | `CharacterBuilder.cs:114,188,266,350` | Level-11 PCs have 15 attribute points each, from the old "+1 at L3/6/9" progression in the comments | baseline 6 + species 6 + 2 free + 2 per level → **34** at L11 | HIGH |
| G1.2 | `CharacterBuilder.cs:119,192,270,354` | Reflex = 10 + max(AGI, INT). Mosskin 14, Skarrix 16 | Reflex = **10 + AGI**. Mosskin 11, Skarrix 11 | HIGH |
| G1.3 | `CharacterBuilder.cs:121,194,272,356` | Metal = 10 + max(POW, STA). Vorn 12; Grukka 17 (incl. Scale +1) | Metal = **10 + STA**. Vorn 11; Grukka 15 | MEDIUM |
| G1.4 | `CharacterBuilder.cs:122,195,273,357` | PD hard-coded from old dice: Vorn 91, Grukka 123, Mosskin 134, Skarrix 102 | **20 + 2×STA + 5×(L−1)**. With the code's STA: 72 / 78 / 80 / 74. With rule-correct attributes STA rises, but the gap stays large | HIGH |
| G1.5 | `CharacterBuilder.cs:125,198,276,360` | Rally value = maxPD/4 + STA + 11: 34 / 45 / 49 / 38 | **maxPD ÷ 4**: 22 / 30 / 33 / 25, on the code's own maxPD | HIGH |
| G1.6 | `CharacterBuilder.cs:124,197,275,359` | Rallies = max(STA, 2): 2 / 4 / 5 / 2 | **5 + highest attribute ÷ 3**: 6 / 7 / 6 / 7 | HIGH |
| G1.7 | `CharacterBuilder.cs:277` | Mosskin (Verdanthos) Speed 8. Armour is +2 AD, which fits Gambeson (Extra Light, +2 Speed) | Verdanthos 5 + Extra Light 2 = **7** | MEDIUM |
| G1.8 | `RaceDef_EnemyDef.cs:11-79`, `Races_All.xml` | RaceDef has no base Speed; Speed is a hand-set number per PC | Speed by species (Verdanthos 5, Theranyx 7, others 6) plus armour | LOW |
| G1.9 | `CharacterBuilder.cs:*` (all PCs) | PCs are built in code, not from RaceDef + ArmourDef + level; the AD, Speed and PD formulas are never applied | stats are derived by the §1 formulas | MEDIUM (structural: the cause of G1.1–1.8) |

Correct already: Moxie = 10 + max(CUN, PER) (`CharacterBuilder.cs:120…`) and Initiative = AGI + PER
(`Combatant.cs:30`). AD = 10 + AGI + armour matches, apart from Vorn's +1 Combat Reflexes passive.

### §2 Monster numbers from Level + Role + Tier (LOCKED; attack rows UNDER REVIEW → see rulings)

Target at L11 (STEP 1):
- **Soldier:** AD 26 · Metal / Moxie / Reflex 28 / 24 / 21 · PD 64 (Elite 128) · damage/hit ≈ 13.5.
- **Artillery:** AD 22 · Moxie / Reflex / Metal 28 / 24 / 21 · PD 52 · damage/hit ≈ 19.5.

| id | code | now | rule | sev |
|---|---|---|---|---|
| G2.1 | `CombatRunner.cs:788-794`; `RaceDef_EnemyDef.cs:109-125`; `Instar_Tier1.xml` | Every monster number is read from hand-entered XML: pow…per, ad/reflex/moxie/metal, pd. Damage is "die + attribute" | **Monsters are not built from attributes.** All numbers come from Level, Role and Tier | HIGH |
| G2.2 | `Instar_Tier1.xml:335-340, 409-415, 573-578` | Veteran Soldier AD 18, R/M/M 14/14/16, PD 28. Champion AD 19, 14/14/17, PD 56. Spitter AD 16, R/M/M 18/16/14, PD 24 | Soldier AD 26, 21/24/28, PD 64; Elite PD 128. Artillery AD 22, 24/28/21, PD 52 | HIGH |
| G2.3 | `RaceDef_EnemyDef.cs:88-240` | EnemyDef has no Role field (and no Level, only `dungeonLevel`) | Role drives defenses, PD, damage and hard/middling/easy defense | HIGH (the root cause of G2.2) |
| G2.4 | `Instar_Tier1.xml:428-461, 589-622` | Damage per hit (as written): Champion 2d8+6 (15), Spitter Acid Spit 1d8+8 (12.5) | Soldier ≈ 13.5; Artillery ≈ 19.5 | HIGH |
| G2.5 | `Instar_Tier1.xml:458-461, 619-623` | Recharge powers deal the same as at-wills: Swarm Assault = Champion Strike = 2d8+6 | recharge/encounter power **×1.5** damage | HIGH |
| G2.6 | `CombatRunner.cs:757` (`ExtractDie`) | The dice parser knows only `2d6`/`2d4` as multi-dice; `2d8`, `3d8`, `2d10`, `4d10` match `d8`/`d10` and roll **one** die (`WeaponDieCount = 1`, `:823,834`). Champion Strike, Swarm Assault, Crushing Charge and Acid Volley lose half or more of their dice. Seed 42: the highest of 21 non-crit Swarm Assault hits was 13 (1d8+6 max 14) | damage as the rule's numbers (and the XML) state | HIGH (bug) |
| G2.7 | `CombatRunner.cs` (no tier handling except PD from XML and Prime saves) | Elite: no second attack per round, no +2 saves, no Heroic Opportunity | Elite: PD×2, **2 attacks per round**, +2 saves, 1 HO | HIGH |
| G2.8 | `CombatRunner.cs:279-281`; `RaceDef_EnemyDef.cs:170-174` | Prime: saves vs every condition at the start of its turn, with no bonus | Prime: PD×4, 3 attacks per round, **+5 saves**, 2 HO, Action Recovery. Start-of-turn saves are an `UNBOUND` trait (§3), not a Prime one | MEDIUM (no Primes in the sim) |
| G2.9 | `Instar_Tier1.xml:49`; `CombatRunner.cs:484-487` | Tier-1 minion fixed damage 3 at L1 | Minion damage = half baseline, flat: (4+1)/2 = 2.5 | MEDIUM (no minions in the sim) |
| G2.10 | `CombatRunner.cs:504-513` | No multi-target modifier on monster area attacks (none exist yet in the sim) | multi-target **−2 to hit, ×0.75 damage**; Artillery melee ×0.75 | MEDIUM |
| G2.11 | `Instar_Tier1.xml:414` | Comment: "Elite = ×4 PD of Tier 1 Standard" | Elite = PD ×2 of the same-level Standard | LOW (comment) |

### §3 The attack roll (LOCKED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G3.1 | `CombatRunner.cs:811-813` (`ParseAbility`) | `"POW vs AD or AGI vs Reflex"` is split on `" vs "`; only `POW vs AD` survives, so the second pairing is silently dropped (Champion Strike, Blade Strike) | the attacker chooses the **most favourable pairing** the ability allows | MEDIUM (~±5–15 % hit chance per target) |
| G3.2 | `CombatRunner.cs:495` | Crit = 5 % random roll **on a hit** (`Random.value < 0.05f`), not tied to the d20. That's about half the rule's rate at ~50 % hit chance | **natural 20** crits (5 % of attacks) | MEDIUM |
| G3.3 | `CombatRunner.cs:495`; nothing applies Helpless | Helpless → crit is implemented, but no code ever applies Helpless (Downed should, §8) | every hit against a Helpless target crits | MEDIUM (enemies never target Downed PCs; see X.8) |
| G3.4 | `Combatant.cs:51-59`; `CombatRunner.cs:256-258` | **No saving throws** for *save ends*. Every condition is removed by a duration counter at the end of the **round** (duration 1, `CombatRunner.cs:543`), so a condition applied after the target's turn expires before the target ever acts under it | *save ends* = d20 11+ at the **end of the affected creature's turn** | HIGH (decides whether Stunned/Immobilized do anything) |
| G3.5 | `CombatRunner.cs:279-281` | Start-of-turn saves are given to Primes | start-of-turn saves are for `UNBOUND (…)` creatures | MEDIUM |
| G3.6 | `CombatRunner.cs:473`; `CombatGrid.cs:113-159` | Combat Superiority only from flanking; Dazed, Stunned, Restrained, Prone, Blinded, Helpless and Unconscious grant none. Stunned/Blinded allies still count for flanking | CS from those conditions; Stunned and Blinded **cannot flank** | HIGH |

Correct already: d20 + stat ≥ defense to hit (`CombatRunner.cs:469-475`), and saves are d20 11+ (`Combatant.cs:61`).

### §4 Damage types and resistance (LOCKED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G4.1 | `CombatRunner.cs:759` (`ExtractDmgType`) | Parser knows 8 types. **Acid, Air, Earth, Electricity, Star and Water fall back to Slashing**: the Spitter's Acid attacks resolve as Slashing, so Mosskin's Resist 5 Slashing applies to them | 14 types, as declared | HIGH (bug) |
| G4.2 | `Combatant.cs:32-33`, `CombatAbility.DamageType` (single string) | An attack has exactly one type; the all-types resistance rule can't be expressed | resistance applies only if the target resists **every** type the attack deals; dual-typing bypasses | MEDIUM (no dual-typed content yet) |
| G4.3 | `Combatant.cs:132-136` (fields exist), never read | Vulnerable not implemented. Skarrix's "Vulnerability 5 Void on hit" passive (`CharacterBuilder.cs:392`) is a comment | Vulnerable, highest-wins; `Vulnerable N all` is a floor | MEDIUM |
| G4.4 | `CharacterBuilder.cs:*`; `WeaponDef.cs:15` | PC weapon attacks hard-code their type per ability. WeaponDef is never used and has `damageType`, not `Group` | a weapon attack takes its type **from the weapon (its Group)**; ability text never names one | MEDIUM (values happen to agree today) |
| G4.5 | `DamageTypes_All.xml:102` | Poison `category` = Elemental | Poison is **Other** (with Mind) | LOW |
| G4.6 | — | No Phantom/Mechanid packages | Phantom: natural Void, Immune Disease/Poison, Resist 10 Void, Vuln 5 Star; Mechanid: Immune Disease/Poison | LOW (no such creatures) |
| G4.7 | — | No Immune keyword at all (only Resist) | packages use Immune | LOW |

Correct already: Shielding is highest-wins (`CombatRunner.cs:580-590, 632-641`) and comes off before PD
(`CombatRunner.cs:677`). The 14 DamageTypeDefs exist.

The type of Instar attacks is a ruling question (see R4): the defs give Piercing, Crushing and Acid, and
VOL_RULES says "Instar attacks are Slashing".

### §5 Action economy (STATED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G5.1 | `AIBehaviour.cs:109-111, 164, 213, 315`; `CombatRunner.cs:428-429`; `CombatGrid.cs:207-214` | A monster Move decision targets the next square (`StepToward`), and `MoveToward` stops 1 square from its destination. **The monster never moves.** Seed 42: 68 move decisions, 0 moves | Move = up to your Speed | HIGH (bug) |
| G5.2 | `AIBehaviour.cs:209`; `CombatRunner.cs:717-719` | Predator AI (Spitters) attacks only when adjacent, even with a "Range 8" power | ranged powers use their range | HIGH (with G5.1, the Spitters barely act) |
| G5.3 | `CombatRunner.cs:333-357` | A PC who can't reach after moving ends the turn ("moved but still out of range"); a Standard can't become a second Move | Standard may be spent as a **second Move** | MEDIUM |
| G5.4 | — | No Simple Action, no Free Actions; each turn is move plus one power | Standard + Move + Simple (once per round) + Free | MEDIUM |
| G5.5 | — | No Opportunity Attacks | OAs: any number per round, max one per enemy turn; provoked by leaving adjacency voluntarily or by a ranged attack while adjacent; CMs, teleports and forced movement never provoke; Dazed/Stunned/Surprised can't make them | MEDIUM |
| G5.6 | — | No Immediate Actions. EnemyDef `triggeredAbilities` are loaded but **never given to the Combatant** (`CombatRunner.cs:788-794`): Corrosive Shell (8 Acid to every melee attacker of a Spitter), Rally the Swarm and Press the Line never fire | Immediate Interrupt/Reaction, one per round, not on your own turn; untyped triggers = Reactions | HIGH (Corrosive Shell is damage that should land) |
| G5.7 | — | No Combat Maneuver (shift) | 1-space CM instead of a Move; doesn't provoke | LOW (matters once G5.5 exists) |
| G5.8 | `CombatGrid.cs:259-299` | Forced movement stops at an obstacle with no damage; Slide is implemented as a Pull | Collision 1d6 per space prevented (save half; the obstacle takes the same, saves for none); Falling 1d6 per space | MEDIUM |
| G5.9 | — | No DEFEND action | universal Standard: +4 all four defenses until your next turn; ends if you attack | MEDIUM |
| G5.10 | — | Prone has no effect, so standing costs nothing (see G7.6) | standing from Prone costs the **whole Move Action** | MEDIUM |
| G5.11 | — | No Running, no Charging (Crushing Charge's "charges up to 4 spaces" is description only) | per GDD §8.6 / §8.7 | MEDIUM |
| G5.12 | — | No terrain on the grid | one undifferentiated difficult terrain | LOW |

Correct already: forced movement doesn't provoke (there are no OAs); Restrained can't be force-moved
(`CombatGrid.cs:262`); movement isn't split around the Standard.

### §6 Cooldowns and recharge (STATED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G6.1 | `Combatant.cs:152-164` (`Use`); `CombatRunner.cs:796-806` (`ParseAbility` leaves `CooldownType` = "AtWill"); `AIBehaviour.cs:118` | After a monster uses a recharge power, `Use()` does nothing for CooldownType "AtWill", so `IsAvailable` stays true. **Once recharged it is available every turn.** Only AI_Scout clears it by hand (`AIBehaviour.cs:296`). Seed 42: Champion used Swarm Assault 45 times off 17 recharges | a used recharge power is spent until it recharges | HIGH (bug) |
| G6.2 | `RaceDef_EnemyDef.cs:277,289`; `Instar_Tier1.xml` (`rechargeOn` 5/6) | Defs store 4E-style "recharge on 5–6 / 6" | the converted ladder: 5–6 → **CD 3**, 6 → **CD 6** (see R5 for how a monster CD is meant to run) | MEDIUM |
| G6.3 | — | No encounter-power / daily distinction on monsters | 4E encounter = CD 3 player / **CD 6 monster**; daily = CD 10 | LOW (no monster encounter powers in the defs) |

Correct already:
- PCs tick a flat cooldown once per round and never roll recharge (`CombatRunner.cs:259-261, 284-291`).
- Monsters roll recharge at the start of their turn and are never ticked (`CombatRunner.cs:284-290`).
- `CD3Esc` escalates (`Combatant.cs:158`).

### §7 Conditions (every one must be applied mechanically)

Where each condition is checked today: Stunned and Immobilized in `CombatRunner.cs:371` (enemies only),
Restrained in `CombatGrid.cs:262`, Helpless in `CombatRunner.cs:495`, and MoxiePenalty in
`CombatRunner.cs:750`. **No condition is checked on a PC's turn.**

| id | condition | applied by (sim content) | now | rule | sev |
|---|---|---|---|---|---|
| G7.1 | **Dazed** | Spore Cloud, Incessant Buzzing | inert | grants CS · 1 action · no Opportunity Actions | HIGH |
| G7.2 | **Stunned** | Fragrance | enemy skips its whole turn ✓; PCs unaffected; no CS; can still flank | grants CS · no actions · cannot flank | MEDIUM |
| G7.3 | **Immobilized** | Grasping Roots (Mosskin at-will), Secreted Resin | enemy **skips its whole turn** (`CombatRunner.cs:371`) | cannot move; **can still act** (and teleport; may be force-moved) | HIGH |
| G7.4 | **Restrained** | — | blocks forced movement ✓; nothing else | CS · Immobilized · can't be force-moved · −2 to attacks | LOW (unused) |
| G7.5 | **Slowed** | Entangle, Avalanche, Black Hole, Champion's Twin Stinger | inert | Speed is 2 | MEDIUM |
| G7.6 | **Prone** | Vicious Howl, Staggering Smash, Expertise, Snap, Crushing Charge, Stinger Jab | inert | CS · +2 all defenses vs non-adjacent · −2 to attacks · standing = whole Move | HIGH |
| G7.7 | **Weakened** | Acid Volley (on PCs), Surgical Slice, Aggression | inert | deals **half damage** | HIGH |
| G7.8 | **Blinded** | — | not implemented | CS · −5 to your attacks · cannot flank | LOW (unused) |
| G7.9 | **Helpless** | nothing (Downed should) | auto-crit ✓, but never applied; no CS | CS · all hits crit | MEDIUM |
| G7.10 | Dominated, Insubstantial, Unconscious, Petrified, Transformed | — | not implemented | see VOL_RULES §7 | LOW (unused) |
| G7.11 | Confused, Dazzled, Deafened, Engaged, Exhausted, Fatigued, Nauseated, Shaken, Surprised, Invisible | — | not implemented | defined on the sheet | LOW (unused) |
| G7.12 | `ConditionDef` (`DamageTypeDef.cs:41-104`) | — | the def type exists, but there is no ConditionDefs XML, and the sim hard-codes the few checks it makes | conditions defined once, applied everywhere | MEDIUM (structural) |
| G7.13 | durations | all | duration 1, removed at end of **round** (G3.4); conditions are wiped between encounters (`CombatRunner.cs:158`) | *save ends* at end of the affected creature's turn; Petrified ends at end of encounter | HIGH (with G3.4) |

Feared has no definition in VOL_RULES → R7.

### §8 Rallies, Downed, death (LOCKED / STATED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G8.1 | see G1.5 / G1.6 | Rally value and Rallies count off-formula | maxPD ÷ 4; 5 + highest ÷ 3 per Expedition | HIGH |
| G8.2 | — | **No Defiance** | universal Standard, CD 5: spend a Rally, regain Rally value, +2 all defenses until your next turn; not while Downed | HIGH |
| G8.3 | `CombatRunner.cs:154-159` | Rallies are never spent between encounters (correctly never automatic), but there is no choice point either | between encounters each character may spend any number of Rallies at base value | MEDIUM (matters in multi-encounter runs) |
| G8.4 | `CombatRunner.cs:686`; `Combatant.cs:26` | PD 0 → Downed ✓, but Helpless is not applied | Downed = Downed **+ Helpless** | MEDIUM |
| G8.5 | `CombatRunner.cs:302` | No one can heal a Downed PC: Mosskin's heal filters `!p.IsDowned`, and Rally/Shielding effects are self-only | healing a Downed character skips the Injury Table (they are healed up) | MEDIUM |
| G8.6 | `CombatRunner.cs:709-711`; `ICombatLog.cs` (`DeathSave` text) | Success is logged as **"Stabilised"** (mechanically nothing changes ✓) | no stabilise state; success = still Downed, still Helpless | LOW (wording) |

Correct already: death save d20 11+ (`CombatRunner.cs:709`); a success changes nothing; there's no "Dying"
state and no three-strikes. The failure branch (`LifePoints--`) is under R8: the Injury Table is STATED,
but its link to Life Points and its weights are OPEN.

### §9 Heroic Opportunities (RULED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G9.1 | — | not implemented | PC: 1 per Expedition, spend for an extra Standard Action | HIGH |
| G9.2 | — | not implemented (affects the Champion) | Elite 1, Prime 2 per encounter; Prime Action Recovery | HIGH |

### §10 Grid, size, reach (STATED)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G10.1 | `CombatRunner.cs:717-719`; `AIBehaviour.cs:125-133` | Range is guessed: any power that attacks with PER or INT, or mentions "spaces", gets range 10. Vorn's melee Bite / Prey / Vicious Howl (PER) and Mosskin's Melee 3 powers hit from 10 squares | Small/Medium reach **1**; powers use their stated range | MEDIUM |
| G10.2 | `CombatGrid.cs:167-197`; `CharacterBuilder.cs` | Close Blast N and Line N are modelled as a Close **Burst** N around the attacker (Vicious Howl, Exothermic Reaction, Fragrance: blasts; Secreted Resin: a line → single target) | blast/burst/line shapes per their keyword | MEDIUM |
| G10.3 | — | No size; every creature is 1×1, reach 1 | size → space and reach table | LOW (all sim creatures are Medium) |
| G10.4 | `CharacterBuilder.cs:138` | Stalk applies a "Concealed" condition that does nothing; no cover or concealment | Total Concealment: attacker −5 (no miss chance) | LOW |

### §11 Monster conditional-damage envelope (design-time)

| id | code | now | rule | sev |
|---|---|---|---|---|
| G11.1 | `Sim/Headless.cs`; `CombatRunner.cs:690-703` | The summary only flags damage applications of 0–1 | the sim's low-damage check should know the envelope: typical round ≤ 2.0× baseline, peak ≤ 2.5×; ongoing 0.60 × D, etc. | LOW (tooling) |

### "Things the code must NOT do" — status

| rule | status |
|---|---|
| Build monster stats from attributes | **violated**: G2.1 (attack and damage use `def.pow/agi/int` via `GetStat`, `CombatRunner.cs:734`) |
| Resistance on a multi-typed attack unless all types resisted | not violated: there are no multi-typed attacks (G4.2) |
| Add Vulnerables or Shieldings together | not violated (Shielding replaces; Vulnerable is absent) |
| Roll recharge for PCs / tick cooldowns for monsters | not violated (`CombatRunner.cs:259-261, 284`) |
| Treat a successful death save as progress | not violated mechanically; the log says "Stabilised" (G8.6) |
| "Dying" exists | not violated |
| Half a Move to stand from Prone | not violated (Prone is inert — G7.6) |

---

## Rules the code doesn't implement at all

Collected from the tables above:

| rule | sev |
|---|---|
| Monster math: Level/Role/Tier, the role tables, tier traits, damage modifiers | HIGH |
| Heroic Opportunities (PC, Elite, Prime) and Action Recovery | HIGH |
| Defiance | HIGH |
| Saving throws for *save ends* | HIGH |
| Mechanical effects of Dazed, Prone, Slowed and Weakened, and CS from conditions | HIGH |
| Immediate Actions / triggered abilities (EnemyDef `triggeredAbilities` never reach the Combatant) | HIGH |
| Opportunity Attacks | MEDIUM |
| Standard as second Move; Simple Action; Free Actions | MEDIUM |
| Collision and falling damage | MEDIUM |
| DEFEND | MEDIUM |
| Running, Charging | MEDIUM |
| Vulnerable; multi-typed attacks (and so the all-types resistance rule); Immune | MEDIUM |
| Rally spending between encounters (player choice) | MEDIUM |
| Downed → Helpless; healing a Downed character | MEDIUM |
| Combat Maneuver (shift) | LOW |
| Creature size and reach; cover and concealment; terrain | LOW |
| Conditions not used by sim content (Blinded, Dominated, Insubstantial, Unconscious, Petrified, Transformed and the "others" list) | LOW |
| Phantom / Mechanid packages | LOW |

`AbilityEffectSystem.cs` deserves a note. It looks like an implementation of conditions, forced movement,
Shielding and Rally, but every `Effect_*` is a stub that only writes a log line (`:184-311`).
`RegisterCoreEffects` is never called and the sim never uses the registry. `AbilityDef`/`ArmourDef`/
`WeaponDef`/`RaceDef` load from XML, but nothing in combat reads them.

---

## What the code does that no rule covers

| id | code | behaviour | impact |
|---|---|---|---|
| X.1 | `CombatRunner.cs:472` | PCs get **+1 to hit** on every attack | HIGH |
| X.2 | `CombatRunner.cs:534` | PCs get **+2 damage** on every hit ("tree damage bonus") | HIGH |
| X.3 | `CombatRunner.cs:299-311` | On Mosskin's turn, if any non-Downed ally is under 60 % PD, that ally spends a Rally and heals by its Rally value. It costs Mosskin's whole turn, but uses no power, cooldown or rule | HIGH (it's the party's main healing) |
| X.4 | `CombatRunner.cs:533` | A crit doubles the whole damage roll, stat bonus included | MEDIUM — VOL_RULES doesn't say what a crit does (R3) |
| X.5 | `CombatRunner.cs:473` | Flanking gives +2 to hit | MEDIUM — VOL_RULES defers the modifier to the GDD (R2) |
| X.6 | `CombatRunner.cs:206` | Initiative is a d20 + AGI + PER roll, once per encounter | LOW — VOL_RULES gives the Initiative stat, not the roll |
| X.7 | `CombatRunner.cs:728` | Any damage roll is at least 1 | LOW |
| X.8 | `CombatRunner.cs:386`; `AIBehaviour.cs:91,196` | Monsters never target a Downed PC | MEDIUM — hides G3.3/G8.4 |
| X.9 | `CombatRunner.cs:516, 611, 653` | Powers keyed by **name substring**: "Cleave", "Unavoidable" (miss deals POW), "Triage" | LOW |
| X.10 | `CombatRunner.cs:550-555, 602-603` | Ongoing damage and Regen add a condition or log line but never deal or heal anything (Thorn, Sting, Physician's Strike, Unstoppable Attacks, Avalanche) | MEDIUM — ongoing damage isn't in VOL_RULES §7 at all |
| X.11 | `CombatRunner.cs:539-548, 747-752` | "MoxiePenalty" condition lowers the Moxie **defense** by 1 + INT (the CharacterBuilder comment says "Moxie saves") | MEDIUM — not a canonical condition |
| X.12 | `CombatRunner.cs:216` | Combat ends after 30 rounds | LOW |
| X.13 | `CombatRunner.cs:154-159` | Between encounters: conditions cleared, PC cooldowns **not** reset, enemy cooldowns irrelevant | LOW |
| X.14 | `CombatRunner.cs:673-677` | Resistance is applied before Shielding | LOW — order unstated |
| X.15 | `Combatant.cs:27` | "Wounded" is `IsBloodied` and uses ≤ half | LOW — rule says **below** half, and the name is the 4E term |
| X.16 | `CombatRunner.cs:375-381` | Enemy AI looks up its def by **name substring** ("Champion" → `Instar_Soldier_T3_Elite`) | LOW |
| X.17 | `GridPosition.cs:22` | Distance is Chebyshev (diagonals cost 1) | LOW — not stated in VOL_RULES |
| X.18 | `CombatRunner.cs:805` | Every non-minion monster power defaults to Slashing before the formula is parsed | LOW |

Data notes, which disagree with their own descriptions rather than with VOL_RULES:
- Stinger Jab says "Ongoing 3/8 Poison" but its effect is `ApplyCondition_Prone` (`Instar_Tier1.xml:281-284, 363-366`).
- Twin Stinger says Weakened on a crit but applies Slowed on every hit (`:439-442`).
- Pheromone Burst's "Close Burst 3" isn't parsed, so it's single-target (`:143`).
- Monster powers with `attackFormula` "Self" / "Free — Self" / "Self — Move" have no `" vs "`, so if used they resolve as an attack with stat 1 vs AD (`CombatRunner.cs:809-814, 734-745`).

---

## Needs a ruling from Travis (OPEN / UNDER REVIEW / unstated — not counted as gaps)

| id | question | why it matters to the code |
|---|---|---|
| R1 | **§2 attack rows UNDER REVIEW** (they conflict with `VoL_Defence_Formula`). Code: the monster attack bonus is an attribute (Champion POW +6; Spitter INT +8). Table at L11: +18 vs AD and +15 vs the three (Artillery ranged +20 / +17) | Implementing §2 means choosing an attack row. VOL_RULES says implement as written and flag it — confirm that's still the plan |
| R2 | **Flanking / Combat Superiority modifier** is "the GDD's", not in VOL_RULES. Code: +2 (`CombatRunner.cs:473`) | Need the number (and whether CS from conditions uses the same one) |
| R3 | **Crit damage** — VOL_RULES says when a crit happens, not what it does. Code doubles all damage (X.4). And does a natural 20 always hit? | Needed for G3.2 |
| R4 | **Instar damage type** — §4 says "Instar attacks are Slashing", but also that a natural attack declares its own. The defs declare Piercing (stingers), Crushing (Mandibles, Charge) and Acid (Spitter) | Decide before fixing G4.1, which would make the Spitter's Acid actually Acid |
| R5 | **Monster recharge vs CD** — §6 says monsters "roll a recharge die at the start of their turn", converted "as CD 2/3/6", and the must-not list forbids ticking monster cooldowns. Is a monster CD N a d6 roll (`round(6 ÷ faces)` as the expected value) or a countdown? The code rolls d6 | Decides how G6.1/G6.2 get fixed; CLAUDE.md also lists "the CD ladder for NPCs" as debt |
| R6 | **§8 OPEN: Injury Table vs Life Points**, and its weights and die size. Code: a failed death save costs 1 Life Point; at 0 the PC dies (`CombatRunner.cs:711`); PC Life Points = STA | The Downed loop can't match §8 until this is settled |
| R7 | **§8 OPEN: Injury Table for NPCs.** Code: an NPC at 0 PD dies outright (`CombatRunner.cs:685`) | — |
| R8 | **Feared** — "no definition recorded". Chest Thump applies it and it does nothing | Needs a definition or the power needs rewording |
| R9 | **Squeezing** — no rule | Not used yet |
| R10 | **Monster Level and Role fields** — EnemyDefs have only `dungeonLevel` and an AI behaviour. Are Level = dungeonLevel, Soldier caste = Soldier role and Spitter = Artillery (the assumptions above)? | Required for G2.x |
| R11 | **Rounding** in "highest attribute ÷ 3", "maxPD ÷ 4" and the role multipliers | Small, but the numbers above assume rounding down |
| R12 | **Ongoing damage and Regen** are used by PC powers and monster descriptions, but VOL_RULES §7 doesn't define them (only §11's envelope) | Needed for X.10 |
| R13 | **What CD N means precisely** — the code makes a CD 3 power unavailable for the next 3 rounds, so it's usable every 4th round | Confirm |

---

## Where CLAUDE.md disagrees with VOL_RULES

These are for information. Fixing them is a separate CLAUDE.md change.
- **"Rally / Resurgence: … Resurgence spends one to heal, once per dungeon."** VOL_RULES §8 has
  **Defiance** (CD 5) and no Resurgence.
- **"Wounded = half PD."** VOL_RULES: **below** half PD.
