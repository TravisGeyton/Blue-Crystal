using System.Collections.Generic;
using System.Linq;
using BlueCrystal.Defs;
using UnityEngine;

namespace BlueCrystal.Combat
{
    public class Combatant
    {
        public string Name;
        public bool   IsPlayerCharacter;
        public bool   IsMinion;
        public bool   IsPrime;
        /// <summary>Monsters: Level and Tier (Minion / Standard / Elite / Prime) drive MonsterMath (VoL §2). 0 for PCs.</summary>
        public int    Level;
        public string Tier = "Standard";
        /// <summary>Monster role (VoL §2): Brute, Soldier, Skirmisher, Controller, Lurker, Artillery. Null for PCs.</summary>
        public string Role;

        public int POW, AGI, STA, INT, CUN, PER;
        public int AD, Reflex, Moxie, Metal;
        public int MaxPD, CurrentPD, Rallies, RallyValue, Shielding;
        /// <summary>PCs only: 3 + floor(STA ÷ 5) (VoL §8, RULED 2026-12-16). Monsters have none — at 0 PD they die.</summary>
        public int LifePoints;
        /// <summary>Set when the creature dies: a monster at 0 PD, a PC at 0 Life Points or on a Killing Blow.</summary>
        public bool Dead;
        public int Speed;
        /// <summary>PCs: heals a wounded ally before attacking (PcDef &lt;healsAllies&gt;, a sim tactic).</summary>
        public bool HealsAllies;
        /// <summary>Monsters: the EnemyDef's AI behaviour key (AIBehaviourRegistry); null = Aggressive.</summary>
        public string AIBehaviour;
        /// <summary>PCs: the equipped weapon. A [W] ability (CombatAbility.UsesWeapon) takes its die and damage type from it.</summary>
        public WeaponDef Weapon;

        public List<CombatAbility>      AtWills     = new List<CombatAbility>();
        /// <summary>Triggered abilities (VoL §5): Interrupts, Reactions and free-action triggers.</summary>
        public List<CombatAbility>      Triggered   = new List<CombatAbility>();
        /// <summary>Heroic Opportunities left (VoL §9): PCs 1 per Expedition; Elite 1, Prime 2 per encounter.</summary>
        public int HeroicOpportunities;
        /// <summary>The round this creature last took an Immediate Action (one per round, VoL §5).</summary>
        public int ImmediateUsedRound = -1;
        /// <summary>Abilities with a flat cooldown (CD N) — players and monsters alike; nobody rolls recharge.</summary>
        public List<CombatAbility>      CooldownAbilities = new List<CombatAbility>();
        /// <summary>Resist N per damage type; key "all" = every type (VoL §4).</summary>
        public Dictionary<string, int>  Resistances = new Dictionary<string, int>();
        /// <summary>Innate Vulnerable N per damage type; key "all" is a floor (VoL §4). Applied Vulnerable is a condition, "Vulnerable &lt;type&gt;".</summary>
        public Dictionary<string, int>  Vulnerabilities = new Dictionary<string, int>();
        public List<ActiveCondition>    Conditions  = new List<ActiveCondition>();
        /// <summary>Passive: every target this creature hits gains Vulnerable N [type] (save ends; highest wins). Skarrix: 5 Void.</summary>
        public int    VulnerableOnHit;
        public string VulnerableOnHitType;
        /// <summary>"With a [type] weapon" passives (AbilityDef weaponDamageType): miss damage stat and crit bonus %.</summary>
        public List<(string WeaponType, string MissStat, int CritBonus)> WeaponPassives = new List<(string, string, int)>();

        /// <summary>The "with a [type] weapon" passives that apply to an attack with `ab` (a [W] attack whose weapon deals that type).</summary>
        public IEnumerable<(string WeaponType, string MissStat, int CritBonus)> WeaponPassivesFor(CombatAbility ab)
            => ab.UsesWeapon && Weapon != null ? WeaponPassives.Where(p => p.WeaponType == Weapon.damageType)
                                               : Enumerable.Empty<(string, string, int)>();

        /// <summary>Passive: a Charge that hits adds ChargeBonusDice damage and ChargeCondition (Predator's Charge). The PC AI charges only with one.</summary>
        public string ChargeBonusDice, ChargeCondition;

        /// <summary>Passive: +MoveDefenseBonus AD until the start of its next turn after moving MoveDefenseSpaces+ in a turn (Void Step).</summary>
        public int MoveDefenseBonus, MoveDefenseSpaces;
        /// <summary>Timed buffs in effect (Avalanche): the ability and the user's turns left.</summary>
        public List<(CombatAbility Ability, int TurnsLeft)> Buffs = new List<(CombatAbility, int)>();

