# The Injury Table — v2, RULED 2026-12-12

*The consequence table rolled whenever a player character loses a Life Point. Built row by row with
Travis on 2026-12-12 from his d100 sheet; every row below is RULED unless marked ⬜. v1 (2026-09-07)
is superseded; its §1 Downed loop stands and is repeated here.*

---

## 1. When the table is rolled — RULED

- **Every time a character takes Life Point damage, roll once on the table.** A failed death save
  is one way that happens; it is not the only one.
- **Player characters only.** NPCs and monsters never roll; at 0 PD they are out of the fight.
- **Downed loop** (STATED 2026-09-07): 0 PD → Downed + Helpless. Every turn a death save, d20 ≥ 11.
  Success = nothing changes. Failure = lose a Life Point → roll here. Being healed while Downed skips
  the table. Damage to a Downed character is applied and forces an immediate death save (RULED
  2026-12-09).
- **Recursion is allowed** (RULED 2026-12-12): a row that says "suffer one failed death save" costs a
  Life Point and triggers another roll, which may chain.
- **The die is the row count: d89, equal weights.** Weights can be added after playtesting.
- **Life Points = 3 + floor(STA ÷ 5)** (RULED 2026-12-16). The Life Point that reaches zero is death
  and rolls nothing. Monsters have no Life Points. A row that does not bring you up leaves you Downed
  and still making death saves.

## 2. Time, recovery and who heals you

**The unit of time is the Day** (RULED 2026-12-12): one expedition with no long rests = 1 day; one
overland move = 1 day; production is quoted in days. A cycle is 32–68 days.

