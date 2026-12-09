using System.Collections.Generic;
using System.Linq;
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
        public int MaxPD, CurrentPD, LifePoints, Rallies, RallyValue, Shielding;
        public int Speed;

        public List<CombatAbility>      AtWills     = new List<CombatAbility>();
        public List<CombatAbility>      Triggered   = new List<CombatAbility>();
        /// <summary>Abilities with a flat cooldown (CD N) — players and monsters alike; nobody rolls recharge.</summary>
        public List<CombatAbility>      CooldownAbilities = new List<CombatAbility>();
        public Dictionary<string, int>  Resistances = new Dictionary<string, int>();
        public List<ActiveCondition>    Conditions  = new List<ActiveCondition>();
        public Dictionary<string, int>  Cooldowns   = new Dictionary<string, int>();

        /// <summary>
        /// Defiance — universal (VoL §8): Standard Action, CD 5, spend a Rally, recover PD = Rally value,
        /// +2 all defenses until the start of your next turn; not while Downed. Replaces Resurgence.
        /// </summary>
        public CombatAbility Defiance = new CombatAbility { Name = "Defiance", CooldownType = "CD5", IsSelfUtility = true };

        public bool CanUseDefiance => IsAlive && !IsDowned && Rallies > 0 && !Defiance.IsOnCooldown;

        public bool IsDowned   => CurrentPD <= 0;
        public bool IsBloodied => CurrentPD <= MaxPD / 2;
        public bool IsDead     => LifePoints <= 0;
        public bool IsAlive    => !IsDead;
        /// <summary>Added to the d20 initiative roll. PCs: floor(PER ÷ 3) (VoL §1); set by the builders.</summary>
        public int  Initiative;

        public int GetResistance(string damageType)
            => Resistances.TryGetValue(damageType, out int r) ? r : 0;

        public bool HasCondition(string name)
            => Conditions.Any(c => c.Name == name);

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

        /// <summary>Immobilized, Restrained (and Stunned, which takes no actions) cannot move.</summary>
        public bool CanMove => !HasCondition("Immobilized") && !HasCondition("Restrained") && !HasCondition("Stunned");

        /// <summary>Speed after conditions: 0 if it can't move; Slowed = Speed 2.</summary>
        public int EffectiveSpeed => !CanMove ? 0 : HasCondition("Slowed") ? Mathf.Min(Speed, 2) : Speed;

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

    public enum AttackKind { Unspecified, Melee, Ranged, Close }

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

        public override string ToString() => Value != 0 ? $"{Name} {Value}" : Name;
    }

    public class CombatAbility
    {
        public string Name;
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

        /// <summary>Usable as a melee basic attack (Opportunity Attacks).</summary>
        public bool IsMeleeAttack =>
            !IsSelfUtility && HasDamageLine && (Kind == AttackKind.Melee || (Kind == AttackKind.Unspecified && !IsRanged));

        /// <summary>
        /// False for an ability with no damage line (Chest Thump, Aggression, Shove): it deals zero
        /// damage on a hit — the resolver never substitutes a default (VoL §12).
        /// </summary>
        public bool HasDamageLine =>
            (WeaponDieCount > 0 && !string.IsNullOrEmpty(WeaponDie)) || !string.IsNullOrEmpty(DamageStat) ||
            !string.IsNullOrEmpty(DamageStat2) || !string.IsNullOrEmpty(BonusDice) || FixedDamage > 0 || FlatDamageBonus > 0;

        // ── Extended fields ───────────────────────────────────────────────────

        /// <summary>Second attack stat option (synergy abilities let attacker pick highest)</summary>
        public string AttackStat2;

        /// <summary>Second defense option (attacker picks lowest)</summary>
        public string TargetDefense2;

        /// <summary>Second damage stat (both added for synergy abilities)</summary>
        public string DamageStat2;

        /// <summary>Additional flat dice beyond weapon dice. e.g. "1d6", "1d8", "2d6"</summary>
        public string BonusDice;

        /// <summary>On miss deal this flat damage (Crushing passive)</summary>
        public int MissDamage;

        /// <summary>Heal the attacker for this stat value on hit</summary>
        public string SelfHealStat;

        /// <summary>Grant shielding to caster on hit — stat name to use as value</summary>
        public string ShieldingStat;

        /// <summary>Flat shielding amount (when no stat scaling)</summary>
        public int ShieldingFlat;

        /// <summary>If true this is a self-only utility (no attack roll)</summary>
        public bool IsSelfUtility;

        /// <summary>Area burst radius (0 = single target)</summary>
        public int BurstRadius;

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

        public bool IsOnCooldown => CurrentCooldown > 0;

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