        /// <summary>Passive: +N range to every melee and ranged attack (Wormhole).</summary>
        public int RangeBonus;
        /// <summary>Passive Vulnerable on attack: on a miss too ("whenever you attack"), and how it ends (AbilityDef Ends).</summary>
        public bool   VulnerableOnMissToo;
        public string VulnerableEnds = "SaveEnds";

        /// <summary>Passive save bonuses: +Bonus to saves against a condition named in Against (Healing passive).</summary>
        public List<(int Bonus, List<string> Against)> SaveBonuses = new List<(int, List<string>)>();

        /// <summary>Auras this creature projects (VoL §2 auras; EnemyDef &lt;auras&gt;).</summary>
        public List<Aura>               Auras       = new List<Aura>();
        public Dictionary<string, int>  Cooldowns   = new Dictionary<string, int>();

        /// <summary>Injury Table rows in effect on this PC (VoL §8). Kept across encounters; each ends per its tier.</summary>
        public List<ActiveInjury>       Injuries    = new List<ActiveInjury>();
        /// <summary>The creature whose damage took this PC to 0 PD (the Injury Table's "the creature that Downed you").</summary>
        public Combatant DownedBy;
        /// <summary>The last enemy to damage this creature ("your attacker", Finish It).</summary>
        public Combatant LastAttacker;
        /// <summary>PCs: "Killing Blow" or "Life Points exhausted" once dead.</summary>
        public string    DeathCause;
        /// <summary>Monsters: Easy Prey / Finish It — it spends its next action attacking this PC (Injury rows 10–11).</summary>
        public Combatant ForcedTarget;
        /// <summary>Speed 0 for the rest of this turn (Injury rows Freeze, Crotch hit).</summary>
        public bool      SpeedZero;
        /// <summary>Monsters: the stat block's caste, its label without the tier ("Instar Soldier") — New phobia's creature type.</summary>
        public string    CreatureType;

        /// <summary>
        /// Defiance — universal (VoL §8): Standard Action, CD 5, spend a Rally, recover PD = Rally value,
        /// +2 all defenses until the start of your next turn; not while Downed. Replaces Resurgence.
        /// </summary>
        public CombatAbility Defiance = new CombatAbility { Name = "Defiance", CooldownType = "CD5", IsSelfUtility = true };

        public bool CanUseDefiance => IsAlive && !IsDowned && Rallies > 0 && !Defiance.IsOnCooldown;

        /// <summary>Monster Defiance (VoL §2 / Monster Math §B.2): only if the block carries it; once per encounter, no Rally.</summary>
        public bool HasMonsterDefiance, MonsterDefianceUsed;
        public bool CanUseMonsterDefiance => !IsPlayerCharacter && HasMonsterDefiance && !MonsterDefianceUsed && IsAlive && !IsDowned;

        public bool IsDowned   => CurrentPD <= 0;
        public bool IsBloodied => CurrentPD <= MaxPD / 2;
        public bool IsDead     => Dead;
        public bool IsAlive    => !IsDead;
        /// <summary>Added to the d20 initiative roll. PCs: floor(PER ÷ 3) (VoL §1); set by the builders.</summary>
        public int  Initiative;

        /// <summary>Resistance to one damage type: the typed value or "all", whichever is higher.</summary>
        public int GetResistance(string damageType)
            => Mathf.Max(Resistances.TryGetValue(damageType, out int r) ? r : 0,
                         Resistances.TryGetValue(DamageMath.All, out int a) ? a : 0);

        /// <summary>Vulnerable to one damage type ("all" for the floor): innate or a "Vulnerable &lt;type&gt;" condition, highest wins.</summary>
        public int GetVulnerable(string damageType)
            => Mathf.Max(Mathf.Max(Vulnerabilities.TryGetValue(damageType, out int v) ? v : 0,
                                   GetCondition($"Vulnerable {damageType}")?.Value ?? 0),
                         damageType == "Poison" && HasCondition("Poisoned") ? PoisonedVulnerable : 0);

        /// <summary>Shielding: highest wins, never adds (VoL §4). True if it replaced the current value.</summary>
        public bool GainShielding(int amount)
        {
            if (amount <= Shielding) return false;
            Shielding = amount;
            return true;
        }

        /// <summary>
        /// A condition applied in combat, or one an injury imposes for as long as it lasts (Injury Table).
        /// Poisoned = Weakened + Vulnerable 5 Poison (RULED 2026-12-12), so Poisoned also answers "Weakened".
        /// </summary>
        public bool HasCondition(string name)
            => Conditions.Any(c => c.Name == name) || Injuries.Any(i => i.Def.condition == name) ||
               (name == "Weakened" && HasCondition("Poisoned"));

