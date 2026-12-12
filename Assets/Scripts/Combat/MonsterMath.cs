using System.Collections.Generic;
using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// VoL §2: a monster's defenses, PD, attack and damage derive from Level (L), Role and Tier — never
    /// from attributes. Its attributes are live for everything else (CombatRunner.BuildEnemy).
    /// The whole table lives here. Rounding is down throughout (RULES_GAP R11).
    ///
    /// ⚠ The ATTACK ROWS are UNDER REVIEW in VOL_RULES §2 (they conflict with VoL_Defence_Formula).
    /// They are implemented as written; when they are settled, change AttackVsAD / AttackVsThree only.
    /// </summary>
    public static class MonsterMath
    {
        public static int Step(int level) => (level - 1) / 8;

        // ── Attack rows (UNDER REVIEW — one line each) ────────────────────────
        public static int AttackVsAD(int level, bool artilleryRanged)    => level + (artilleryRanged ? 8 : 6) + Step(level);
        public static int AttackVsThree(int level, bool artilleryRanged) => level + (artilleryRanged ? 5 : 3) + Step(level);

        /// <summary>Attack bonus for one attack: the row for the defense it targets, −2 if multi-target.</summary>
        public static int AttackBonus(int level, string role, string targetDefense, bool ranged, bool multiTarget)
        {
            bool artRanged = role == "Artillery" && ranged;
            int bonus = targetDefense == "AD" ? AttackVsAD(level, artRanged) : AttackVsThree(level, artRanged);
            return bonus + (multiTarget ? -2 : 0);
        }

        // ── Defenses ──────────────────────────────────────────────────────────
        public static int ActiveDefense(string role, int level) => role switch
        {
            "Brute"     => level + 11,
            "Soldier"   => level + 15,
            "Artillery" => level + 11,
            _           => level + 13,   // Skirmisher, Controller, Lurker
        };

        public static int Hard(int level)     => level + 17;
        public static int Middling(int level) => level + 13;
        public static int Easy(int level)     => level + 10;

        /// <summary>Which of the three is hard / middling / easy, by role.</summary>
        public static (string hard, string middling, string easy) Ranking(string role) => role switch
        {
            "Brute"      => ("Metal",  "Reflex", "Moxie"),
            "Soldier"    => ("Metal",  "Moxie",  "Reflex"),
            "Skirmisher" => ("Reflex", "Metal",  "Moxie"),
            "Lurker"     => ("Reflex", "Moxie",  "Metal"),
            "Controller" => ("Moxie",  "Metal",  "Reflex"),
            "Artillery"  => ("Moxie",  "Reflex", "Metal"),
            _ => throw new System.ArgumentException($"Unknown role '{role}'"),
        };

        /// <summary>Reflex, Metal or Moxie for a role at a level. No defense bonus for Elite/Prime.</summary>
        public static int Defense(string role, int level, string defense)
        {
            var r = Ranking(role);
            if (defense == r.hard)     return Hard(level);
            if (defense == r.middling) return Middling(level);
            if (defense == r.easy)     return Easy(level);
            throw new System.ArgumentException($"Not one of the three: '{defense}'");
        }

        // ── PD ────────────────────────────────────────────────────────────────
        public static int BaselinePD(int level) => 28 + 3 * level;

        public static float PDMultiplier(string role) => role switch
        {
            "Brute" => 1.30f, "Soldier" => 1.05f, "Skirmisher" => 1.00f,
            "Controller" => 0.95f, "Lurker" => 0.80f, "Artillery" => 0.85f,
            _ => throw new System.ArgumentException($"Unknown role '{role}'"),
        };

        /// <summary>Minion 1; otherwise floor(baseline × role) × tier (Elite ×2, Prime ×4).</summary>
        public static int PD(string role, int level, string tier)
            => tier == "Minion" ? 1 : Mathf.FloorToInt(BaselinePD(level) * PDMultiplier(role)) * TierPDMultiplier(tier);

        public static int TierPDMultiplier(string tier) => tier switch { "Elite" => 2, "Prime" => 4, _ => 1 };

        // ── Damage ────────────────────────────────────────────────────────────
        public static int BaselineDamage(int level) => 4 + level;

        public static float DamageMultiplier(string role) => role switch
        {
            "Brute" => 1.20f, "Soldier" => 0.90f, "Skirmisher" => 1.00f,
            "Controller" => 0.90f, "Lurker" => 1.30f, "Artillery" => 1.30f,
            _ => throw new System.ArgumentException($"Unknown role '{role}'"),
        };

        /// <summary>
        /// Band tax (VoL §2, Monster Math §A.5): ×0.75 when a role attacks outside its band —
        /// Brute/Soldier/Skirmisher/Lurker at range, Artillery in melee. Controllers never pay it.
        /// </summary>
        public static bool PaysBandTax(string role, bool ranged) => role switch
        {
            "Artillery"  => !ranged,
            "Controller" => false,
            _            => ranged,   // Brute, Soldier, Skirmisher, Lurker
        };

        /// <summary>
        /// Average damage per hit: baseline × role, ×1.5 for a recharge power, ×0.75 multi-target,
        /// ×0.75 band tax. A Minion deals half, flat, and takes no band tax.
        /// </summary>
        public static float DamagePerHit(string role, int level, string tier, bool recharge, bool multiTarget, bool ranged)
        {
            float d = BaselineDamage(level) * DamageMultiplier(role);
            if (recharge)                          d *= 1.5f;
            if (multiTarget)                       d *= 0.75f;
            if (tier == "Minion")                  return d * 0.5f;   // flat; no band tax (VoL §2)
            if (PaysBandTax(role, ranged))         d *= 0.75f;
            return d;
        }

        // ── Load-time check ───────────────────────────────────────────────────

        /// <summary>Throws if the §2 modifiers drift from VOL_RULES. Called from CombatRunner.BuildParty.</summary>
        public static void SelfCheck()
        {
            void Expect(string what, float got, float want)
            { if (Mathf.Abs(got - want) > 0.001f) throw new System.InvalidOperationException($"MonsterMath.SelfCheck: {what} = {got}, expected {want}"); }

            // L11 baseline 15. Band tax ×0.75 out of band; Controllers never; Minions flat, no tax.
            Expect("Soldier melee",      DamagePerHit("Soldier",    11, "Standard", false, false, false), 15f * 0.90f);
            Expect("Soldier ranged",     DamagePerHit("Soldier",    11, "Standard", false, false, true),  15f * 0.90f * 0.75f);
            Expect("Lurker ranged",      DamagePerHit("Lurker",     11, "Standard", false, false, true),  15f * 1.30f * 0.75f);
            Expect("Artillery ranged",   DamagePerHit("Artillery",  11, "Standard", false, false, true),  15f * 1.30f);
            Expect("Artillery melee",    DamagePerHit("Artillery",  11, "Standard", false, false, false), 15f * 1.30f * 0.75f);
            Expect("Controller ranged",  DamagePerHit("Controller", 11, "Standard", false, false, true),  15f * 0.90f);
            Expect("Controller melee",   DamagePerHit("Controller", 11, "Standard", false, false, false), 15f * 0.90f);
            Expect("Minion Brute ranged",DamagePerHit("Brute",      11, "Minion",   false, false, true),  15f * 1.20f * 0.5f);

            // Action Recovery: Prime yes, Elite no; ends Dazed/Stunned/Dominated, nothing else.
            Expect("Prime recovers",  HasActionRecovery("Prime") ? 1 : 0, 1);
            Expect("Elite recovers",  HasActionRecovery("Elite") ? 1 : 0, 0);
            foreach (var tier in new[] { "Prime", "Elite" })
            {
                var c = new Combatant { Name = "check", Tier = tier };
                foreach (var n in new[] { "Dazed", "Stunned", "Dominated", "Weakened" }) c.Conditions.Add(new ActiveCondition { Name = n });
                ActionRecovery(c);
                Expect($"{tier} conditions left after Action Recovery", c.Conditions.Count, tier == "Prime" ? 1 : 4);
            }
            // Monster Defiance: 0.50 × max PD (floor)
            Expect("Monster Defiance, PD 128", MonsterDefianceHeal(128), 64);
            Expect("Monster Defiance, PD 63",  MonsterDefianceHeal(63),  31);
        }

        // ── Tier traits ───────────────────────────────────────────────────────
        public static int AttacksPerRound(string tier) => tier switch { "Elite" => 2, "Prime" => 3, _ => 1 };
        public static int SaveBonus(string tier)       => tier switch { "Elite" => 2, "Prime" => 5, _ => 0 };
        /// <summary>Heroic Opportunities per encounter (VoL §9).</summary>
        public static int HeroicOpportunities(string tier) => tier switch { "Elite" => 1, "Prime" => 2, _ => 0 };

        /// <summary>Prime Action Recovery (VoL §2, Monster Math §B.1): Primes only — Elites do NOT get it.</summary>
        public static bool HasActionRecovery(string tier) => tier == "Prime";

        /// <summary>The effects Action Recovery ends.</summary>
        public static readonly string[] ActionRecoveryEnds = { "Dazed", "Stunned", "Dominated" };

        /// <summary>
        /// When a Prime ends its turn, any Dazed, Stunned or Dominated effect on it ends.
        /// Returns the names removed (empty for anything but a Prime).
        /// </summary>
        public static List<string> ActionRecovery(Combatant c)
        {
            var ended = new List<string>();
            if (c.IsPlayerCharacter || !HasActionRecovery(c.Tier)) return ended;
            for (int i = c.Conditions.Count - 1; i >= 0; i--)
                if (System.Array.IndexOf(ActionRecoveryEnds, c.Conditions[i].Name) >= 0)
                { ended.Add(c.Conditions[i].Name); c.Conditions.RemoveAt(i); }
            return ended;
        }

        /// <summary>
        /// Monster Defiance (VoL §2, Monster Math §B.2) — only on a monster whose block carries it
        /// (EnemyDef &lt;defiance&gt;). Costs no Rally, once per encounter, restores 0.50 × max PD;
        /// the other clauses carry verbatim (Standard Action, +2 all defenses until the start of its next turn).
        /// </summary>
        public static int MonsterDefianceHeal(int maxPD) => maxPD / 2;
    }
}
