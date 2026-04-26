using System;
using System.Collections.Generic;
using BlueCrystal.Defs;
using UnityEngine;

namespace BlueCrystal.Abilities
{
    // ─────────────────────────────────────────────────────────────────────────
    // ABILITY EFFECT CONTEXT
    // Passed to every IAbilityEffect.Apply() call. Contains all the information
    // an effect needs to do its job without hardcoding game state references.
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// All runtime context passed to an ability effect when it executes.
    /// The effect reads what it needs and writes results back here.
    /// </summary>
    public class AbilityEffectContext
    {
        // ── Participants ──────────────────────────────────────────────────────
        public GameObject caster;     // The character using the ability
        public GameObject target;     // The character being affected

        // ── Ability data ──────────────────────────────────────────────────────
        public AbilityDef abilityDef; // The ability being activated

        // ── Roll results ──────────────────────────────────────────────────────
        public bool isHit;            // Whether the attack roll succeeded
        public bool isCrit;           // Whether the attack was a critical hit
        public int attackRoll;        // The raw d20 roll
        public int totalAttackValue;  // Roll + stat + bonuses

        // ── Damage ────────────────────────────────────────────────────────────
        public int damageDealt;       // Running total of damage for this hit
        public string damageType;     // defName of the damage type

        // ── Output ────────────────────────────────────────────────────────────
        public List<string> logMessages = new List<string>(); // Combat log output

        public void Log(string message) => logMessages.Add(message);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // IABILITYEFFECT
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Interface for all ability effects. Each implementation handles one
    /// discrete thing an ability can do: deal damage, apply a condition,
    /// push a target, grant shielding, allow a rally, etc.
    ///
    /// Effects are registered in AbilityEffectRegistry by a string key.
    /// AbilityDef XML references them by key in the &lt;effects&gt; list.
    ///
    /// Example:
    ///   XML:  &lt;li&gt;ApplyCondition_Prone&lt;/li&gt;
    ///   Code: AbilityEffectRegistry.Register("ApplyCondition_Prone",
    ///             new Effect_ApplyCondition("Prone"));
    /// </summary>
    public interface IAbilityEffect
    {
        /// <summary>
        /// Execute this effect. Read context.isHit / context.isCrit to decide
        /// whether to apply. Write results back to context.
        /// </summary>
        void Apply(AbilityEffectContext context);

        /// <summary>Short description for UI tooltips.</summary>
        string Description { get; }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ABILITY EFFECT REGISTRY
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Central registry of all IAbilityEffect implementations.
    /// Effects are registered at startup and looked up by string key at runtime.
    ///
    /// New effects can be added by:
    ///   1. Implementing IAbilityEffect
    ///   2. Calling AbilityEffectRegistry.Register("MyKey", new MyEffect())
    ///      in a startup MonoBehaviour
    ///
    /// Mods can register new effects in C# without touching Core code.
    /// </summary>
    public static class AbilityEffectRegistry
    {
        private static readonly Dictionary<string, IAbilityEffect> _effects
            = new Dictionary<string, IAbilityEffect>(StringComparer.OrdinalIgnoreCase);

        // ── Registration ──────────────────────────────────────────────────────

        public static void Register(string key, IAbilityEffect effect)
        {
            if (string.IsNullOrEmpty(key) || effect == null)
            {
                Debug.LogWarning("[BlueCrystal] AbilityEffectRegistry: null key or effect.");
                return;
            }
            if (_effects.ContainsKey(key))
                Debug.LogWarning($"[BlueCrystal] AbilityEffectRegistry: '{key}' overridden.");
            _effects[key] = effect;
        }

        // ── Execution ─────────────────────────────────────────────────────────

        /// <summary>Apply a single effect by key.</summary>
        public static void Apply(string key, AbilityEffectContext context)
        {
            if (!_effects.TryGetValue(key, out var effect))
            {
                Debug.LogWarning($"[BlueCrystal] AbilityEffectRegistry: unknown effect key '{key}'");
                return;
            }
            try { effect.Apply(context); }
            catch (Exception ex)
            {
                Debug.LogError($"[BlueCrystal] Effect '{key}' threw: {ex.Message}");
            }
        }

        /// <summary>Apply all effects from a list of keys.</summary>
        public static void ApplyAll(IEnumerable<string> keys, AbilityEffectContext context)
        {
            foreach (var key in keys)
                Apply(key, context);
        }

        /// <summary>Get description text for a key (used in UI tooltips).</summary>
        public static string GetDescription(string key)
            => _effects.TryGetValue(key, out var e) ? e.Description : $"[{key}]";

        // ── Core effect registration ───────────────────────────────────────────