        /// <summary>Poisoned's Vulnerable N Poison (RULED 2026-12-12).</summary>
        public const int PoisonedVulnerable = 5;

        /// <summary>
        /// Attribute modifiers from conditions (VoL_Conditions): Fatigued −2 POW and AGI; Deafened −4 PER.
        /// Read wherever an attribute is read in combat (attack rolls, damage, abilities that name it) —
        /// not fed back into the defenses, PD or Initiative derived at build time (RULES_GAP R40).
        /// The penalised attribute never drops below 1 (RULED 2026-12-16; floored in CombatRunner.GetStat).
        /// </summary>
        public int ConditionStatMod(string stat)
            => stat switch
            {
                "POW" or "AGI" => HasCondition("Fatigued") ? -2 : 0,
                "PER"          => HasCondition("Deafened") ? -4 : 0,
                _              => 0,
            };

        // ── Condition effects (VoL §7) ────────────────────────────────────────

        /// <summary>Helpless: hits against it crit. Downed = Downed + Helpless (VoL §8).</summary>
        public bool IsHelpless => IsDowned || HasCondition("Helpless") || HasCondition("Unconscious");

        /// <summary>Conditions that grant Combat Superiority to anyone attacking this creature.</summary>
        public string CombatSuperiorityReason =>
            IsHelpless                   ? "Helpless" :
            HasCondition("Stunned")      ? "Stunned" :
            HasCondition("Dazed")        ? "Dazed" :
            HasCondition("Restrained")   ? "Restrained" :
            HasCondition("Prone")        ? "Prone" :
            HasCondition("Blinded")      ? "Blinded" : null;

        /// <summary>Immobilized, Restrained (and Stunned, which takes no actions) cannot move; nor can a PC
        /// with a broken or fractured spine, or one that is Catatonic (Injury Table).</summary>
        public bool CanMove => !HasCondition("Immobilized") && !HasCondition("Restrained") && !HasCondition("Stunned") &&
                               !Injuries.Any(i => i.Def.cannotMove || i.Def.special == "Catatonic");

        /// <summary>Speed after injuries: halved once however many rows halve it (rounded down), then each Speed −N.</summary>
        public int InjuredSpeed
        {
            get
            {
                int s = Speed;
                if (Injuries.Any(i => i.Def.speedHalved)) s /= 2;
                return Mathf.Max(0, s + Injuries.Sum(i => i.Def.speedMod));
            }
        }

        /// <summary>Speed after conditions and injuries: 0 if it can't move (or Speed 0 this turn); Slowed = Speed 2.</summary>
        public int EffectiveSpeed => !CanMove || SpeedZero ? 0 : HasCondition("Slowed") ? Mathf.Min(InjuredSpeed, 2) : InjuredSpeed;

        /// <summary>Stunned and Blinded creatures cannot flank (as attacker or as the flanking ally).</summary>
        public bool CanFlank => IsAlive && !IsDowned && !HasCondition("Stunned") && !HasCondition("Blinded");

        /// <summary>Dazed, Stunned (and Downed) creatures make no Opportunity Actions.</summary>
        public bool CanTakeOpportunityActions => IsAlive && !IsDowned && !HasCondition("Dazed") && !HasCondition("Stunned");

        /// <summary>Restrained −2, Prone −2, Blinded −5 to this creature's attack rolls.</summary>
        public int AttackPenalty =>
            (HasCondition("Restrained") ? -2 : 0) + (HasCondition("Prone") ? -2 : 0) + (HasCondition("Blinded") ? -5 : 0);

        public ActiveCondition GetCondition(string name)
            => Conditions.FirstOrDefault(c => c.Name == name);

        /// <summary>
        /// Add a condition, or refresh one of the same name (new timing and source; the higher
        /// Value wins — VoL §7: two ongoings of the same type don't stack, highest wins).
        /// </summary>
        public ActiveCondition AddCondition(ActiveCondition cond)
        {
            var existing = GetCondition(cond.Name);
            if (existing == null) { Conditions.Add(cond); return cond; }
            existing.Ends             = cond.Ends;
            existing.TimedBy          = cond.TimedBy;
            existing.SkipNextBoundary = cond.SkipNextBoundary;
            existing.Source           = cond.Source;
            existing.Value            = Mathf.Max(existing.Value, cond.Value);
            return existing;
        }

