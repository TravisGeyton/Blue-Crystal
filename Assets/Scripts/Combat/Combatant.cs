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

        public int POW, AGI, STA, INT, CUN, PER;
        public int AD, Reflex, Moxie, Metal;
        public int MaxPD, CurrentPD, LifePoints, Rallies, RallyValue, Shielding;
        public int Speed;

        public List<CombatAbility>      AtWills     = new List<CombatAbility>();
        public List<CombatAbility>      Triggered   = new List<CombatAbility>();
        public List<CombatAbility>      Recharges   = new List<CombatAbility>();
        public Dictionary<string, int>  Resistances = new Dictionary<string, int>();
        public List<ActiveCondition>    Conditions  = new List<ActiveCondition>();
        public Dictionary<string, int>  Cooldowns   = new Dictionary<string, int>();

        public bool IsDowned   => CurrentPD <= 0;
        public bool IsBloodied => CurrentPD <= MaxPD / 2;
        public bool IsDead     => LifePoints <= 0;
        public bool IsAlive    => !IsDead;
        public int  Initiative => AGI + PER;

        public int GetResistance(string damageType)
            => Resistances.TryGetValue(damageType, out int r) ? r : 0;

        public bool HasCondition(string name)
            => Conditions.Any(c => c.Name == name);

        public void AddCondition(string name, int duration = 1, int value = 0)
        {
            // Replace existing condition with same name (refresh duration and value)
            var existing = Conditions.FirstOrDefault(c => c.Name == name);
            if (existing != null)
            {
                existing.RoundsRemaining = duration;
                existing.Value = value;
                return;
            }
            Conditions.Add(new ActiveCondition { Name = name, RoundsRemaining = duration, Value = value });
        }

        public void TickConditions()
        {
            for (int i = Conditions.Count - 1; i >= 0; i--)
            {
                Conditions[i].RoundsRemaining--;
                if (Conditions[i].RoundsRemaining <= 0)
                    Conditions.RemoveAt(i);
            }
        }

        public bool TrySave() => Random.Range(1, 21) >= 11;
    }

    public class ActiveCondition
    {
        public string Name;
        public int    RoundsRemaining;
        public int    Value; // optional magnitude — used by MoxiePenalty, ongoing damage etc.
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
        public int    RechargeOn;
        public bool   IsAvailable = true;
        public string Description;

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

        /// <summary>Regeneration stat while on cooldown</summary>
        public string RegenStat;

        /// <summary>Flat regen value while on cooldown</summary>
        public int RegenFlat;

        /// <summary>Vulnerability value applied to target</summary>
        public int VulnerabilityAmount;

        /// <summary>Damage type for vulnerability</summary>
        public string VulnerabilityType;

        /// <summary>Cooldown type: AtWill, CD2, CD3, CD3Esc, CD5, CD10</summary>
        public string CooldownType = "AtWill";

        /// <summary>Current cooldown counter (counts down each turn)</summary>
        public int CurrentCooldown;

        /// <summary>Base cooldown value</summary>
        public int CooldownValue;

        /// <summary>For escalating cooldowns — how many times used this dungeon</summary>
        public int UseCount;

        public bool IsOnCooldown => CurrentCooldown > 0;

        public void Use()
        {
            UseCount++;
            switch (CooldownType)
            {
                case "CD3":    CurrentCooldown = 3; break;
                case "CD3Esc": CurrentCooldown = 3 + (UseCount - 1); break;
                case "CD5":    CurrentCooldown = 5; break;
                case "CD10":   CurrentCooldown = 10; break;
                case "Recharge6": IsAvailable = false; break;
                case "Recharge56": IsAvailable = false; break;
            }
        }

        public void TickCooldown()
        {
            if (CurrentCooldown > 0) CurrentCooldown--;
        }
    }
}
