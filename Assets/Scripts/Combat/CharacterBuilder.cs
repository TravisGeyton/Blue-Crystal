using System.Collections.Generic;
using System.Linq;
using BlueCrystal.Database;
using BlueCrystal.Defs;
using UnityEngine;

namespace BlueCrystal.Combat
{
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

    /// <summary>
    /// Builds the test PCs from their defs (pass 7): a PcDef (PcDefs/*.xml) names the race, level,
    /// attribute priorities, armour, weapon and the AbilityDefs by tree; the numbers come from
    /// PcFormula and the allocation rule below. No stat or ability values live in this file.
    /// </summary>
    public static class CharacterBuilder
    {
        static readonly string[] Stats = { "POW", "AGI", "STA", "INT", "CUN", "PER" };

        /// <summary>The PC at its def's level (the sim's party), by PcDef defName.</summary>
        public static Combatant Build(string pcDefName) => Build(Pc(pcDefName));

        public static Combatant Build(PcDef def) => Build(def, def.level);

        /// <summary>
        /// Attributes (R25 allocation), then the §1/§8 derived numbers, then the abilities in the def's
        /// order: a passive applies its bonuses, an AtWill goes to AtWills, a Cooldown to CooldownAbilities.
        /// </summary>
        public static Combatant Build(PcDef def, int level)
        {
            var c = new Combatant { Name = def.label, IsPlayerCharacter = true, HealsAllies = def.healsAllies };
            SetAttributes(c, level, def.race, def.attributePriorities.ToArray());
            Derive(c, level, def.race, def.armour);
            if (def.weapon != "")
                c.Weapon = DefDatabase<WeaponDef>.GetNamedSilent(def.weapon)
                        ?? throw new System.InvalidOperationException($"{def.defName}: no WeaponDef '{def.weapon}'");

            var used = new HashSet<(string, int)>();
            foreach (var (tree, name) in def.abilities)
            {
                var a = DefDatabase<AbilityDef>.GetNamedSilent(name)
                     ?? throw new System.InvalidOperationException($"{def.defName}: no AbilityDef '{name}'");
                if (a.tree != tree)
                    throw new System.InvalidOperationException($"{def.defName}: '{name}' is in the {a.tree} tree, listed under {tree}");
                if (!used.Add((tree, a.treeLevel)))
                    throw new System.InvalidOperationException($"{def.defName}: {tree} treeLevel {a.treeLevel} is taken twice");
                if (a.IsWeaponAttack && c.Weapon == null)
                    throw new System.InvalidOperationException($"{def.defName}: '{name}' is a Weapon ability and no <weapon> is equipped");
                if (a.IsPassive)
                {
                    c.AD += a.adBonus; c.Reflex += a.reflexBonus;
                    foreach (var r in a.resistances) c.Resistances[r.Key] = r.Value;
                    if (a.vulnerableOnHit > 0)
                    {
                        c.VulnerableOnHit = a.vulnerableOnHit; c.VulnerableOnHitType = a.vulnerableOnHitType;
                        c.VulnerableOnMissToo = a.vulnerableOnMissToo; c.VulnerableEnds = a.vulnerableEnds;
                    }
                    c.RangeBonus += a.rangeBonus;
                    if (a.moveDefenseBonus > 0) { c.MoveDefenseBonus = a.moveDefenseBonus; c.MoveDefenseSpaces = a.moveDefenseSpaces; }
                    if (a.chargeBonusDice != "" || a.chargeCondition != "") { c.ChargeBonusDice = a.chargeBonusDice; c.ChargeCondition = a.chargeCondition; }
                    if (a.pdBonus != 0)
                    {
                        c.MaxPD += a.pdBonus; c.CurrentPD = c.MaxPD;
                        c.RallyValue = PcFormula.RallyValue(c.MaxPD);   // Rally value = max PD ÷ 4 (VoL §8)
                    }
                    if (a.saveBonus != 0) c.SaveBonuses.Add((a.saveBonus, a.saveBonusAgainst));
                    if (a.weaponDamageType != "") c.WeaponPassives.Add((a.weaponDamageType, a.weaponMissDamageStat, a.weaponCritBonus));
                }
                else if (a.kind == "AtWill") c.AtWills.Add(FromDef(a));
                else                         c.CooldownAbilities.Add(FromDef(a));
            }
            return c;
        }