        /// <summary>Saving throw: d20, succeed on 11+ (VoL §3).</summary>
        public static bool RollSave(out int roll, int bonus = 0) { roll = Random.Range(1, 21); return roll + bonus >= 11; }

        /// <summary>Saving-throw bonus: Elite +2, Prime +5 (VoL §2); PCs 0.</summary>
        public int SaveBonus => IsPlayerCharacter ? 0 : MonsterMath.SaveBonus(Tier);
    }

    /// <summary>
    /// VoL §4 damage arithmetic. A damage type string may name several types ("Fire · Poison").
    /// Resistance applies only if the target resists EVERY type dealt (then the lowest of them);
    /// Vulnerable and Shielding are highest-wins, never additive; damage comes off Shielding before PD.
    /// </summary>
    public static class DamageMath
    {
        public const string All = "all";
        static readonly char[] Sep = { '·', '+', ',', '/' };

        public static string[] Types(string damageType)
            => string.IsNullOrWhiteSpace(damageType) ? new string[0]
             : damageType.Split(Sep, System.StringSplitOptions.RemoveEmptyEntries)
                         .Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();

        public static string Join(IEnumerable<string> types) => string.Join(" · ", types);

        /// <summary>0 unless every type is resisted; then the lowest of those resistances (RULES_GAP R27). Untyped damage: 0.</summary>
        public static int Resistance(Combatant t, string damageType)
        {
            var types = Types(damageType);
            if (types.Length == 0) return 0;
            int min = int.MaxValue;
            foreach (var ty in types)
            {
                int r = t.GetResistance(ty);
                if (r <= 0) return 0;
                min = Mathf.Min(min, r);
            }
            return min;
        }

        /// <summary>Highest of "Vulnerable N all" and any typed Vulnerable for a type dealt — never a sum.</summary>
        public static int Vulnerability(Combatant t, string damageType)
        {
            int v = t.GetVulnerable(All);
            foreach (var ty in Types(damageType)) v = Mathf.Max(v, t.GetVulnerable(ty));
            return v;
        }

        /// <summary>Damage after resistance and Vulnerable, before Shielding (never below 0).</summary>
        public static int Modified(Combatant t, int raw, string damageType)
            => Mathf.Max(0, raw + Vulnerability(t, damageType) - Resistance(t, damageType));

        /// <summary>Load-time check of the §4 rules on a dummy target; throws on any mismatch.</summary>
        public static void SelfCheck()
        {
            void Expect(string what, int got, int want)
            { if (got != want) throw new System.InvalidOperationException($"DamageMath.SelfCheck: {what} = {got}, expected {want}"); }

            var t = new Combatant();
            t.Resistances["Fire"] = 10;
            Expect("Resist 10 Fire vs Fire",              Resistance(t, "Fire"), 10);
            Expect("Resist 10 Fire vs Fire · Poison",     Resistance(t, "Fire · Poison"), 0);
            t.Resistances["Poison"] = 5;
            Expect("Resist 10 Fire, 5 Poison vs both",    Resistance(t, "Fire · Poison"), 5);
            Expect("untyped damage is never resisted",    Resistance(t, ""), 0);

            t.Vulnerabilities[All] = 5;
            t.AddCondition(new ActiveCondition { Name = "Vulnerable Star", Value = 10 });
            t.AddCondition(new ActiveCondition { Name = "Vulnerable Star", Value = 3 });   // highest wins
            Expect("Vulnerable 5 all + 10 Star vs Star",  Vulnerability(t, "Star"), 10);
            Expect("Vulnerable 5 all vs Void (floor)",    Vulnerability(t, "Void"), 5);
            Expect("modified: 20 Fire",                   Modified(t, 20, "Fire"), 15);

            Expect("shielding 8 then 5: stays 8",         (t.GainShielding(8) ? 1 : 0) + (t.GainShielding(5) ? 1 : 0), 1);
            Expect("shielding value",                     t.Shielding, 8);
        }
    }

    /// <summary>
    /// An aura (4E shape): "Aura N — an enemy that ends its turn in the aura takes D damage".
    /// Binary-state auras (Concealment, immunity) carry no damage; their effect is on or off.
    /// </summary>
    public class Aura
    {
        public string    Name;
        public int       Radius = 1;
        public int       Damage;
        public string    DamageType = "";
        public bool      Binary;
        public Combatant Owner;
    }

