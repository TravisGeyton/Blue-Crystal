using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BlueCrystal.Combat
{
    // ─────────────────────────────────────────────────────────────────────────
    // AI BEHAVIOUR INTERFACE
    // Each enemy type gets one behaviour. Swap by changing XML.
    // ─────────────────────────────────────────────────────────────────────────

    public interface IAIBehaviour
    {
        /// <summary>
        /// Decide what action to take this turn.
        /// Returns an AIDecision describing what the enemy wants to do.
        /// The CombatSimulator executes the decision.
        /// </summary>
        AIDecision Decide(Combatant self, CombatGrid grid,
                          List<Combatant> enemies, List<Combatant> allies);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // AI DECISION
    // What the AI decided to do this turn.
    // ─────────────────────────────────────────────────────────────────────────

    public class AIDecision
    {
        public enum ActionType { Attack, Move, Retreat, Wait }

        public ActionType    Action;
        public Combatant     Target;           // Who to attack or move toward
        public CombatAbility Ability;          // Which ability to use
        public GridPosition  MoveDestination;  // Where to move (if Action == Move or Retreat)
        public string        Reasoning;        // Debug text explaining the decision

        public static AIDecision MakeAttack(Combatant target, CombatAbility ability, string reason)
            => new AIDecision { Action=ActionType.Attack, Target=target, Ability=ability, Reasoning=reason };

        public static AIDecision MakeMove(GridPosition dest, Combatant toward, string reason)
            => new AIDecision { Action=ActionType.Move, MoveDestination=dest, Target=toward, Reasoning=reason };

        public static AIDecision MakeRetreat(GridPosition dest, string reason)
            => new AIDecision { Action=ActionType.Retreat, MoveDestination=dest, Reasoning=reason };

        public static AIDecision MakeWait(string reason)
            => new AIDecision { Action=ActionType.Wait, Reasoning=reason };
    }

    // ─────────────────────────────────────────────────────────────────────────
    // AI REGISTRY
    // Maps string keys (from XML) to behaviour instances.
    // ─────────────────────────────────────────────────────────────────────────

    public static class AIBehaviourRegistry
    {
        private static readonly Dictionary<string, IAIBehaviour> _behaviours
            = new Dictionary<string, IAIBehaviour>(System.StringComparer.OrdinalIgnoreCase);

        public static void RegisterDefaults()
        {
            Register("Aggressive", new AI_Aggressive());
            Register("Mindless",   new AI_Mindless());
            Register("Predator",   new AI_Predator());
            Register("Prey",       new AI_Prey());
            Register("Scout",      new AI_Scout());
        }

        public static void Register(string key, IAIBehaviour behaviour)
            => _behaviours[key] = behaviour;

        public static IAIBehaviour Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return new AI_Aggressive();
            return _behaviours.TryGetValue(key, out var b) ? b : new AI_Aggressive();
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // AI_AGGRESSIVE
    // Move toward nearest enemy and attack. No retreating.
    // Used by Soldiers.
    // ─────────────────────────────────────────────────────────────────────────

    public class AI_Aggressive : IAIBehaviour
    {
        public AIDecision Decide(Combatant self, CombatGrid grid,
                                  List<Combatant> enemies, List<Combatant> allies)
        {
            var target = grid.GetNearest(self, enemies);
            if (target == null) return AIDecision.MakeWait("No targets");

            var selfPos   = grid.GetPosition(self);
            var targetPos = grid.GetPosition(target);

            // Get best available ability
            var ability = GetBestAbility(self, grid, target);
            if (ability == null) return AIDecision.MakeWait("No abilities");

            int requiredRange = GetAbilityRange(ability);

            // If in range — attack
            if (selfPos.DistanceTo(targetPos) <= requiredRange)
                return AIDecision.MakeAttack(target, ability,
                    $"In range of {target.Name}, using {ability.Name}");

            // Otherwise move toward target
            var dest = selfPos.StepToward(targetPos);
            return AIDecision.MakeMove(dest, target,
                $"Moving toward {target.Name} at {targetPos}");
        }

        protected CombatAbility GetBestAbility(Combatant self, CombatGrid grid,
                                                 Combatant target)
        {
            // Prefer recharge ability if available and in range
            var recharge = self.Recharges.FirstOrDefault(a => a.IsAvailable);
            if (recharge != null) return recharge;

            // Pick at-will that can reach target
            return self.AtWills.FirstOrDefault();
        }

        protected int GetAbilityRange(CombatAbility ability)
        {
            if (ability == null) return 1;
            // Ranged abilities — check for Range property in description
            if (!string.IsNullOrEmpty(ability.Description) &&
                ability.Description.Contains("spaces"))
                return 10; // default ranged range
            return 1; // default melee
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // AI_MINDLESS
    // Move toward nearest target. Attack if adjacent. Never retreats.
    // Used by unintelligent creatures reacting to stimuli.
    // ─────────────────────────────────────────────────────────────────────────

    public class AI_Mindless : IAIBehaviour
    {
        public AIDecision Decide(Combatant self, CombatGrid grid,
                                  List<Combatant> enemies, List<Combatant> allies)
        {
            var selfPos = grid.GetPosition(self);

            // React to whatever last hurt it — for now, nearest enemy
            var target = grid.GetNearest(self, enemies);
            if (target == null) return AIDecision.MakeWait("Nothing to react to");

            var targetPos = grid.GetPosition(target);

            // If adjacent — attack
            if (selfPos.IsAdjacent(targetPos))
            {
                var atWill = self.AtWills.FirstOrDefault();
                if (atWill != null)
                    return AIDecision.MakeAttack(target, atWill, "Adjacent — attacking");
            }

            // Move toward nearest
            return AIDecision.MakeMove(selfPos.StepToward(targetPos), target,
                "Moving toward nearest stimulus");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // AI_PREDATOR
    // Targets the most isolated enemy (fewest allies adjacent).
    // Disengages if bloodied — preserves self.
    // ─────────────────────────────────────────────────────────────────────────

    public class AI_Predator : IAIBehaviour
    {
        public AIDecision Decide(Combatant self, CombatGrid grid,
                                  List<Combatant> enemies, List<Combatant> allies)
        {
            var selfPos = grid.GetPosition(self);

            // If bloodied — retreat toward allies
            if (self.IsBloodied)
            {
                var nearestAlly = grid.GetNearest(self, allies);
                if (nearestAlly != null)
                {
                    var allyPos = grid.GetPosition(nearestAlly);
                    return AIDecision.MakeRetreat(selfPos.StepToward(allyPos),
                        "Bloodied — retreating to allies");
                }
            }

            // Target the most isolated enemy (fewest ally neighbours)
            var target = enemies
                .Where(e => e.IsAlive && !e.IsDowned && grid.IsOnGrid(e))
                .OrderBy(e => grid.GetAdjacentTo(e)
                    .Count(a => enemies.Contains(a))) // fewer enemy allies = more isolated
                .ThenBy(e => selfPos.DistanceTo(grid.GetPosition(e)))
                .FirstOrDefault();

            if (target == null) return AIDecision.MakeWait("No suitable prey");

            var targetPos = grid.GetPosition(target);
            var ability   = self.AtWills.FirstOrDefault();
            if (ability == null) return AIDecision.MakeWait("No abilities");

            // If in range — attack
            if (selfPos.DistanceTo(targetPos) <= 1)
                return AIDecision.MakeAttack(target, ability,
                    $"Isolated prey: {target.Name}");

            return AIDecision.MakeMove(selfPos.StepToward(targetPos), target,
                $"Stalking isolated {target.Name}");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // AI_PREY
    // Attacks if cornered (no escape path). Otherwise retreats.
    // Used by Foragers — doesn't want to fight.
    // ─────────────────────────────────────────────────────────────────────────

    public class AI_Prey : IAIBehaviour
    {
        public AIDecision Decide(Combatant self, CombatGrid grid,
                                  List<Combatant> enemies, List<Combatant> allies)
        {
            var selfPos = grid.GetPosition(self);

            // Find nearest enemy
            var nearestEnemy = grid.GetNearest(self, enemies);
            if (nearestEnemy == null) return AIDecision.MakeWait("No threats");

            var enemyPos = grid.GetPosition(nearestEnemy);

            // Try to find a retreat direction — away from nearest enemy
            GridPosition retreatPos = selfPos;
            int dx = selfPos.X - enemyPos.X;
            int dy = selfPos.Y - enemyPos.Y;
            int sx = dx == 0 ? 0 : (dx > 0 ? 1 : -1);
            int sy = dy == 0 ? 0 : (dy > 0 ? 1 : -1);
            var candidate = new GridPosition(selfPos.X + sx, selfPos.Y + sy);

            if (grid.IsPassable(candidate))
            {
                return AIDecision.MakeRetreat(candidate, "Fleeing from threat");
            }

            // Cornered — fight back
            var ability = self.AtWills.FirstOrDefault();
            if (ability != null && selfPos.DistanceTo(enemyPos) <= 1)
                return AIDecision.MakeAttack(nearestEnemy, ability, "Cornered — fighting back");

            return AIDecision.MakeWait("Cornered but can't attack");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // AI_SCOUT
    // Attack once then try to disengage. Uses pheromone burst if available.
    // If bloodied, prioritises escape over attack.
    // ─────────────────────────────────────────────────────────────────────────

    public class AI_Scout : IAIBehaviour
    {
        public AIDecision Decide(Combatant self, CombatGrid grid,
                                  List<Combatant> enemies, List<Combatant> allies)
        {
            var selfPos = grid.GetPosition(self);

            // Bloodied — flee immediately
            if (self.IsBloodied)
            {
                var nearestEnemy = grid.GetNearest(self, enemies);
                if (nearestEnemy != null)
                {
                    var ePos = grid.GetPosition(nearestEnemy);
                    int dx = selfPos.X - ePos.X;
                    int dy = selfPos.Y - ePos.Y;
                    int sx = dx == 0 ? 0 : (dx > 0 ? 1 : -1);
                    int sy = dy == 0 ? 0 : (dy > 0 ? 1 : -1);
                    var flee = new GridPosition(selfPos.X + sx, selfPos.Y + sy);
                    if (grid.IsPassable(flee))
                        return AIDecision.MakeRetreat(flee, "Scout bloodied — fleeing");
                }
            }

            // Use pheromone burst (recharge) if available — even at range
            var recharge = self.Recharges.FirstOrDefault(a => a.IsAvailable);
            if (recharge != null)
            {
                var burstTarget = grid.GetNearest(self, enemies);
                if (burstTarget != null)
                {
                    recharge.IsAvailable = false;
                    return AIDecision.MakeAttack(burstTarget, recharge,
                        "Scout uses Pheromone Burst!");
                }
            }

            // Attack nearest if adjacent, then try to back away
            var target = grid.GetNearest(self, enemies);
            if (target == null) return AIDecision.MakeWait("No targets");

            var targetPos = grid.GetPosition(target);
            if (selfPos.IsAdjacent(targetPos))
            {
                var atWill = self.AtWills.FirstOrDefault();
                if (atWill != null)
                    return AIDecision.MakeAttack(target, atWill, "Scout attacks then plans retreat");
            }

            // Move into range
            return AIDecision.MakeMove(selfPos.StepToward(targetPos), target,
                "Scout moving to attack range");
        }
    }
}