        static PcDef Pc(string defName) => DefDatabase<PcDef>.GetNamedSilent(defName)
            ?? throw new System.InvalidOperationException($"no PcDef '{defName}'");

        /// <summary>
        /// A CombatAbility from its AbilityDef, field for field. Description stays null: CombatAbility.Reach
        /// guesses a reach from it, and the design text would change that guess.
        /// </summary>
        public static CombatAbility FromDef(AbilityDef d) => new CombatAbility
        {
            ConditionNeedsCS = d.conditionNeedsCS, OngoingWeaponType = d.ongoingWeaponType,
            SelfGainDice = d.selfGainDice, SelfGainStat = d.selfGainStat, DamageEqualsGain = d.damageEqualsGain,
            BuffTurns = d.buffTurns, BuffAdBonus = d.buffAdBonus, BuffSaveBonus = d.buffSaveBonus, BuffRegenStat = d.buffRegenStat,
            BuffAdjacentStartDamage = d.buffAdjacentStartDamage, BuffAdjacentStartCondition = d.buffAdjacentStartCondition, RerollOn = d.rerollOn.Count > 0 ? d.rerollOn : null, RerollBonusDice = d.rerollBonusDice, ConditionCascade = d.conditionCascade.Count > 0 ? d.conditionCascade : null, SelfMove = d.selfMove, AlliesAttack = d.alliesAttack, AllyShift = d.allyShift, AllyAttackVs = d.allyAttackVs,
            HitBonusVsTarget = d.hitBonusVsTarget, OnHitRepeat = d.onHitRepeat, FlatDamageBonus = d.damageFlat,
            AttacksWith = d.attacksWith == "" ? null : FromDef(DefDatabase<AbilityDef>.GetNamedSilent(d.attacksWith)
                          ?? throw new System.InvalidOperationException($"AbilityDef '{d.defName}': no AbilityDef '{d.attacksWith}' (attacksWith)")),
            AttackCount = d.attackCount, BonusIfAllHitDice = d.bonusIfAllHitDice, BonusIfAllHitStat = d.bonusIfAllHitStat,
            Name = d.label, CooldownType = d.cooldown, UsesWeapon = d.IsWeaponAttack,
            AttackStat = d.attackStat, AttackStat2 = d.attackStat2, TargetDefense = d.targetDefense, TargetDefense2 = d.targetDefense2,
            WeaponDieCount = d.weaponDice, WeaponDie = d.weaponDie, DamageStat = d.damageStat, DamageStat2 = d.damageStat2,
            DamageType = d.damageType, BonusDice = d.bonusDice, MissDamage = d.missDamage, MissDamageStat = d.missDamageStat,
            HealsRallyValue = d.healRallyValue, Engages = d.engages, OpportunityWhenEngagedMoves = d.opportunityWhenEngagedMoves,
            OngoingDamageStat = d.ongoingStat, OngoingDamageType = d.ongoingType,
            ConditionApplied = d.condition, ForcedMovement = d.forcedMovement, GrantsRally = d.grantsRally,
            SelfHealStat = d.selfHealStat, ShieldingStat = d.shieldingStat, IsSelfUtility = d.selfUtility, BurstRadius = d.burst,
            BlastSize = d.blast, LineLength = d.line, MaxTargets = d.targets, BonusPerEnemyWithin = d.bonusPerEnemyWithin,
            RegenStat = d.regenStat, RegenFlat = d.regenFlat, VulnerabilityAmount = d.vulnerability, VulnerabilityType = d.vulnerabilityType,
            Kind  = d.attackKind == "" ? AttackKind.Unspecified : (AttackKind)System.Enum.Parse(typeof(AttackKind), d.attackKind),
            Range = d.range, Action = d.action, PushOnHitWhileOnCooldown = d.pushOnHitWhileOnCooldown, HitsAllies = d.hitsAllies, AllyTarget = d.allyTarget, ResetsDefiance = d.resetsDefiance,
            ConditionEndsDef = d.conditionEnds, ConditionValueStat = d.conditionValueStat, ConditionValueDivisor = d.conditionValueDivisor,
            SelfCondition = d.selfCondition, SelfConditionValue = d.selfConditionValue, SelfConditionEnds = d.selfConditionEnds,
            Teleport = d.teleport, AreaBurst = d.areaBurst, DamageCentreOnly = d.damageCentreOnly, Zone = d.zone,
            ZonePull = d.zonePull, ZoneCondition = d.zoneCondition,
        };

