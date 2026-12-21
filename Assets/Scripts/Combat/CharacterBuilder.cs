using System.Collections.Generic;
using System.Linq;
using BlueCrystal.Database;
using BlueCrystal.Defs;
using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// Builds prototype characters with their full ability sets read from the
    /// design spreadsheets. One character per method, fully self-contained.
    ///
    /// Ability slots per character (Level 1 uses only AW1 per tree, but all
    /// abilities are defined here so the simulator can unlock them as the
    /// test progresses):
    ///   Racial: AW1, AW2, Utility(CD3Esc), Passive, Tier1, Tier2, Tier3(CD10)
    ///   Slot 1: AW1, AW2, Utility(CD3Esc), Passive, CD5, PassiveB, CD10
    /// </summary>
    /// <summary>
    /// The PC formulas of VoL §1 and §8, in one place. Rounding is down throughout (RULES_GAP R11).
    /// </summary>
    public static class PcFormula
    {
        /// <summary>Reflex / Metal / Moxie: 14 + (L−1) + floor(attribute ÷ 5).</summary>
        public static int Defence(int level, int attribute) => 14 + (level - 1) + attribute / 5;

        /// <summary>AD: 14 + (L−1) + min(floor(AGI ÷ 5), armour's Max-AGI cap) + armour bonus.</summary>
        public static int ActiveDefense(int level, int agi, ArmourDef armour)
            => 14 + (level - 1) + Mathf.Min(agi / 5, armour.maxAgiCap) + armour.adBonus;

        /// <summary>PC PD: 20 + 2×STA + 5×(L−1). Not on the Defence Formula.</summary>
        public static int PD(int level, int sta) => 20 + 2 * sta + 5 * (level - 1);

        /// <summary>Initiative bonus: floor(PER ÷ 3); AGI does not contribute.</summary>
        public static int Initiative(int per) => per / 3;

        /// <summary>Rally value = max PD ÷ 4.</summary>
        public static int RallyValue(int maxPD) => maxPD / 4;

        /// <summary>Rallies per Expedition = 5 + highest attribute ÷ 3.</summary>
        public static int Rallies(int highestAttribute) => 5 + highestAttribute / 3;

        /// <summary>Life Points (PCs only) = 3 + floor(STA ÷ 5) (VoL §8, RULED 2026-12-16).</summary>
        public static int LifePoints(int sta) => 3 + sta / 5;

        /// <summary>Attribute points at level L: 6 × 1 base + 6 species + 2 free + 2 per level after the first.</summary>
        public static int AttributePoints(int level) => 6 + 6 + 2 + 2 * (level - 1);

        /// <summary>No attribute may exceed level + 5 (Travis, 2026-12-08).</summary>
        public static int AttributeCap(int level) => level + 5;
    }

    public static class CharacterBuilder
    {
        /// <summary>The level the sim's party is built at.</summary>
        public const int PartyLevel = 11;
        // ── Helper shorthands ─────────────────────────────────────────────────

        static CombatAbility AW(string name, string atkStat, string def,
            int wdCount, string wd, string dmgStat, string dmgType,
            string bonus="", string condition="", string forced="",
            bool rally=false, string selfHeal="", string shieldStat="",
            int missFlat=0, string atkStat2="", string def2="",
            string dmgStat2="", string ongoingStat="", string ongoingType="")
        {
            return new CombatAbility
            {
                Name             = name,
                AttackStat       = atkStat,
                TargetDefense    = def,
                WeaponDieCount   = wdCount,
                WeaponDie        = wd,
                DamageStat       = dmgStat,
                DamageType       = dmgType,
                BonusDice        = bonus,
                ConditionApplied = condition,
                ForcedMovement   = forced,
                GrantsRally      = rally,
                SelfHealStat     = selfHeal,
                ShieldingStat    = shieldStat,
                MissDamage       = missFlat,
                AttackStat2      = atkStat2,
                TargetDefense2   = def2,
                DamageStat2      = dmgStat2,
                OngoingDamageStat= ongoingStat,
                OngoingDamageType= ongoingType,
                CooldownType     = "AtWill",
            };
        }

        static CombatAbility CD(string name, string cooldownType, string atkStat,
            string def, int wdCount, string wd, string dmgStat, string dmgType,
            string bonus="", string condition="", string forced="",
            bool rally=false, string selfHeal="", string shieldStat="",
            bool isSelf=false, int burst=0, string atkStat2="", string def2="",
            string dmgStat2="", string ongoingStat="", string ongoingType="",
            string regenStat="", int regenFlat=0, int vulnAmt=0,
            string vulnType="", int missFlat=0)
        {
            return new CombatAbility
            {
                Name              = name,
                CooldownType      = cooldownType,
                AttackStat        = atkStat,
                TargetDefense     = def,
                WeaponDieCount    = wdCount,
                WeaponDie         = wd,
                DamageStat        = dmgStat,
                DamageType        = dmgType,
                BonusDice         = bonus,
                ConditionApplied  = condition,
                ForcedMovement    = forced,
                GrantsRally       = rally,
                SelfHealStat      = selfHeal,
                ShieldingStat     = shieldStat,
                IsSelfUtility     = isSelf,
                BurstRadius       = burst,
                AttackStat2       = atkStat2,
                TargetDefense2    = def2,
                DamageStat2       = dmgStat2,
                OngoingDamageStat = ongoingStat,
                OngoingDamageType = ongoingType,
                RegenStat         = regenStat,
                RegenFlat         = regenFlat,
                VulnerabilityAmount = vulnAmt,
                VulnerabilityType   = vulnType,
                MissDamage        = missFlat,
            };
        }

        // ── Stat helpers ──────────────────────────────────────────────────────

        /// <summary>
        /// Attack kind and reach as the ability comments state them (Melee N, Close Burst/Blast N,
        /// Range N). Abilities not listed keep the old guess in CombatAbility.Reach.
        /// </summary>
        static void Kind(Combatant c, string ability, AttackKind kind, int reach)
        {
            var ab = c.AtWills.Concat(c.CooldownAbilities).FirstOrDefault(a => a.Name == ability)
                  ?? throw new System.ArgumentException($"{c.Name} has no ability '{ability}'");
            ab.Kind  = kind;
            ab.Range = reach;
        }

        static readonly string[] Stats = { "POW", "AGI", "STA", "INT", "CUN", "PER" };

        /// <summary>
        /// Load-time unit check (throws on failure; the headless sim then exits non-zero).
        /// 1. Vorn at level 1 against the §1 formulas worked by hand:
        ///    attributes 1 base + Lycopex (AGI +3, PER +2, CUN +1) + free AGI +1, PER +1
        ///      = POW 1, AGI 5, STA 1, INT 1, CUN 2, PER 4 (14 points)
        ///    AD     = 14 + 0 + floor(5/5) + Leather 3 + Combat Reflexes 1 = 19
        ///    Reflex = 14 + 0 + floor(5/5) + Combat Reflexes 1             = 16
        ///    Metal  = 14 + 0 + floor(1/5) = 14;  Moxie = 14 + floor(4/5) = 14
        ///    PD     = 20 + 2×1 + 0 = 22;  Rally value 22/4 = 5;  Rallies 5 + 5/3 = 6
        ///    Initiative +floor(4/3) = +1;  Speed Lycopex 6 + Leather 1 = 7
        /// 2. Every PC builds at every level 1–32 within the attribute rules (SetAttributes throws).
        /// </summary>
        public static void SelfCheck()
        {
            var v = BuildVorn(1);
            var got  = new[] { v.POW, v.AGI, v.STA, v.INT, v.CUN, v.PER, v.AD, v.Reflex, v.Metal, v.Moxie, v.MaxPD, v.RallyValue, v.Rallies, v.Initiative, v.Speed };
            var want = new[] { 1,     5,     1,     1,     2,     4,     19,   16,       14,      14,      22,      5,            6,         1,            7       };
            if (!got.SequenceEqual(want))
                throw new System.InvalidOperationException(
                    "CharacterBuilder.SelfCheck: Vorn L1 is [" + string.Join(", ", got) + "], formula gives [" + string.Join(", ", want) + "] " +
                    "(POW AGI STA INT CUN PER AD Reflex Metal Moxie PD RallyValue Rallies Init Speed)");
            for (int lv = 1; lv <= 32; lv++) { BuildVorn(lv); BuildGrukka(lv); BuildMosskin(lv); BuildSkarrix(lv); }
        }

        /// <summary>
        /// Attributes per VoL §1: 1 base each, plus the species bonuses (RaceDef), +2 free, +2 per level.
        /// Allocation (Travis, 2026-12-08 — PROVISIONAL until builds are designed): the free +2 goes +1/+1
        /// to the first two priority stats; each level's +2 goes to two different priority stats in
        /// rotation (no attribute gains more than 1 per level), never above level + 5.
        /// Priorities are the stat increases the old level-11 builds listed.
        /// </summary>
        static void SetAttributes(Combatant c, int level, string race, params string[] priorities)
        {
            var rd = DefDatabase<RaceDef>.GetNamedSilent(race)
                  ?? throw new System.InvalidOperationException($"{c.Name}: no RaceDef '{race}'");
            var a = Stats.ToDictionary(s => s, rd.GetBaseStat);
            int cap = PcFormula.AttributeCap(level);
            a[priorities[0]]++; a[priorities[1]]++;                       // free +2
            int k = 0;
            for (int lv = 2; lv <= level; lv++)
            {
                var taken = new HashSet<string>();
                for (int pick = 0; pick < 2; pick++)
                {
                    string s = null;
                    for (int tries = 0; tries < priorities.Length && s == null; tries++, k++)
                    {
                        var cand = priorities[k % priorities.Length];
                        if (!taken.Contains(cand) && a[cand] < PcFormula.AttributeCap(lv)) s = cand;
                    }
                    s ??= Stats.First(x => !taken.Contains(x) && a[x] < PcFormula.AttributeCap(lv)); // all priorities capped
                    a[s]++; taken.Add(s);
                }
            }
            int total = a.Values.Sum();
            if (total != PcFormula.AttributePoints(level) || a.Values.Any(v => v > cap))
                throw new System.InvalidOperationException($"{c.Name}: attributes total {total}, expected {PcFormula.AttributePoints(level)}, cap {cap}");
            c.POW = a["POW"]; c.AGI = a["AGI"]; c.STA = a["STA"]; c.INT = a["INT"]; c.CUN = a["CUN"]; c.PER = a["PER"];
        }

        /// <summary>
        /// Defences, PD, initiative, Rallies and Speed from the §1/§8 formulas. Passive bonuses (Combat
        /// Reflexes) are added by the caller afterwards.
        /// </summary>
        static void Derive(Combatant c, int level, string race, string armour)
        {
            var ar = DefDatabase<ArmourDef>.GetNamedSilent(armour)
                  ?? throw new System.InvalidOperationException($"{c.Name}: no ArmourDef '{armour}'");
            var rd = DefDatabase<RaceDef>.GetNamedSilent(race)
                  ?? throw new System.InvalidOperationException($"{c.Name}: no RaceDef '{race}'");
            c.Speed      = rd.baseSpeed + ar.speedModifier;
            c.AD         = PcFormula.ActiveDefense(level, c.AGI, ar);
            c.Reflex     = PcFormula.Defence(level, Mathf.Max(c.AGI, c.INT));
            c.Metal      = PcFormula.Defence(level, Mathf.Max(c.POW, c.STA));
            c.Moxie      = PcFormula.Defence(level, Mathf.Max(c.CUN, c.PER));
            c.MaxPD      = c.CurrentPD = PcFormula.PD(level, c.STA);
            c.Initiative = PcFormula.Initiative(c.PER);
            int highest  = new[] { c.POW, c.AGI, c.STA, c.INT, c.CUN, c.PER }.Max();
            c.RallyValue = PcFormula.RallyValue(c.MaxPD);
            c.Rallies    = PcFormula.Rallies(highest);
            c.LifePoints = PcFormula.LifePoints(c.STA);
        }

        static int S(Combatant c, string stat) => stat switch
        {
            "POW" => c.POW, "AGI" => c.AGI, "STA" => c.STA,
            "INT" => c.INT, "CUN" => c.CUN, "PER" => c.PER, _ => 0
        };

        // ═════════════════════════════════════════════════════════════════════
        // VORN — Lycopex / Two-Handed, Leather Armour. Priorities AGI, PER, POW.
        // ═════════════════════════════════════════════════════════════════════

        public static Combatant BuildVorn(int level = PartyLevel)
        {
            var c = new Combatant
            {
                Name = "Vorn  (Lycopex/2H)",
                IsPlayerCharacter = true,
            };
            SetAttributes(c, level, "Lycopex", "AGI", "PER", "POW");
            Derive(c, level, "Lycopex", "LeatherArmour");
            c.AD++; c.Reflex++;   // Combat Reflexes passive: +1 AD, +1 Reflex

            // ── RACIAL: Lycopex ───────────────────────────────────────────────
            // AW1: Bite — PER vs AD, 1d10+AGI Piercing
            c.AtWills.Add(AW("Bite (Racial)", "PER", "AD", 1, "d10", "AGI", "Piercing"));

            // AW2: Snap — PER vs AD, 1d6+AGI; if CS → Prone
            c.AtWills.Add(AW("Snap (Racial)", "PER", "AD", 1, "d6", "AGI", "Slashing",
                condition: "Prone")); // requires CS to trigger in code

            // Utility: Stalk (CD3Esc) — Move 3 spaces; gain Concealment
            c.AtWills.Add(CD("Stalk (Racial)", "CD3Esc", "", "", 0, "", "", "",
                isSelf: true, condition: "Concealed"));

            // Tier 1: Prey (CD3) — Opp/Std; engage mechanic
            c.CooldownAbilities.Add(CD("Prey (Racial)", "CD3", "PER", "Metal", 1, "d4", "AGI",
                "Piercing", forced: "Slide1"));

            // Tier 2: Vicious Howl (CD5) — Close Blast 3 PER vs Metal; Prone
            c.CooldownAbilities.Add(CD("Vicious Howl (Racial)", "CD5", "PER", "Metal", 1, "d6",
                "", "Sonic", bonus: "1d6", condition: "Prone", burst: 3));

            // Tier 3: Bloodthirsty Pack (CD10) — 1-2 allies shift+attack
            c.CooldownAbilities.Add(CD("Bloodthirsty Pack (Racial)", "CD10", "", "", 0, "", "",
                "", isSelf: true));

            // ── SLOT 1: Two-Handed ────────────────────────────────────────────
            // AW1: Cleaving Strike — POW vs AD, 1[W]+POW+1d6; 1 or 2 adjacent
            c.AtWills.Add(AW("Cleaving Strike", "POW", "AD", 1, "d12", "POW",
                "Slashing", bonus: "1d6"));

            // AW2: Devastation — POW vs AD, 1[W]+POW+1d8; push 1
            c.AtWills.Add(AW("Devastation", "POW", "AD", 1, "d12", "POW",
                "Slashing", bonus: "1d8", forced: "Push1"));

            // Utility: Unstoppable (CD3Esc) — gain 2d6+STA Shielding; stand from Prone free
            c.CooldownAbilities.Add(CD("Unstoppable", "CD3Esc", "", "", 0, "", "", "",
                isSelf: true, shieldStat: "STA"));

            // CD5: Unstoppable Attacks — 2[W]+POW; Regen STA while on CD
            c.CooldownAbilities.Add(CD("Unstoppable Attacks", "CD5", "POW", "AD", 2, "d12",
                "POW", "Slashing", regenStat: "STA"));

            // CD10: Expertise — 3[W]+POW; target Prone; push +2 on CD
            c.CooldownAbilities.Add(CD("Expertise", "CD10", "POW", "AD", 3, "d12", "POW",
                "Slashing", condition: "Prone", forced: "Push2"));

            // Stated reach (RULES_GAP G10.1): PER attacks are melee, not range 10
            Kind(c, "Bite (Racial)",         AttackKind.Melee, 1);
            Kind(c, "Snap (Racial)",         AttackKind.Melee, 1);
            Kind(c, "Prey (Racial)",         AttackKind.Melee, 1);
            Kind(c, "Vicious Howl (Racial)", AttackKind.Close, 3);

            return c;
        }

        // ═════════════════════════════════════════════════════════════════════
        // GRUKKA — Actolia / Crushing, Scale Armour. Priorities POW, STA.
        // ═════════════════════════════════════════════════════════════════════

        public static Combatant BuildGrukka(int level = PartyLevel)
        {
            var c = new Combatant
            {
                Name = "Grukka (Actolia/Crush)",
                IsPlayerCharacter = true,
            };
            SetAttributes(c, level, "Actolia", "POW", "STA");
            // Scale's +1 is to Metal *saves* (ArmourDef.metalSaveBonus), not the Metal defense the old code raised
            Derive(c, level, "Actolia", "ScaleArmour");

            // ── RACIAL: Actolia ───────────────────────────────────────────────
            // AW1: Punch — STA vs AD, 1[W]+1d6+POW+lvl; +2 to hit same target
            c.AtWills.Add(AW("Punch (Racial)", "STA", "AD", 1, "d6", "POW",
                "Crushing", bonus: "1d6"));

            // AW2: Claw — STA vs AD, 1d8+POW; free second Claw on hit
            c.AtWills.Add(AW("Claw (Racial)", "STA", "AD", 1, "d8", "POW",
                "Slashing"));

            // Utility: Chest Thump (CD3Esc) — Close Burst 2 STA vs Moxie; no damage; Feared (VOL_RULES §12)
            c.CooldownAbilities.Add(CD("Chest Thump (Racial)", "CD3Esc", "STA", "Moxie",
                0, "", "", "", burst: 2, condition: "Feared"));

            // Tier 1: Frenzy (CD3) — Close Burst 1 STA vs AD, 2d8+POW all enemies
            c.CooldownAbilities.Add(CD("Frenzy (Racial)", "CD3", "STA", "AD", 2, "d8",
                "POW", "Crushing", burst: 1));

            // Tier 2: Aggression (CD3) — Close Burst 3 STA vs Moxie; no damage; push 1; Weakened (VOL_RULES §12)
            c.CooldownAbilities.Add(CD("Aggression (Racial)", "CD3", "STA", "Moxie",
                0, "", "", "", burst: 3, forced: "Push1", condition: "Weakened"));

            // Tier 3: Crush (CD10) — 2 free Claw attacks; if both hit +4d10+STA
            c.CooldownAbilities.Add(CD("Crush (Racial)", "CD10", "STA", "AD", 1, "d8",
                "POW", "Slashing", bonus: "4d10"));

            // ── SLOT 1: Crushing ──────────────────────────────────────────────
            // Base passive: on miss still deal POW dmg
            // Passive 2: +5% crit with Crushing

            // AW1: Unavoidable Blow — POW vs AD, 1[W]+POW; miss: POW dmg
            c.AtWills.Add(AW("Unavoidable Blow", "POW", "AD", 1, "d6", "POW",
                "Crushing", missFlat: 0)); // miss dmg handled via MissDamage = POW at resolve time

            // AW2: Crushing Strike — POW vs AD, 1[W]+POW+STA
            c.AtWills.Add(AW("Crushing Strike", "POW", "AD", 1, "d6", "POW",
                "Crushing", dmgStat2: "STA"));

            // Utility: Staggering Smash (CD3Esc) — 2[W]+POW; Prone
            c.CooldownAbilities.Add(CD("Staggering Smash", "CD3Esc", "POW", "AD", 2, "d6",
                "POW", "Crushing", condition: "Prone"));

            // CD3: Hammer Slam — Burst 3; 1[W]+POW to all
            c.CooldownAbilities.Add(CD("Hammer Slam", "CD3", "POW", "AD", 1, "d6",
                "POW", "Crushing", burst: 3));

            // CD10: Avalanche — 1[W]+POW; Slowed; 5-turn Regen+AD+saves aura
            c.CooldownAbilities.Add(CD("Avalanche", "CD10", "POW", "AD", 1, "d6",
                "POW", "Crushing", condition: "Slowed",
                regenStat: "STA", regenFlat: 0));

            // Stated reach (RULES_GAP G10.1)
            Kind(c, "Chest Thump (Racial)",  AttackKind.Close, 2);
            Kind(c, "Frenzy (Racial)",       AttackKind.Close, 1);
            Kind(c, "Aggression (Racial)",   AttackKind.Close, 3);
            Kind(c, "Hammer Slam",           AttackKind.Close, 3);

            return c;
        }

        // ═════════════════════════════════════════════════════════════════════
        // MOSSKIN — Verdanthos / Healing, Gambeson. Priorities INT, STA, CUN.
        // ═════════════════════════════════════════════════════════════════════

        public static Combatant BuildMosskin(int level = PartyLevel)
        {
            var c = new Combatant
            {
                Name = "Mosskin (Verdanthos/Heal)",
                IsPlayerCharacter = true,
            };
            SetAttributes(c, level, "Verdanthos", "INT", "STA", "CUN");
            Derive(c, level, "Verdanthos", "Gambeson");   // Speed 5 + 2 = 7 (was 8, RULES_GAP G1.7)

            // Racial resistances
            c.Resistances["Slashing"] = 5;
            c.Resistances["Crushing"] = 5;
            c.Resistances["Piercing"] = 5;
            c.Resistances["Mind"]     = 5;

            // ── RACIAL: Verdanthos ────────────────────────────────────────────
            // AW1: Grasping Roots — INT vs Reflex, 1d6+STA; Immobilized; Melee 3; 1-2 targets
            c.AtWills.Add(AW("Grasping Roots (Racial)", "INT", "Reflex", 1, "d6",
                "STA", "Piercing", condition: "Immobilized"));

            // AW2: Thorn — INT vs AD, 1d6+STA; ongoing STA Poison
            c.AtWills.Add(AW("Thorn (Racial)", "INT", "AD", 1, "d6", "STA",
                "Piercing", ongoingStat: "STA", ongoingType: "Poison"));

            // Utility: Healing Spores (CD3Esc) — Burst 5; self or ally Rallies
            c.CooldownAbilities.Add(CD("Healing Spores (Racial)", "CD3Esc", "", "", 0, "",
                "", "", isSelf: true, rally: true, burst: 5));

            // Tier 1: Spore Cloud (CD5) — Close Burst 10 INT vs Moxie; 1d6+STA Mind; Dazed
            c.CooldownAbilities.Add(CD("Spore Cloud (Racial)", "CD5", "INT", "Moxie", 1,
                "d6", "STA", "Mind", burst: 10, condition: "Dazed"));

            // Tier 2: Entangle (CD3) — Melee 3 INT vs Metal; 2d6+STA; Slowed
            c.CooldownAbilities.Add(CD("Entangle (Racial)", "CD3", "INT", "Metal", 2, "d6",
                "STA", "Piercing", condition: "Slowed"));

            // Tier 3: Fragrance (CD10) — Close Blast 5 INT vs Moxie; Stunned cascade
            c.CooldownAbilities.Add(CD("Fragrance (Racial)", "CD10", "INT", "Moxie", 0, "",
                "INT", "Mind", burst: 5, condition: "Stunned"));

            // ── SLOT 1: Healing ───────────────────────────────────────────────
            // AW1: Measured Blow — CUN vs AD, 1[W]+CUN; self heals CUN PD
            c.AtWills.Add(AW("Measured Blow", "CUN", "AD", 1, "d6", "CUN",
                "Slashing", selfHeal: "CUN"));

            // AW2: Physician's Strike — CUN vs AD, 1[W]+CUN; ongoing CUN dmg
            c.AtWills.Add(AW("Physician's Strike", "CUN", "AD", 1, "d6", "CUN",
                "Slashing", ongoingStat: "CUN", ongoingType: "Slashing"));

            // Utility: Get Up and Fight (CD3Esc) — self/adj 1 Rally
            c.CooldownAbilities.Add(CD("Get Up and Fight", "CD3Esc", "", "", 0, "", "", "",
                isSelf: true, rally: true));

            // CD3 Tier1: Battlefield Medicine — reset Rally cooldown on self/adj
            c.CooldownAbilities.Add(CD("Battlefield Medicine", "CD3", "", "", 0, "", "", "",
                isSelf: true, rally: true));

            // CD3 Tier2: Surgical Slice — CUN vs AD, 1[W]+CUN; Weakened
            c.CooldownAbilities.Add(CD("Surgical Slice", "CD3", "CUN", "AD", 1, "d6",
                "CUN", "Slashing", condition: "Weakened"));

            // CD10 Tier3: Triage — self/adj restore PD = Rally Value (no Rally used)
            c.CooldownAbilities.Add(CD("Triage", "CD10", "", "", 0, "", "", "",
                isSelf: true, rally: false)); // special: heals rally value without consuming rally

            // Stated reach (RULES_GAP G10.1). Thorn states none: it keeps the old guess (range 10).
            Kind(c, "Grasping Roots (Racial)", AttackKind.Melee, 3);
            Kind(c, "Entangle (Racial)",       AttackKind.Melee, 3);
            Kind(c, "Spore Cloud (Racial)",    AttackKind.Close, 10);
            Kind(c, "Fragrance (Racial)",      AttackKind.Close, 5);

            return c;
        }

        // ═════════════════════════════════════════════════════════════════════
        // SKARRIX — Extyn / Void, Cloth Robes. Priorities INT, CUN.
        // ═════════════════════════════════════════════════════════════════════

        public static Combatant BuildSkarrix(int level = PartyLevel)
        {
            var c = new Combatant
            {
                Name = "Skarrix (Extyn/Void)",
                IsPlayerCharacter = true,
            };
            SetAttributes(c, level, "Extyn", "INT", "CUN");
            Derive(c, level, "Extyn", "ClothRobes");

            c.Resistances["Mind"] = 5; // Extyn racial passive

            // ── RACIAL: Extyn ─────────────────────────────────────────────────
            // AW1: Bite — CUN vs AD, 1d8+INT Slashing
            c.AtWills.Add(AW("Bite (Racial)", "CUN", "AD", 1, "d8", "INT",
                "Slashing"));

            // AW2: Sting — CUN vs AD, 1d4+INT Piercing; ongoing INT Acid
            c.AtWills.Add(AW("Sting (Racial)", "CUN", "AD", 1, "d4", "INT",
                "Piercing", ongoingStat: "INT", ongoingType: "Acid"));

            // Utility: Memory of the Extyn (CD3Esc) — free reaction: re-roll miss/failed save
            c.CooldownAbilities.Add(CD("Memory of the Extyn (Racial)", "CD3Esc", "", "", 0,
                "", "", "", isSelf: true));

            // Tier 1: Exothermic Reaction (CD5) — Blast 3 CUN vs Reflex; 1d8+INT Fire
            c.CooldownAbilities.Add(CD("Exothermic Reaction (Racial)", "CD5", "CUN", "Reflex",
                1, "d8", "INT", "Fire", burst: 3));

            // Tier 2: Incessant Buzzing (CD3) — Close Blast 2 CUN vs Moxie; 1d10+INT Sonic; Dazed
            c.CooldownAbilities.Add(CD("Incessant Buzzing (Racial)", "CD3", "CUN", "Moxie",
                1, "d10", "INT", "Sonic", burst: 2, condition: "Dazed"));

            // Tier 3: Secreted Resin (CD10) — Line 10 CUN vs Reflex; 2d10+INT Crushing; Immobilized
            c.CooldownAbilities.Add(CD("Secreted Resin (Racial)", "CD10", "CUN", "Reflex",
                2, "d10", "INT", "Crushing", condition: "Immobilized"));

            // ── SLOT 1: Void ──────────────────────────────────────────────────
            // Passive: Void Step (+2 AD when moving 3+ spaces — handled in movement code)
            // Passive 2 (Alternate Dimensional): Vulnerability 5 Void on any target hit — live
            // (VOL_RULES §12, RULED 2026-12-12); highest-wins, save ends (duration unstated)
            c.VulnerableOnHit = 5; c.VulnerableOnHitType = "Void";
            // Passive 3 (Wormhole): all attack ranges +10 — already ranged so effective

            // AW1: Voidblast — INT vs Reflex, 1d10+STA Void (range 10)
            c.AtWills.Add(AW("Voidblast", "INT", "Reflex", 1, "d10", "STA",
                "Void"));

            // AW2: Darkness of the Void — INT vs Reflex, 1d8+STA Void;
            //      target takes +1+INT penalty to Moxie saves
            c.AtWills.Add(AW("Darkness of the Void", "INT", "Reflex", 1, "d8",
                "STA", "Void", condition: "MoxiePenalty"));

            // Utility: Fold Space (CD3Esc) — teleport 5 spaces; +2 AD
            c.CooldownAbilities.Add(CD("Fold Space", "CD3Esc", "", "", 0, "", "", "",
                isSelf: true));

            // CD5: Entropic Leach — INT vs Reflex, range 20; Rally + gain 1d6+INT PD;
            //      target loses equal PD
            c.CooldownAbilities.Add(CD("Entropic Leach", "CD5", "INT", "Reflex", 1, "d6",
                "INT", "Void", rally: true, selfHeal: "INT"));

            // CD10: Black Hole — Burst 5 concentration; 5d6+INT Void to centre;
            //       all in burst Slowed; pulled 2 toward centre each turn
            c.CooldownAbilities.Add(CD("Black Hole", "CD10", "INT", "Reflex", 5, "d6",
                "INT", "Void", burst: 5, condition: "Slowed", forced: "Pull2"));

            // Stated reach (RULES_GAP G10.1). Darkness of the Void and Black Hole state no range:
            // assumed ranged 10 like Voidblast.
            Kind(c, "Voidblast",                    AttackKind.Ranged, 10);
            Kind(c, "Darkness of the Void",         AttackKind.Ranged, 10);
            Kind(c, "Entropic Leach",               AttackKind.Ranged, 20);
            Kind(c, "Black Hole",                   AttackKind.Ranged, 10);
            Kind(c, "Secreted Resin (Racial)",      AttackKind.Ranged, 10);
            Kind(c, "Exothermic Reaction (Racial)", AttackKind.Close, 3);
            Kind(c, "Incessant Buzzing (Racial)",   AttackKind.Close, 2);

            return c;
        }
    }
}