        /// <summary>
        /// Register all built-in effects. Call once at game startup before
        /// any abilities are resolved.
        /// </summary>
        public static void RegisterCoreEffects()
        {
            // ── Damage ────────────────────────────────────────────────────────
            Register("DealDamage",                  new Effect_DealDamage());

            // ── Conditions ────────────────────────────────────────────────────
            Register("ApplyCondition_Prone",        new Effect_ApplyCondition("Prone"));
            Register("ApplyCondition_Dazed",        new Effect_ApplyCondition("Dazed"));
            Register("ApplyCondition_Stunned",      new Effect_ApplyCondition("Stunned"));
            Register("ApplyCondition_Slowed",       new Effect_ApplyCondition("Slowed"));
            Register("ApplyCondition_Immobilized",  new Effect_ApplyCondition("Immobilized"));
            Register("ApplyCondition_Restrained",   new Effect_ApplyCondition("Restrained"));
            Register("ApplyCondition_Blinded",      new Effect_ApplyCondition("Blinded"));
            Register("ApplyCondition_Feared",       new Effect_ApplyCondition("Feared"));
            Register("ApplyCondition_Weakened",     new Effect_ApplyCondition("Weakened"));

            // ── Forced movement ───────────────────────────────────────────────
            Register("Push1",                       new Effect_ForcedMovement("Push",  1));
            Register("Push2",                       new Effect_ForcedMovement("Push",  2));
            Register("Pull1",                       new Effect_ForcedMovement("Pull",  1));
            Register("Pull2",                       new Effect_ForcedMovement("Pull",  2));
            Register("Slide1",                      new Effect_ForcedMovement("Slide", 1));
            Register("Slide2",                      new Effect_ForcedMovement("Slide", 2));

            // ── Shielding ─────────────────────────────────────────────────────
            Register("GrantShielding_STA",          new Effect_GrantShielding("STA"));
            Register("GrantShielding_2d6PlusSTA2x", new Effect_GrantShielding("2d6_STA2x"));

            // ── Recovery ──────────────────────────────────────────────────────
            Register("AllowRally",                  new Effect_AllowRally());

            Debug.Log("[BlueCrystal] AbilityEffectRegistry: Core effects registered.");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // EFFECT IMPLEMENTATIONS
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Deals damage based on the AbilityDef's damage formula.
    /// Reads weaponDieCount, additionalDice, damageStats from the def.
    /// Applies crit doubling if context.isCrit.
    /// </summary>
    public class Effect_DealDamage : IAbilityEffect
    {
        public string Description => "Deal weapon damage + stat modifier.";

        public void Apply(AbilityEffectContext context)
        {
            if (!context.isHit) return;

            // NOTE: Actual weapon die rolling and stat lookup requires the
            // character's runtime stat values. This is a stub that signals
            // intent — the full implementation wires into the Character component.
            // The context.damageDealt value should be pre-calculated by the
            // ability resolution system and passed in.

            int damage = context.damageDealt;

            if (context.isCrit)
                damage *= 2;

            // Apply resistances from the target
            // (full implementation queries target's resistance component)
            context.Log($"{context.caster?.name} deals {damage} {context.damageType} damage to {context.target?.name}.");
            context.damageDealt = damage;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Applies a named condition to the target on hit.
    /// Duration defaults to the ConditionDef's defaultDuration.
    /// </summary>
    public class Effect_ApplyCondition : IAbilityEffect
    {
        private readonly string _conditionDefName;
        public string Description => $"Apply {_conditionDefName} (save ends).";

        public Effect_ApplyCondition(string conditionDefName)
        {
            _conditionDefName = conditionDefName;
        }

        public void Apply(AbilityEffectContext context)
        {
            if (!context.isHit) return;

            // Stub: full implementation adds the condition to the target's
            // condition tracker component and sets save/duration.
            context.Log($"{context.target?.name} gains condition: {_conditionDefName}.");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Applies forced movement (Push, Pull, or Slide) to the target on hit.
    /// Does not provoke opportunity attacks.
    /// Restrained targets cannot be force-moved.
    /// </summary>
    public class Effect_ForcedMovement : IAbilityEffect
    {
        private readonly string _type;    // "Push" | "Pull" | "Slide"
        private readonly int    _spaces;

        public string Description => $"{_type} target {_spaces} space{(_spaces != 1 ? "s" : "")}.";

        public Effect_ForcedMovement(string type, int spaces)
        {
            _type   = type;
            _spaces = spaces;
        }

        public void Apply(AbilityEffectContext context)
        {
            if (!context.isHit) return;

            // Stub: full implementation queries target's position and conditions,
            // checks for Restrained, then moves them on the grid.
            context.Log($"{context.target?.name} is {_type.ToLower()}ed {_spaces} space(s).");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Grants Shielding to the caster on hit.
    /// Shielding does not stack — higher value replaces lower.
    /// </summary>
    public class Effect_GrantShielding : IAbilityEffect
    {
        private readonly string _formula; // "STA" | "2d6_STA2x" etc.
        public string Description => $"Caster gains Shielding ({_formula}).";

        public Effect_GrantShielding(string formula)
        {
            _formula = formula;
        }

        public void Apply(AbilityEffectContext context)
        {
            if (!context.isHit) return;

            // Stub: full implementation calculates shielding amount from
            // the formula and applies it to caster's shielding component
            // (replacing lower value if already shielded).
            context.Log($"{context.caster?.name} gains Shielding ({_formula}).");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Allows the target (or caster, depending on ability context) to
    /// spend a Rally. Does not consume the target's action.
    /// </summary>
    public class Effect_AllowRally : IAbilityEffect
    {
        public string Description => "Target may Rally (does not use their action).";

        public void Apply(AbilityEffectContext context)
        {
            if (!context.isHit) return;

            // Stub: full implementation triggers a Rally on the target's
            // health component without consuming their Standard Action.
            context.Log($"{context.target?.name} may Rally.");
        }
    }
}