    /// <summary>
    /// Aura stacking (VoL §2, Monster Math §D, STATED 2026-09-08): same-named auras from DIFFERENT
    /// creatures stack (n overlapping Gnashing Hordes = n hits); an aura never stacks with itself;
    /// binary-state auras apply once however many overlap.
    /// </summary>
    public static class AuraMath
    {
        /// <summary>The instances of `touching` (every aura whose area covers the creature) that apply.</summary>
        public static List<Aura> Applicable(IEnumerable<Aura> touching)
        {
            var result = new List<Aura>();
            var seenOwnerName = new HashSet<(Combatant, string)>();
            var seenBinary    = new HashSet<string>();
            foreach (var a in touching)
            {
                if (!seenOwnerName.Add((a.Owner, a.Name))) continue;    // never stacks with itself
                if (a.Binary && !seenBinary.Add(a.Name))  continue;    // binary state: once
                result.Add(a);
            }
            return result;
        }

        /// <summary>Load-time check of the stacking rule; throws on a mismatch.</summary>
        public static void SelfCheck()
        {
            void Expect(string what, int got, int want)
            { if (got != want) throw new System.InvalidOperationException($"AuraMath.SelfCheck: {what} = {got}, expected {want}"); }
            var a = new Combatant { Name = "A" }; var b = new Combatant { Name = "B" }; var c = new Combatant { Name = "C" };
            Aura Horde(Combatant o) => new Aura { Name = "Gnashing Horde", Damage = 3, Owner = o };
            Aura Veil(Combatant o)  => new Aura { Name = "Concealment", Binary = true, Owner = o };
            Expect("three Gnashing Hordes from three creatures", Applicable(new[] { Horde(a), Horde(b), Horde(c) }).Count, 3);
            Expect("one creature's Horde counted twice",         Applicable(new[] { Horde(a), Horde(a) }).Count, 1);
            Expect("two Concealment auras (binary)",             Applicable(new[] { Veil(a), Veil(b) }).Count, 1);
            Expect("Horde + Horde + Concealment x2",             Applicable(new[] { Horde(a), Horde(b), Veil(a), Veil(b) }).Count, 3);
        }
    }

    public enum AttackKind { Unspecified, Melee, Ranged, Close }

    /// <summary>
    /// How a triggered ability is taken (VoL §5). Interrupt and Reaction are Immediate Actions: one per
    /// round, never on your own turn; an Interrupt resolves before its trigger, a Reaction after. A
    /// trigger that names no action type is a Reaction. "As a free action" = Free: every time, own turn
    /// included, no limit (RULED 2026-12-09). Passive: no action at all, always on, no limit (Carapace
    /// Brace, RULED 2026-12-12). A def may state the type with &lt;action&gt;; that wins over the text.
    /// </summary>
    public enum TriggerAction { Reaction, Interrupt, Free, Passive }

    /// <summary>How a condition ends (VoL §3, §7). Nothing ends "at end of round".</summary>
    public enum ConditionEnd
    {
        /// <summary>d20 11+ at the end of the affected creature's turn removes it.</summary>
        SaveEnds,
        /// <summary>Removed at the end of TimedBy's (next) turn.</summary>
        EndOfTurn,
        /// <summary>Removed at the start of TimedBy's (next) turn.</summary>
        StartOfTurn,
        /// <summary>Prone: removed only when the creature stands (a whole Move Action).</summary>
        UntilStand,
        /// <summary>Removed when the encounter ends.</summary>
        EndOfEncounter,
    }

    public class ActiveCondition
    {
        public string       Name;
        public int          Value;   // optional magnitude — MoxiePenalty, Ongoing N, Defiance +2 ...
        public ConditionEnd Ends = ConditionEnd.SaveEnds;
        /// <summary>For EndOfTurn / StartOfTurn: whose turn the boundary belongs to.</summary>
        public Combatant    TimedBy;
        /// <summary>
        /// Set when the condition was applied during TimedBy's own turn: "until the end of X's next
        /// turn" must not end at the end of the turn it was applied in.
        /// </summary>
        public bool         SkipNextBoundary;
        /// <summary>Who applied it (Feared moves away from this creature).</summary>
        public Combatant    Source;
        /// <summary>Save-ends cascade (Fragrance): a successful save becomes the first of these instead of ending it.</summary>
        public List<string> Cascade;

        public override string ToString() => Value != 0 ? $"{Name} {Value}" : Name;
    }

    public class CombatAbility
    {
        public string Name;
        /// <summary>
        /// A [W] attack (Weapon keyword): WeaponDieCount × the wielder's weapon die, and the weapon's
        /// damage type — read when the attack resolves (VoL §12). WeaponDie / DamageType stay empty.
        /// </summary>
        public bool   UsesWeapon;
        public string AttackStat;
        public string TargetDefense;
        public int    WeaponDieCount;
        public string WeaponDie;
        public string DamageStat;
        public string DamageType;
        public string ConditionApplied;
        public string ForcedMovement;
        public bool   GrantsRally;
        public int    FixedDamage;

