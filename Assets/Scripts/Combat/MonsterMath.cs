using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// VoL §2: every monster number derives from Level (L), Role and Tier — never from attributes.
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
        /// Average damage per hit: baseline × role, ×1.5 for a recharge power, ×0.75 multi-target,
        /// ×0.75 for Artillery in melee. A Minion deals half, flat.
        /// </summary>
        public static float DamagePerHit(string role, int level, string tier, bool recharge, bool multiTarget, bool ranged)
        {
            float d = BaselineDamage(level) * DamageMultiplier(role);
            if (recharge)                          d *= 1.5f;
            if (multiTarget)                       d *= 0.75f;
            if (role == "Artillery" && !ranged)    d *= 0.75f;
            if (tier == "Minion")                  d *= 0.5f;
            return d;
        }

        /// <summary>
        /// Ongoing damage for a monster power whose text names an attribute ("Ongoing INT Acid"):
        /// attributes are flavour, so it uses the §11 envelope, ongoing N = 0.60 × D (FLAGGED).
        /// </summary>
        public static int OngoingFromEnvelope(string role, int level)
            => Mathf.FloorToInt(0.60f * BaselineDamage(level) * DamageMultiplier(role));

        // ── Tier traits ───────────────────────────────────────────────────────
        public static int AttacksPerRound(string tier) => tier switch { "Elite" => 2, "Prime" => 3, _ => 1 };
        public static int SaveBonus(string tier)       => tier switch { "Elite" => 2, "Prime" => 5, _ => 0 };
    }
}