| recovery tier | what it takes |
|---|---|
| **Severe** | **2d6 days in town** (expedition days don't count; penalties apply throughout), then at the end of every day in town an **Anatomy check DC 20**. Success = healed. Fail = tomorrow. |
| **Major** | **1d6 days in town**, then daily **Anatomy DC 15**. |
| **Trauma** | No base days; daily **Anatomy DC 20** in town. |
| **Rest (N days)** | N days in town, no roll. |
| **Injury** | Clears at the end of the expedition. |
| **Minor** | 10 rounds, **or the moment you spend a Rally.** |
| **Next encounter** | Lasts until the end of the *next* encounter. |
| **Permanent** | Never heals. Where a cure is named (Regeneration, magical prosthetic) it does not exist yet; the name is kept so the table has somewhere to point. |

The check is made by the best Anatomy available in town — a party member, or a healer building.

**Healer buildings** (RULED 2026-12-12; un-archives the Hospital parked 2026-08-30 — ⬜ carry into
`VoL_Expansion_Ideas` and the building list):

| tier | building | needs | effect |
|---|---|---|---|
| 1 | **Healer's Tent** | nothing (T1) | Lets recovery checks be made without a party member standing in; Injury-tier rows clear between expeditions |
| 2 | **Infirmary** | Priesthood | Recovery check DC −5; cures "until cured" rows once per day without a roll |
| 3 | **Bimaristan** | Anatomy + Architecture | Halves base days; DC 15 for everything; the only cure short of waiting for a Punctured Lung or Fractured Spine |

Numbers are a first pass — *"we can always adjust later with playtesting."*

**Translation conventions used throughout:** disadvantage → −2 (−5 where crippling) · 5E DC saves →
VoL save 11+ · CON/WIS/DEX saves → Metal/Moxie/Reflex · Medicine → **Anatomy** (INT) · Intimidate →
Fear-tagged abilities · Persuasion → **Influence** (CUN) · all senses → **Awareness** (no per-sense
tracking, RULED) · 1 minute → 10 rounds · short rest → Between Encounters · long rest → end of
expedition. **Poisoned** (not on the condition sheet) = **Weakened + Vulnerable 5 Poison** (RULED).

---

## 3. The table — d89

Numbers in brackets are the row's position on Travis's original d100 sheet.

### Death and dismemberment — Permanent

| d89 | row | effect | heals |
|---|---|---|---|
| 1 | **Killing Blow** [1] | Dead. Decapitation, pierced heart, whatever the log says. | Never |
| 2 | Lose an eye [2] | −2 ranged attacks, −2 Awareness | Regeneration |
| 3 | Lose nose [3] | −2 Influence, −2 Awareness | Regeneration |
| 4 | Lose ear [4] | −2 Influence, −2 Awareness | Regeneration |
| 5 | Lose teeth [5] | −2 Influence | Regeneration |
| 6 | Lose an arm [6] | One-handed only: no two-handed weapons, no weapon + shield | Regeneration / magical prosthetic |
| 7 | Lose a leg [7] | Speed halved; moving more than 2 spaces in a turn = Reflex save or Prone | Regeneration / magical prosthetic |
| 8 | Lose a hand [8] | No two-handed melee or bows; shields and crossbows fine | Regeneration / magical prosthetic |
| 9 | Lose a foot [9] | Speed halved | Regeneration / magical prosthetic |

### Finishing blows — until conscious

| d89 | row | effect |
|---|---|---|
| 10 | **Easy Prey** [10] | Every enemy within 2 spaces: Moxie save 11+; each that fails spends its next action attacking you. Pity, hunger or spite — it hardly matters to you. |
| 11 | **Finish It** [11] | Your attacker alone makes the save; on a fail it attacks you next. |
| 12 | Ruptured aorta [12] | −2 on death saves **and** one failed death save now (recurses) | Anatomy DC 25 |
| 13 | Arm artery cut [13] | −2 on death saves | Anatomy DC 20 |
| 14 | Leg artery cut [14] | One failed death save now (recurses) | Anatomy DC 20 |

### Severe injury — Severe recovery unless noted

| d89 | row | effect |
|---|---|---|
| 15 | **Broken spine** [15] | Cannot move under own power; can be carried or force-moved. **Permanent, no cure.** Effectively retired — a town job if one exists. |
| 16 | Severed muscles [16] | −5 to POW attacks and checks |
| 17 | Severed tendons [17] | −5 to AGI attacks and checks |
| 18 | Broken arm [18] | One-handed only |
| 19 | Broken leg [19] | Speed halved; moving more than 1 space in a turn = Reflex save or Prone |
| 20 | **Internal bleeding** [20] | **−1 PD every round, in or out of combat, no save**, until a **hard Anatomy check (DC 20)** stabilises it; then Severe recovery. Keeps bleeding while Downed — each point forces a death save. *Intended.* |
| 21 | Punctured lung [21] | Fatigued; not cleared Between Encounters |
| 22 | Broken rib [22] | Each turn: Metal save or Standard *or* Move, not both |
| 23 | Fractured spine [23] | Cannot move under own power; can be moved. The curable spine. |
| 24 | Busted kidney [24] | After any Standard action: Metal save or Prone |

### Major injury — Major recovery

| d89 | row | effect |
|---|---|---|
| 25 | Concussion [25+29] | −5 INT checks |
| 26 | Ruptured liver [27] | Poisoned |
| 27 | Busted kneecap [28] | Speed halved; Running or Charging = Metal save or Prone |
| 28 | Overstretched muscle [30] | −2 POW attacks and checks |
| 29 | Overstretched tendon [31] | −2 AGI attacks and checks |
| 30 | Fractured hand [32] | −5 with two-handed weapons and bows |
| 31 | Fractured foot [33] | Speed halved |

### Injury — until the end of the expedition

| d89 | row | effect |
|---|---|---|
| 32 | Mild concussion [35] | −2 INT checks |
| 33 | Minor concussion [36] | −2 Awareness |
| 34 | Broken nose [37] | −2 Awareness |
| 35 | Bleeding gut [38] | After each attack you make: Metal save or lose 1 PD |
| 36 | Bruised kidney [39] | After each attack: Metal save or Prone |
| 37 | Bruised liver [41] | Poisoned |
| 38 | Blurred vision [42] | −5 attacks |
| 39 | Deafness [43] | Deafened |
| 40 | Bruised rib [44] | Immediate actions: Metal save or lose it |
| 41 | Open wound [45] | Ongoing 1d6 Slashing each turn while conscious, until you spend a Rally |
| 42 | Sprained wrist [46] | −2 attacks with hand-held weapons |
| 43 | Sprained ankle [47] | Speed halved; Running = Reflex save or Prone |
| 44 | Pulled bicep [48] | −2 POW checks |
| 45 | Pulled thigh [49] | −2 to saves vs being knocked Prone |

### Severe mental trauma

| d89 | row | effect | heals |
|---|---|---|---|
| 46 | **New phobia** [50] | Record the creature type that Downed you. **Every** encounter with that type, from now on: Moxie save at the start or Feared of it (save ends) | Permanent |
| 47 | Despair [51] | −2 Moxie saves | Trauma |
| 48 | Insomnia [52] | Start each expedition Fatigued | Rest 1d6 days |
| 49 | Nightmares [53] | Start each expedition with one fewer Rally | Rest 1d6 days |

### Mental trauma — until Between Encounters

| d89 | row | effect |
|---|---|---|
| 50 | Catatonic [56] | Speed 0, no actions but Defend, until an adjacent ally spends a Standard on an Anatomy DC 10 |
| 51 | Flee [57] | Start of each turn: Moxie save or Feared of all enemies this turn |
| 52 | Shaken [58] | −2 Moxie saves |
| 53 | Tremble [59] | −2 AGI checks |
| 54 | Nervous twitch [60] | End of turn: Metal save or drop your held weapon (Simple action to pick up) |
| 55 | Freeze [61] | Start of turn: Moxie save or Speed 0 this turn |
| 56 | Paranoia [62] | Start of turn: Moxie save or attack the nearest creature, ally or not |
| 57 | Seek cover [63] | Next turn only: Moxie save or spend it moving away from all enemies |
| 58 | Berserk [64] | Next turn only: Moxie save or attack the nearest creature |

### Minor injury — 10 rounds, or until you spend a Rally

| d89 | row | effect |
|---|---|---|
| 59 | Pulled thigh [65] | Speed −2 |
| 60 | Limp [66] | Speed −1 |
| 61 | Ringing ears [67] | −2 Awareness |
| 62 | Crotch hit [69] | Start of turn: Metal save or Speed 0; a success ends it |
| 63 | Painful scar [70] | Immediate actions: Metal save or lose it |
| 64 | Headache [71] | −2 INT checks |
| 65 | Dislocated shoulder [72] | −2 attacks until Anatomy DC 15 (adjacent ally, Standard), a Rally, or Between Encounters |
| 66 | Dislocated finger [73] | −2 attacks until Anatomy DC 10, a Rally, or Between Encounters |
| 67 | Blood in eyes [74] | −2 ranged attacks and Awareness until you spend a Simple action to wipe it |

### Flavour — no effect

| d89 | row |
|---|---|
| 68 | Shredded clothing [75] |
| 69 | Haircut [76] |
| 70 | Minor scar on body [77] |
| 71 | Minor scar on armour [78] |

*"Avoided anything terrible… for now."*

### Special effects

| d89 | row | effect |
|---|---|---|
| 72 | Break item [80] | A random consumable in your inventory is destroyed |
| 73 | Activate item [81] | A random consumable in your inventory is used, on you, now |
| 74 | **Left for Dead** [83] | Enemies ignore you completely unless you get back up |

### Boons — until the end of the NEXT encounter

| d89 | row | effect |
|---|---|---|
| 75 | Remember me? [85] | +2 on your next attack vs the creature that Downed you |
| 76 | I thought you were dead [86] | That creature takes −2 on its next attack vs you |
| 77 | Confident comeback [87] | The next attack against you is at −2 |
| 78 | Dead-eye [88] | +2 on your next attack |
| 79 | Ready for round two [89] | +2 on your next save |

### Scars — Permanent

| d89 | row | effect |
|---|---|---|
| 80 | Memorable scar [90] | +2 to Fear-tagged abilities |
| 81 | Impressive scar [91] | +2 Influence |
| 82 | **Storied Armour** [92] | The armour you are wearing gains the keyword **`Storied`**: +2 Influence while worn. The bonus belongs to the piece, not to you. |

### Survivability

| d89 | row | effect |
|---|---|---|
| 83 | Exaggerated wound [93] | The creature that Downed you won't attack you while Downed |
| 84 | Second wind− [95] | +2 on your next death save |
| 85 | Second wind [96] | +2 on all death saves this Downed |
| 86 | Second wind+ [97] | +5 on all death saves this Downed |
| 87 | Unexpected KO [98] | Your next successful death save brings you to 1 PD, Prone |
| 88 | Unexpected KO+ [99] | You regain 1 PD now; still Prone |
| 89 | **Adrenaline rush** [100] | At the start of your next turn you regain Rally value in PD and are up, Prone |

**Cut from the sheet (11):** 26 ruptured jugular, 29 major concussion (merged into 25), 34 ruptured
intestines, 40 trapped spinal nerve, 54 alcoholism, 55 amnesia, 68 bitten tongue, 79 convenient fall,
82 muscle memory, 84 death grip, 94 exaggerated wound+ (superseded by Left for Dead).

---

## 4. Still open

- ⬜ Weights — equal until playtesting says otherwise.
- ⬜ Carry the three healer buildings into `VoL_Expansion_Ideas` (un-archive the Hospital entry) and
  the building list, with Healer's Tent at T1.
- ⬜ Regeneration and the magical prosthetic as future content.
- ⬜ Whether Despair's daily check (row 47) should be Influence rather than Anatomy.
- ⬜ The v1 ideas not on this table — *Vanished* (capture/rescue), *Combat Vet*, *Old Battle Wound*,
  *Multiple Injuries* — are parked, not rejected.

## 5. Items that depend on this

Written during the Codex Holy Symbol conversion, 2026-09-07 — unchanged:

| Keyword | Slot | PL | Dependency |
|---|---|---|---|
| `Revivify` | Implement (Symbol) | 30 | Restores a Downed ally to half max PD, ends Downed and Helpless, **rolls no injury**. |
| `Lifeline` | Implement (Symbol) | 7 | Restores a Downed ally without spending a Rally, **rolls no injury**. |
| `Courage` | Implement (Symbol) | 9 | +2 to saves against Fear effects. |
| `Warpriest` | Implement (Symbol) | 15 | Heals one ally within 5 **that is not Downed** — cannot skip the table. |