        /// <summary>The numbers a PcDef's &lt;selfCheck&gt; lists, in PcDef.CheckFields order.</summary>
        static int[] CheckNumbers(Combatant c) => new[]
            { c.POW, c.AGI, c.STA, c.INT, c.CUN, c.PER, c.AD, c.Reflex, c.Metal, c.Moxie, c.MaxPD, c.RallyValue, c.Rallies, c.Initiative, c.Speed, c.LifePoints };

        /// <summary>
        /// Load-time unit check (throws on failure; the headless sim then exits non-zero).
        /// 1. Every PcDef's &lt;selfCheck&gt; levels — L1 and the def's own level at least (the party's L11):
        ///    the built PC's numbers equal the listed ones. The listed numbers were worked out from the
        ///    defs by a separate script, so this compares two implementations of §1/§8 and R25.
        ///    Vorn L1 worked by hand against the §1 formulas:
        ///    attributes 1 base + Lycopex (AGI +3, PER +2, CUN +1) + free AGI +1, PER +1
        ///      = POW 1, AGI 5, STA 1, INT 1, CUN 2, PER 4 (14 points)
        ///    AD     = 14 + 0 + floor(5/5) + Leather 3 + Combat Reflexes 1 = 19
        ///    Reflex = 14 + 0 + floor(5/5) + Combat Reflexes 1             = 16
        ///    Metal  = 14 + 0 + floor(1/5) = 14;  Moxie = 14 + floor(4/5) = 14
        ///    PD     = 20 + 2×1 + 0 = 22;  Rally value 22/4 = 5;  Rallies 5 + 5/3 = 6
        ///    Initiative +floor(4/3) = +1;  Speed Lycopex 6 + Leather 1 = 7;  Life Points 3 + 1/5 = 3
        /// 2. Every PC builds at every level 1–32 within the attribute rules (SetAttributes throws).
        /// </summary>
        public static void SelfCheck()
        {
            foreach (var def in DefDatabase<PcDef>.AllDefs)
            {
                if (!def.selfCheck.ContainsKey(1) || !def.selfCheck.ContainsKey(def.level))
                    throw new System.InvalidOperationException(
                        $"CharacterBuilder.SelfCheck: {def.defName} needs <selfCheck> numbers for L1 and for its level, L{def.level}");
                foreach (var kv in def.selfCheck)
                {
                    var got = CheckNumbers(Build(def, kv.Key));
                    if (!got.SequenceEqual(kv.Value))
                        throw new System.InvalidOperationException(
                            $"CharacterBuilder.SelfCheck: {def.defName} L{kv.Key} is [{string.Join(", ", got)}], the def lists [{string.Join(", ", kv.Value)}] " +
                            $"({string.Join(" ", PcDef.CheckFields)})");
                }
                for (int lv = 1; lv <= 32; lv++) Build(def, lv);
            }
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
        /// Reflexes) are applied afterwards, by the passive AbilityDefs in Build.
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
    }
}