        /// <summary>Monsters: flat damage added to the formula's dice so the average matches MonsterMath (VoL §2).</summary>
        public int    FlatDamageBonus;

        /// <summary>Triggered abilities: the trigger ("OnMeleeHit", "OnHit", "OnAttacked" ...) and how it is taken.</summary>
        public string        Trigger;
        public TriggerAction TriggerAction;
        /// <summary>Triggered: allies within this many spaces may shift AllyShiftSpaces (Rally the Swarm).</summary>
        public int           AllyShiftRadius, AllyShiftSpaces;
        /// <summary>Triggered: the owner and its allies within AllyShiftRadius gain +N Initiative, re-sorted from the next round (Alert Pheromone).</summary>
        public int           InitiativeGain;
        /// <summary>Triggered: the owner shifts N spaces — toward the creature that caused it, or away (Press the Line / Scatter).</summary>
        public int           SelfShift;
        public bool          SelfShiftToward;
        /// <summary>Triggered: the owner makes this at-will as a free attack against the creature that caused it (Press the Line).</summary>
        public string        FreeAttack;
        /// <summary>Triggered (OnForcedMovement): forced movement against the owner is N spaces shorter (Carapace Brace).</summary>
        public int           ForcedMoveReduction;

        /// <summary>Monsters: hits more than one target (burst/blast) — −2 to hit, ×0.75 damage (VoL §2).</summary>
        public bool   MultiTarget;
        public string Description;

        /// <summary>
        /// How ConditionApplied ends. Defaults to save ends; a stated duration ("until the end of
        /// the Scout's next turn") overrides it. Prone always ends by standing.
        /// </summary>
        public ConditionEnd ConditionEnds = ConditionEnd.SaveEnds;

        /// <summary>
        /// Range in spaces when the def states one ("Range 8"); 1 = melee; 0 = not stated.
        /// Monster abilities always set it. The hard-coded PCs leave it 0 and use the heuristic in Reach.
        /// </summary>
        public int Range;

        /// <summary>
        /// How far this ability reaches. Range if set; otherwise the old PC heuristic:
        /// INT/PER attacks and descriptions mentioning "spaces" reach 10, everything else 1.
        /// </summary>
        public int Reach => Range > 0 ? Range
            : (AttackStat == "PER" || AttackStat == "INT" ||
               (!string.IsNullOrEmpty(Description) && Description.Contains("spaces"))) ? 10 : 1;

        public bool IsRanged => Reach > 1;

        /// <summary>Melee, ranged or close (burst/blast around the user). Unspecified = guess from Reach.</summary>
        public AttackKind Kind;

        /// <summary>
        /// A ranged attack made while adjacent to an enemy provokes Opportunity Attacks (VoL §5).
        /// Melee (any reach) and close attacks do not.
        /// </summary>
        public bool ProvokesWhenAdjacent =>
            !IsSelfUtility && (Kind == AttackKind.Ranged || (Kind == AttackKind.Unspecified && IsRanged && BurstRadius == 0));

        /// <summary>A melee attack (any reach) — not ranged, not a close burst/blast. "Struck by a melee attack" triggers.</summary>
        public bool IsMeleeStrike =>
            !IsSelfUtility && (Kind == AttackKind.Melee || (Kind == AttackKind.Unspecified && !IsRanged && BurstRadius == 0));

        /// <summary>Usable as a melee basic attack (Opportunity Attacks).</summary>
        public bool IsMeleeAttack =>
            !IsSelfUtility && HasDamageLine && (Kind == AttackKind.Melee || (Kind == AttackKind.Unspecified && !IsRanged));

        /// <summary>
        /// False for an ability with no damage line (Chest Thump, Aggression, Shove): it deals zero
        /// damage on a hit — the resolver never substitutes a default (VoL §12).
        /// </summary>
        public bool HasDamageLine =>
            (WeaponDieCount > 0 && (UsesWeapon || !string.IsNullOrEmpty(WeaponDie))) || !string.IsNullOrEmpty(DamageStat) ||
            !string.IsNullOrEmpty(DamageStat2) || !string.IsNullOrEmpty(BonusDice) || FixedDamage > 0 || FlatDamageBonus > 0;

        /// <summary>The die rolled WeaponDieCount times: the wielder's weapon for a [W] attack, else the ability's own.</summary>
        public string DieFor(Combatant user) => UsesWeapon ? user.Weapon.weaponDie : WeaponDie;

