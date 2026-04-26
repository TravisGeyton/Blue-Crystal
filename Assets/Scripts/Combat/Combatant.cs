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

        public void AddCondition(string name, int duration = 1)
        {
            if (!HasCondition(name))
                Conditions.Add(new ActiveCondition { Name = name, RoundsRemaining = duration });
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
    }
}
