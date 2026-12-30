# VoL combat rules — the target the Unity code must match

Extracted 2026-12-08 from the design docs on `D:\VoL\docs\` for the rules re-sync. Each rule names
its source and its status. **LOCKED / STATED / RULED** = settled by Travis; the code is wrong where it
disagrees. **PROPOSED / OPEN** = not settled; do not implement, flag instead.

Vocabulary: **PD** = Passive Defense, the hit-point pool. **AD** = Active Defense (the armoured target
number). **The three** = Reflex, Metal, Moxie. **Wounded** = at or below half max PD (4E "bloodied") — RULED 2026-12-08.
**Shunt** = forced movement by someone else (4E "slide"). **Combat Maneuver (CM)** = moving yourself
without provoking (4E "shift"). **Simple Action** = 4E "minor action". **Rally** = 4E healing surge.
**Heroic Opportunity** = 4E action point. **CD N** = cooldown N.

---

## 1. Attributes and derived numbers — LOCKED (`VoL_Conversion_Baseline` §2–5)

Six attributes: POW, AGI, STA, INT, CUN, PER. Baseline 1 each; species +3/+2/+1; +2 free at creation;
+2 per level. Level cap 32.

**Defences use the Defence Formula (LOCKED 2026-08-27, `VoL_Defence_Formula`), which supersedes the
older `10 + attribute` lines in the Baseline doc. (Corrected 2026-12-08 — the first version of this
file carried the stale lines.)**

```
Defence = 14 + (level − 1) + floor(attribute ÷ 5)
```

| statistic | formula |
|---|---|
| Active Defense | 14 + (L−1) + min(floor(AGI ÷ 5), armour's Max-AGI cap) + armour bonus |
| Reflex | 14 + (L−1) + floor(max(AGI, INT) ÷ 5) |
| Metal | 14 + (L−1) + floor(max(POW, STA) ÷ 5) |
| Moxie | 14 + (L−1) + floor(max(CUN, PER) ÷ 5) |
| Initiative | d20 + floor(PER ÷ 3) — AGI does not contribute (GDD v0.9). Monster initiative not yet rebuilt. |
| PD, player character | 20 + 2×STA + 5×(level − 1) — level-1 benchmark is **28**. PD is NOT on the Defence Formula. |
| PD, Tier-1 Instar (legacy fit) | 8 + 2×STA — superseded for converted monsters by §2 |
| Base Speed | by species: Verdanthos 5, Theranyx 7, all others 6. Armour: Extra Light +2, Light +1, Medium/Heavy 0 |

---

## 2. Monster numbers come from level + role + tier — LOCKED (`VoL_Monster_Math`)

**A monster's defenses, PD, attack bonuses and damage derive from Level (L), Role and Tier** — never
from its attributes. **Its attributes are real and still used** wherever a rule or ability names them:
"Ongoing INT Acid" means its INT, skill checks, attribute-keyed riders. **Its gear
is flavour** (`VoL_Conversion_Baseline` §8a). (Corrected 2026-12-09 — the first version of this file
said attributes were flavour, which is wrong; code that zeroed monster attributes must be reverted.)
`STEP = floor((L − 1) / 8)`.

| | Brute | Soldier | Skirmisher | Controller | Lurker | Artillery |
|---|---|---|---|---|---|---|
| Active Defense | L+11 | L+15 | L+13 | L+13 | L+13 | L+11 |
| hard / middling / easy defense | L+17 / L+13 / L+10 — same for every role |
| attack vs AD | L+6+STEP (Artillery ranged: L+8+STEP) |
| attack vs the three | L+3+STEP (Artillery ranged: L+5+STEP) |
| PD | ×1.30 | ×1.05 | **28 + 3L** (baseline) | ×0.95 | ×0.80 | ×0.85 |
| damage per hit | ×1.20 | ×0.90 | **4 + L** (baseline) | ×0.90 | ×1.30 | ×1.30 |

Which defense is hard/middling/easy, by role: Brute Metal/Reflex/Moxie · Soldier Metal/Moxie/Reflex ·
Skirmisher Reflex/Metal/Moxie · Lurker Reflex/Moxie/Metal · Controller Moxie/Metal/Reflex ·
Artillery Moxie/Reflex/Metal.

**Every monster def carries a `role`** (RULED 2026-12-08). Current assignments: Soldier caste → Soldier,
Spitter → Artillery. A def without a role is a data error, not a default.

**Monster crit chance is a flat 5 %** (RULED 2026-12-09) — monsters have no CUN. ⬜ Monster initiative
still unruled (code uses d20 + 0).

Tiers: **Minion** PD 1, damage half, flat, no dice · **Standard** baseline · **Elite** PD ×2, 2 attacks per
round, +2 saves, 1 Heroic Opportunity · **Prime** (4E solo) PD ×4, 3 attacks per round, +5 saves,
2 Heroic Opportunities, Action Recovery. No defense bonus for Elite/Prime.

Modifiers: multi-target −2 to hit and ×0.75 damage · cooldown power ×1.5 damage (Standard-Action
powers only; never on a power that makes more than one attack) · **band tax ×0.75** (`VoL_Monster_Math`
§A.5, STATED): Brute/Soldier/Skirmisher/Lurker attacking at **range**, Artillery attacking in **melee**;
Controllers never pay it. Minion flat damage takes no band tax.

**Prime Action Recovery** (§B.1, STATED 2026-09-08): when a Prime **ends its turn**, any Dazed, Stunned
or Dominated effect on it ends. Elites do NOT get it.
**Monster Defiance** (§B.2, STATED 2026-09-12): costs no Rally; once per encounter; restores 0.50 × max
PD; the block's other clauses carry verbatim.
**Auras** (§D, STATED 2026-09-08): same-named auras from *different* creatures stack (a character in
*n* overlapping Gnashing Hordes takes all *n*); an aura never stacks with itself; binary-state auras
(Concealment, immunity) apply once. Monster hit chance against the party ≈ 0.55 by construction.

⚠️ The attack rows are **UNDER REVIEW** (conflict with `VoL_Defence_Formula`; the defense doc is the
target). Implement as written; flag, don't retune.

---

## 3. The attack roll — LOCKED (Combat GDD §9; `design-rules`)

- **d20 + attacker's best applicable stat vs the target's weakest applicable defense.** The attacker
  always chooses the most favourable pairing the ability allows.
- Hit on total ≥ defense. **Critical chance = 5 % + floor((CUN × 2) ÷ 7)** (GDD v1.0, LOCKED
  2026-09-02) — 15 % at the attribute ceiling; CUN applies to every attack. Every hit against a
  **Helpless** target crits. Expanded crit range on an item converts to +5 % per widened number.
  **A crit deals the maximum possible damage for the attack** (all dice at max, plus modifiers) —
  RULED 2026-12-08. **Order: resolve the hit first; only a hit rolls for crit** (RULED 2026-12-08).
  A crit never turns a miss into a hit, and a natural 20 has no special meaning.
- Saving throws: **d20, succeed on 11+.** Conditions marked *save ends* are rolled at the **end** of the
  affected creature's turn. **A condition with no stated duration is *save ends*** (RULED 2026-12-08). `UNBOUND (…)` creatures also save at the start of their turn.
- **Combat Superiority** (4E combat advantage, from flanking or a granting condition): **+2 to hit** —
  RULED 2026-12-08.

---

## 4. Damage types and resistance — LOCKED (Combat GDD §6.10–6.11)

Fourteen types. Physical: **Piercing, Slashing, Crushing.** Elemental: **Acid, Air, Earth, Electricity,
Fire, Star, Void, Water, Sonic.** Other: **Mind, Poison.** Capitalised on the sheet.

- A weapon attack takes its type **from the weapon** (its `Group`); the ability text never names one.
  A natural attack declares its own. **Instar damage type depends on the attack** (RULED
  2026-12-08) — the defs' per-attack types stand; "Instar are Slashing" was only a default.
- **Resistance applies only if the target resists EVERY type the attack deals**, and then reduces by
  the **lowest** of those resistances (RULED 2026-12-12). An attack typed
  `Fire · Poison` against `Resist 10 Fire` is **not** reduced. Dual-typing is a deliberate resistance
  bypass.
- **Vulnerable stacks by highest-wins, never adds.** `Vulnerable 5 all` is a floor; a typed Vulnerable
  replaces it only where higher.
- **Shielding** (temporary PD): highest wins, never adds. Damage comes off Shielding before PD.
- Phantom natural attacks are Void; Phantom package: Immune Disease, Poison; Resist 10 Void;
  Vulnerable 5 Star. Mechanid package: Immune Disease, Poison.

---

## 5. Action economy — STATED (Combat GDD §7–8; `VoL_Action_Economy`)

A turn is **one Standard, one Move, one Simple, any number of Free.** Standard may be spent as a second
Move. Simple = 4E minor, **once per round.**

- **Move:** your Speed in spaces **or** a 1-space Combat Maneuver — not both. Movement cannot be split
  around a Standard Action.
- **Combat Maneuvers do not provoke** (two named monster exceptions on the sheet).
- **Forced movement** (Push / Pull / **Shunt**) does not provoke; Restrained creatures cannot be moved.
- **Collision:** 1d6 per space of forced movement the collision prevented; save 11+ for half. The thing
  collided into takes the same, saves for none. **Collision damage is Crushing** (RULED 2026-12-12).
  **The grid edge is not a wall** — each map says what its edge is; in the sim, forced movement off the
  edge simply stops with no collision (RULED 2026-12-12). **Falling:** 1d6 per space, save for half.
- **Opportunity Attacks:** any number per round but **no more than one per enemy's turn**. Provoked by
  moving out of an adjacent space voluntarily, or making a ranged attack while adjacent. CMs, teleports
  and forced movement never provoke. Dazed, Stunned, Surprised cannot make them.
- **Immediate Actions:** **one per round**, never on your own turn. Interrupts resolve before the
  trigger (and can invalidate it); Reactions after it. A triggered effect that names no action type behaves as a Reaction. One whose text says **"as a free action"** is a free-action trigger — not an Immediate: it fires every time its trigger happens, own turn included, with no once-per-round limit (RULED 2026-12-09).
- **Standing from Prone costs the whole Move Action.** A Prone creature may crawl.
- **Running:** per GDD §8.6. **Charging:** per GDD §8.7.
- **DEFEND** — universal Standard Action: +4 to all four defenses until the start of your next turn;
  ends immediately if you attack.
- **Moving through allies** (RULED 2026-12-29): a creature may move through an ally's space but may
  not end its movement there. Never through an enemy's.
- **Underground light** (RULED 2026-12-29): caves and dungeons are always lit enough to fight — no
  default obscurement, no torches, no dark-vision, no time of day in this build.
- **Difficult terrain is undifferentiated** — there is one kind, and "ignores difficult terrain" is one
  trait however it is named on a block.

---

## 6. Cooldowns and recharge — STATED (`VoL_Conditions`; `VoL_Monster_Math` §A)

- **There are no recharge dice in VoL, for anyone.** Every ability, player or monster, has a flat
  cooldown: using it sets `CD = N`, which ticks down one per round and is usable again at 0.
  4E recharge dice were converted into flat cooldowns by the ladder: Recharge 4–6 → **CD 2** ·
  5–6 → **CD 3** · 6 → **CD 6**; formula `CD = round(6 ÷ faces)`. (The first version of this file
  said monsters roll a die — wrong; the ladder exists to replace the die.)
- A 4E **encounter** power is **CD 3 on a player, CD 6 on a monster.** A 4E **daily** is **CD 10**
  (longer than one encounter). CD 10 is not a true daily.
- Escalating cooldowns (`CD3Esc` etc.) exist for players; the item-side rule is pity-timer percentages
  for triggered/proc effects (+10 % per failure, reset on fire), not cooldowns.
- Conditional recharge ("recharges when it uses X") carries verbatim.

---

## 7. Conditions — the canonical list (`VoL_Conditions` §1)

Every condition must be **applied mechanically**, not just tracked. Those the sim uses today:

| condition | effect |
|---|---|
| **Dazed** | grants Combat Superiority · only 1 action · no Opportunity Actions |
| **Stunned** | grants CS · no actions · cannot flank |
| **Immobilized** | cannot move (may still teleport; may be force-moved) |
| **Restrained** | grants CS · Immobilized · cannot be force-moved · −2 to attacks |
| **Slowed** | Speed is 2 |
| **Prone** | grants CS · +2 all defenses vs non-adjacent · −2 to attacks · stand = full Move Action |
| **Weakened** | deals half damage |
| **Blinded** | grants CS · −5 to your melee and ranged attacks · cannot flank |
| **Helpless** | grants CS · **all hits against you crit** |
| **Dominated** | Dazed, and only takes actions the dominator chooses |
| **Insubstantial** | all damage to you halved |
| **Feared** | RULED 2026-12-08: on its turn the creature moves away from whatever feared it at full Speed by the most direct route; while Feared it will not move closer to the source. The defense a fear effect targets is whatever the ability says — there is no fixed "fear defense" (RULED 2026-12-08). |
| **Unconscious** | Helpless · −5 all defenses · no actions · Prone |
| **Petrified** | no actions · Resist 20 all · **ends at end of encounter** (RULED 2026-09-12) |
| **Transformed** | no actions, Speed 0, keeps defenses · save ends · permanent on 3rd failed save |

**Ongoing N [type]** — STATED (4E baseline, kept): take N damage of that type at the **start** of your
turn; save ends. Resistance and Vulnerable apply to each tick. Two ongoings of the same type don't
stack — highest wins; different types stack.
**Regeneration N** — STATED (`VoL_Lore_Part2` §8bd.1): regain N PD at the **start** of your turn,
unconditionally unless the block says otherwise. Regen does not work while Downed.

| **Engaged** | RULED 2026-12-28: when you *engage* a target it becomes Engaged with you; an Engaged creature takes **−2 to hit on any attack that does not include you**. |

Others defined on the sheet: Confused, Dazzled, Deafened, Engaged, Exhausted, Fatigued, Nauseated,
Shaken, Surprised, Invisible. `Dying` in the old table is **stale**: the state is **Downed** (§8).

---

## 8. Rallies, Downed, death — LOCKED / STATED (`VoL_Conversion_Baseline` §5a; `VoL_Injury_Table` §1)

- **Rally value = max PD ÷ 4.** **Rallies per Expedition = 5 + (highest attribute ÷ 3).** The pool
  does not refresh until the Expedition ends.
- **Defiance** — universal: Standard Action, **CD 5**, spend a Rally, recover PD = Rally value, +2 all
  defenses until the start of your next turn. Cannot be used while Downed. (Replaces 4E Second Wind.)
- **Between encounters:** each character may spend any number of Rallies at base value, no action.
  **Never automatic** — always the player's choice.
- **Life Points (PCs only) = 3 + floor(STA ÷ 5)** — RULED 2026-12-16. **Monsters have no Life
  Points: at 0 PD they die.** (The Baseline's "Life Points = STA" line is retired.)
- **Downed** (PD 0): Downed + **Helpless**. Every turn a **death save** (d20, 11+). Success: nothing
  changes — still Downed, still Helpless. Failure: lose a Life Point and **roll on the Injury Table**.
  A row that does not bring you up leaves you Downed and still saving. The Life Point that reaches
  zero is death — no roll. Being healed while Downed skips the table. There is no stabilise state and
  no three-strikes. (RULED 2026-12-16.)
- **Attributes never drop below 1** from any condition or injury penalty (RULED 2026-12-16).
- **Damage while Downed — RULED 2026-12-09:** damage to a Downed character is applied normally (it
  is not discarded), and being damaged while Downed **forces a death save immediately**, in addition to
  the one every turn. A failed forced save works like any failed death save (Life Point loss → Injury
  Table).
- **Life Points and the Injury Table — RULED 2026-12-08:** every time a character takes Life Point
  damage, they roll on the Injury Table. A failed death save is one way Life Point damage happens; it
  is not the only one. **The Injury Table is player-only** — NPCs and monsters never roll on it; at
  0 PD they are simply out of the fight (dead or defeated per the encounter).
- **The Injury Table is RULED (2026-12-12)** — full text in `docs/VOL_INJURY_TABLE.md`. d89, equal
  weights. Rolled once per Life Point lost; recursion allowed; PCs only. Recovery tiers run in
  **days** (the unit of time: one expedition = 1 day): Severe = 2d6 days in town then daily Anatomy
  DC 20; Major = 1d6 days then DC 15; Trauma = daily DC 20; Injury = end of expedition; Minor = 10
  rounds or a Rally; Next-encounter boons; Permanent. **Poisoned** = Weakened + Vulnerable 5 Poison.

---

## 9. Heroic Opportunities — RULED (`design-rules`; `VoL_Monster_Math` §B)

Works as 4E's action point: spend one to take an extra Standard Action on your turn. **One per
Expedition** for a player character. Elite monsters have 1, Primes 2, per encounter. Primes also have
**Action Recovery** (`VoL_Monster_Math` §B.1).

---

## 10. Grid, size, reach — STATED (`VoL_Conditions`; `VoL_Terrain_Model`)

| size | space | reach |
|---|---|---|
| Tiny | four per space | 0 |
| Small · Medium | 1×1 | 1 |
| Large | 2×2 | 1–2 |
| Huge | 3×3 | 2–3 |
| Gargantuan | 4×4 | 3–4 |

Cover and concealment per `VoL_Conditions` §2: Total Concealment gives the attacker −5 (replaced the
old 50 % miss chance, 2026-09-03). Squeezing: ⬜ no rule.

---

## 11. Monster conditional-damage envelope — STATED (`VoL_Monster_Math` §A) — design-time only

Not a runtime rule, but the sim's low-damage check should know it: a monster's typical round ≤ 2.0 ×
baseline, peak ≤ 2.5 × baseline and the excess must be avoidable. Guaranteed damage replacing an
attack = 0.66 × D; ongoing N = 0.60 × D; aura = 0.66 × D; gated bonus = 0.50 × D.

---

## 12. Specific ability rulings — RULED 2026-12-08 / 2026-12-12

- **Skarrix — Vulnerability 5 Void on any target hit** is a live **passive**, to be wired (RULED
  2026-12-12). Vulnerable highest-wins applies (§4).
- **Instar triggers, action types (RULED 2026-12-12):** `Scatter` — free, no action · `Alert Pheromone`
  — free trigger; the +2 Initiative re-sorts turn order from the next round · `Carapace Brace` —
  passive, no action, no once-per-round limit · `Press the Line` — **Reaction** (one per round).

- **Chest Thump (Actolia racial, CD3Esc):** Close Burst 2, STA vs Moxie. **No damage.** Hit: Feared.
- **Aggression (Actolia racial, CD3):** Close Burst 3, STA vs Moxie. **No damage.** Hit: Push 1 and
  **Weakened** (RULED 2026-12-08; the "−2 to attacks" comment is stale).
- **PC ability text is the truth** (RULED 2026-12-28): where the sim's code did less than the ability's
  design text, implement the text. Source of truth per tree is its workbook on `D:\VoL\<Tree>_vNN.xlsx`
  and the Racial GDD. Specific rulings from that pass:
  - **Darkness of the Void:** the Moxie-save penalty is **ceil(INT ÷ 3)**, not 1+INT, until end of
    your next turn.
  - **Alternate Dimensional Knowledge:** Vulnerable 5 Void **until the end of your next turn** (not
    save ends).
  - **Fragrance:** Stunned → on 1st successful save Dazed → 2nd save Slowed → 3rd save ends.
  - **Black Hole:** sustain is a **Move Action** each turn; a Standard moves the centre 1; the
    cooldown starts when you stop sustaining.
  - **Expertise:** while on cooldown, any target you hit may be pushed 2.
  - **Combat Reflexes** is the **Two-Handed** tree passive, not Lycopex. **Jailbreak** (2H CD3) is
    missing from the sim and must be added.
  - **Unstoppable** is a Simple action with no stand-from-Prone clause (the old C# comment was wrong).
  - **Fold Space** is a Move-action teleport 5, no provoke, +2 AD, stacks with Void Step.
  - **Unavoidable Blow + Crushing passive:** both miss damages apply — **they stack** (2 × POW on a
    miss). RULED 2026-12-28.
  - **Avalanche:** "all adjacent enemies" = adjacent to the user; "5 turns" = five of the user's turns;
    the Special starts on use; the Special's Slowed lasts **until the end of your next turn**.
  - **Natural-attack damage types:** Claw Slashing · Frenzy Crushing · Bite Piercing · Snap Piercing ·
    Prey Piercing · Thorn Piercing · Grasping Roots Crushing · Entangle Crushing. Physician's Strike's
    ongoing damage takes the weapon's type.
  - **Alternate Dimensional Knowledge** applies its Vulnerable **before** the attack's damage.
  - **Entropic Leach:** "the amount you gained" = Rally value + the 1d6+INT.
  - **Void Step** (Void base passive): +2 AD until the start of your next turn if you moved 3+ spaces
    this turn.
  - **Stalk:** Partial Concealment (−2).
  - **Memory of the Extyn** is a free-action trigger, usable on your own turn — it may re-roll your own
    miss or failed save.
  - **Battlefield Medicine** resets **Defiance's** cooldown on self or one adjacent ally.
  - **Ability slots:** no `AtWill1/Tier1…` labels in final code — an ability's position is its
    **row order in the tree sheet** (`treeLevel`).
  - **Weapon attacks (`[W]`) take their dice and damage type from the equipped weapon**, never from
    the ability def; natural attacks carry their own.
- **Mosskin's heal** making the *target* spend a Rally is **intended** (RULED 2026-12-08) — it is the 4E
  healing-word pattern: target spends a Rally, regains Rally value plus the ability's bonus.
- General: an ability with no damage line deals **zero** damage on a hit. The resolver must never
  substitute a default.

---

## Things the code must NOT do

- Derive a monster's defenses, PD, attack or damage from its attributes (§2) — or zero its attributes;
  they are live for everything else.
- Apply resistance to a multi-typed attack unless every type is resisted (§4).
- Add Vulnerables or Shieldings together (§4).
- Roll recharge dice for anyone — every cooldown is a countdown (§6).
- Treat a successful death save as progress (§8).
- Deal damage from an ability that has no damage line (§12).
- Roll injuries for NPCs or monsters, or let a PC take Life Point damage without an injury roll (§8).
- Let anything "Dying" exist — the state is Downed (§8).
- Charge half movement to stand from Prone — it is the whole Move Action (§5).