        /// <summary>The damage type dealt: the wielder's weapon for a [W] attack, else the ability's own.</summary>
        public string DamageTypeFor(Combatant user) => UsesWeapon ? user.Weapon.damageType : DamageType;

        // ── Extended fields ───────────────────────────────────────────────────

        /// <summary>Second attack stat option (synergy abilities let attacker pick highest)</summary>
        public string AttackStat2;

        /// <summary>Second defense option (attacker picks lowest)</summary>
        public string TargetDefense2;

        /// <summary>Second damage stat (both added for synergy abilities)</summary>
        public string DamageStat2;

        /// <summary>Additional flat dice beyond weapon dice. e.g. "1d6", "1d8", "2d6"</summary>
        public string BonusDice;

        /// <summary>On a miss deal MissDamage + the attacker's MissDamageStat (Unavoidable Blow: POW)</summary>
        public int MissDamage;
        public string MissDamageStat;

        /// <summary>Self utility: regain PD = Rally value, no Rally spent (Triage)</summary>
        public bool HealsRallyValue;

        /// <summary>Using it Engages the target with the user, one target at a time (VoL §7; Prey)</summary>
        public bool Engages;

        /// <summary>Made as the Opportunity Attack when a creature the user Engages leaves a square adjacent to it (Prey)</summary>
        public bool OpportunityWhenEngagedMoves;

        /// <summary>Heal the attacker for this stat value on hit</summary>
        public string SelfHealStat;

        /// <summary>Grant shielding to caster on hit — stat name to use as value</summary>
        public string ShieldingStat;

        /// <summary>Flat shielding amount (when no stat scaling)</summary>
        public int ShieldingFlat;

        /// <summary>If true this is a self-only utility (no attack roll)</summary>
        public bool IsSelfUtility;

        /// <summary>Close Burst radius: every enemy within it, centred on the user (0 = none)</summary>
        public int BurstRadius;

        /// <summary>Close Blast N: an N×N square adjacent to the user, side chosen by the AI (CombatGrid.BestBlast)</summary>
        public int BlastSize;

        /// <summary>Line N: N squares in a straight line from the user (CombatGrid.BestLine)</summary>
        public int LineLength;

        /// <summary>Up to this many targets within Reach ("one or two creatures"); 1 = single target</summary>
        public int MaxTargets = 1;

        /// <summary>+1 damage per enemy within the user's value of this attribute in spaces (Jailbreak: STA)</summary>
        public string BonusPerEnemyWithin;

        /// <summary>Ongoing damage stat (e.g. ongoing CUN poison)</summary>
        public string OngoingDamageStat;

        /// <summary>Ongoing damage type</summary>
        public string OngoingDamageType;

        /// <summary>Flat ongoing damage (monster text "Ongoing 10 Poison"); used when OngoingDamageStat is empty.</summary>
        public int OngoingDamageFlat;

        /// <summary>Regeneration stat while on cooldown</summary>
        public string RegenStat;

        /// <summary>Flat regen value while on cooldown</summary>
        public int RegenFlat;

        /// <summary>The action it takes (VoL §5): "Standard", "Move" or "Simple" (once per round). AbilityDef &lt;action&gt;.</summary>
        public string Action = "Standard";
        public bool   IsSimple => Action == "Simple";
        public bool   IsMoveAction => Action == "Move";

        /// <summary>While this is on cooldown, its user may push any target it hits with an attack N spaces (Expertise).</summary>
        public int PushOnHitWhileOnCooldown;

        /// <summary>How ConditionApplied ends, as AbilityDef conditionEnds (null = ConditionEnds, the older field), and its magnitude stat ÷ divisor (ceil).</summary>
        public string ConditionEndsDef, ConditionValueStat;
        public int    ConditionValueDivisor = 1;
        /// <summary>The user gains this condition (value, AbilityDef Ends) when it uses the ability (Fold Space: AD Bonus 2).</summary>
        public string SelfCondition, SelfConditionEnds;
        public int    SelfConditionValue;
        /// <summary>Self utility: teleport up to N spaces (no Opportunity Attacks).</summary>
        public int    Teleport;
        /// <summary>Area Burst N centred on a square within Range; DamageCentreOnly; Zone (sustained, ZonePull, ZoneCondition).</summary>
        public int    AreaBurst;
        public bool   DamageCentreOnly, Zone;
        public int    ZonePull;
        public string ZoneCondition;
        /// <summary>On a hit: +N to hit the same target until the end of the user's next turn (Punch).</summary>
        public int    HitBonusVsTarget;
        /// <summary>On a hit: the same attack once more against the same target, free (Claw).</summary>
        public bool   OnHitRepeat;
        /// <summary>AttackCount free attacks with AttacksWith against one target; all hit → BonusIfAllHitDice + Stat more (Crush).</summary>
        public CombatAbility AttacksWith;
        public int    AttackCount;
        public string BonusIfAllHitDice, BonusIfAllHitStat;

        /// <summary>The condition needs Combat Superiority against the target (Snap).</summary>
        public bool   ConditionNeedsCS;
        /// <summary>Ongoing damage of the wielder's weapon type (Physician's Strike).</summary>
        public bool   OngoingWeaponType;
        /// <summary>Gain on a hit (Rally if GrantsRally + SelfGainDice + SelfGainStat); DamageEqualsGain: the target loses it (Entropic Leach).</summary>
        public string SelfGainDice, SelfGainStat;
        public bool   DamageEqualsGain;
        /// <summary>A timed self buff on use for BuffTurns of the user's turns (Avalanche); see AbilityDef.</summary>
        public int    BuffTurns, BuffAdBonus, BuffSaveBonus;
        public string BuffRegenStat, BuffAdjacentStartCondition;
        public bool   BuffAdjacentStartDamage;
        /// <summary>Free triggered re-roll of a failed "Save" / "Attack" with + RerollBonusDice (Memory of the Extyn).</summary>
        public List<string> RerollOn;
        public string RerollBonusDice;
        /// <summary>The stages after ConditionApplied, each replacing it on a successful save (Fragrance).</summary>
        public List<string> ConditionCascade;
        /// <summary>Self utility: move up to N toward the nearest enemy (Stalk).</summary>
        public int    SelfMove;
        /// <summary>Self utility: up to AlliesAttack allies within Range shift AllyShift and make a basic attack vs AllyAttackVs (Bloodthirsty Pack).</summary>
        public int    AlliesAttack, AllyShift;
        public string AllyAttackVs;

        /// <summary>A zone ability being sustained: unusable, and its cooldown has not started (Combat GDD §8.8).</summary>
        public bool   Sustaining;

        /// <summary>No attack: its effects go to the user or one ally within Range (AbilityDef allyTarget).</summary>
        public bool AllyTarget;
        /// <summary>The target's Defiance cooldown resets (Battlefield Medicine).</summary>
        public bool ResetsDefiance;

        /// <summary>Its area (burst, blast, line) takes allies too, never the user (Hammer Slam: "all creatures in burst").</summary>
        public bool HitsAllies;

        /// <summary>Vulnerability value applied to target</summary>
        public int VulnerabilityAmount;

        /// <summary>Damage type for vulnerability</summary>
        public string VulnerabilityType;

        /// <summary>
        /// "AtWill", or "CD&lt;N&gt;" (e.g. CD2, CD3, CD6, CD10), or "CD&lt;N&gt;Esc" (escalating: N, N+1, N+2 ...).
        /// VoL §6: using the ability sets the cooldown to N; it ticks down once per round; usable at 0.
        /// </summary>
        public string CooldownType = "AtWill";

        /// <summary>Rounds until usable again. 0 = usable.</summary>
        public int CurrentCooldown;

        /// <summary>For escalating cooldowns — how many times used this dungeon</summary>
        public int UseCount;

        public bool IsOnCooldown => CurrentCooldown > 0 || Sustaining;

        /// <summary>A field-for-field copy (Bloodthirsty Pack's "basic attack vs AD" changes the copy's defense).</summary>
        public CombatAbility Clone() => (CombatAbility)MemberwiseClone();

        public void Use()
        {
            UseCount++;
            CurrentCooldown = CooldownLength(CooldownType, UseCount);
        }

        /// <summary>Called once per round, at the end of the round.</summary>
        public void TickCooldown()
        {
            if (CurrentCooldown > 0) CurrentCooldown--;
        }

        /// <summary>The cooldown a use sets: 0 for AtWill, N for CDN, N + (uses − 1) for CDNEsc.</summary>
        public static int CooldownLength(string cooldownType, int useCount)
        {
            if (string.IsNullOrEmpty(cooldownType) || cooldownType == "AtWill") return 0;
            bool esc = cooldownType.EndsWith("Esc");
            string digits = cooldownType.StartsWith("CD") && cooldownType.Length > 2 + (esc ? 3 : 0)
                ? cooldownType.Substring(2, cooldownType.Length - 2 - (esc ? 3 : 0)) : "";
            if (!int.TryParse(digits, out int n) || n < 1)
                throw new System.ArgumentException($"Unknown cooldown type '{cooldownType}'");
            return esc ? n + (useCount - 1) : n;
        }
    }
}
