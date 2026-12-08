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
        /// The CombatRunner executes the decision. An Attack decision means "close to the
        /// ability's reach with the Move action if needed, then attack" — return Attack whenever
        /// the monster wants to fight, even when the target is out of reach.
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
        /// <summary>For Move/Retreat: stop this many spaces from MoveDestination (0 = on it).</summary>
        public int           StopAtRange = 1;

        public static AIDecision MakeAttack(Combatant target, CombatAbility ability, string reason)
            => new AIDecision { Action=ActionType.Attack, Target=target, Ability=ability, Reasoning=reason };

        public static AIDecision MakeMove(GridPosition dest, Combatant toward, string reason)
            => new AIDecision { Action=ActionType.Move, MoveDestination=dest, Target=toward, Reasoning=reason };

        public static AIDecision MakeRetreat(GridPosition dest, string reason, int stopAtRange = 0)
            => new AIDecision { Action=ActionType.Retreat, MoveDestination=dest, Reasoning=reason, StopAtRange=stopAtRange };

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
    // SHARED HELPERS
    // ─────────────────────────────────────────────────────────────────────────

    public static class AIUtil
    {
        /// <summary>
        /// The ability a monster uses this turn: a ready cooldown ability first, else an at-will.
        /// Artillery prefers ranged: ready ranged CD, ranged at-will, then melee CD, melee at-will.
        /// </summary>
        public static CombatAbility BestAbility(Combatant self)
        {
            var ready = self.CooldownAbilities.Where(a => !a.IsOnCooldown).ToList();
            if (self.Role == "Artillery")
                return ready.FirstOrDefault(a => a.IsRanged)
                    ?? self.AtWills.FirstOrDefault(a => a.IsRanged)
                    ?? ready.FirstOrDefault()
                    ?? self.AtWills.FirstOrDefault();
            return ready.FirstOrDefault() ?? self.AtWills.FirstOrDefault();
        }

        /// <summary>A point `speed` spaces directly away from `threat`, clamped to the grid.</summary>
        public static GridPosition FleePoint(CombatGrid grid, GridPosition self, GridPosition threat, int speed)
        {
            int dx = self.X - threat.X, dy = self.Y - threat.Y;
            int sx = dx == 0 ? 0 : (dx > 0 ? 1 : -1);
            int sy = dy == 0 ? 0 : (dy > 0 ? 1 : -1);
            return grid.Clamp(new GridPosition(self.X + sx * speed, self.Y + sy * speed));
        }

        public static string RangeReason(GridPosition self, GridPosition target, Combatant t, CombatAbility a)
        {
            int d = self.DistanceTo(target);
            return d <= a.Reach
                ? $"In range of {t.Name}, using {a.Name}"
                : $"Closing on {t.Name} ({d} away, reach {a.Reach}) to use {a.Name}";
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // AI_AGGRESSIVE
    // Close on the nearest enemy and attack. No retreating.
    // Used by Soldiers.
    // ─────────────────────────────────────────────────────────────────────────

    public class AI_Aggressive : IAIBehaviour
    {
        public AIDecision Decide(Combatant self, CombatGrid grid,
                                  List<Combatant> enemies, List<Combatant> allies)
        {
            var target = grid.GetNearest(self, enemies);
            if (target == null) return AIDecision.MakeWait("No targets");

            var ability = AIUtil.BestAbility(self);
            if (ability == null) return AIDecision.MakeWait("No abilities");

            return AIDecision.MakeAttack(target, ability,
                AIUtil.RangeReason(grid.GetPosition(self), grid.GetPosition(target), target, ability));
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // AI_MINDLESS
    // Close on the nearest target and attack with its first at-will. Never retreats.
    // Used by unintelligent creatures reacting to stimuli.
    // ─────────────────────────────────────────────────────────────────────────

    public class AI_Mindless : IAIBehaviour
    {
        public AIDecision Decide(Combatant self, CombatGrid grid,
                                  List<Combatant> enemies, List<Combatant> allies)
        {
            // React to whatever last hurt it — for now, nearest enemy
            var target = grid.GetNearest(self, enemies);
            if (target == null) return AIDecision.MakeWait("Nothing to react to");

            var targetPos = grid.GetPosition(target);
            var atWill = self.AtWills.FirstOrDefault();
            if (atWill == null)
                return AIDecision.MakeMove(targetPos, target, "Moving toward nearest stimulus");

            return AIDecision.MakeAttack(target, atWill,
                AIUtil.RangeReason(grid.GetPosition(self), targetPos, target, atWill));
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
                    return AIDecision.MakeRetreat(grid.GetPosition(nearestAlly),
                        "Bloodied — retreating to allies", stopAtRange: 1);
            }

            // Target the most isolated enemy (fewest ally neighbours)
            var target = enemies
                .Where(e => e.IsAlive && !e.IsDowned && grid.IsOnGrid(e))
                .OrderBy(e => grid.GetAdjacentTo(e)
                    .Count(a => enemies.Contains(a))) // fewer enemy allies = more isolated
                .ThenBy(e => selfPos.DistanceTo(grid.GetPosition(e)))
                .FirstOrDefault();

            if (target == null) return AIDecision.MakeWait("No suitable prey");

            var ability = AIUtil.BestAbility(self);
            if (ability == null) return AIDecision.MakeWait("No abilities");

            return AIDecision.MakeAttack(target, ability,
                $"Isolated prey: {AIUtil.RangeReason(selfPos, grid.GetPosition(target), target, ability)}");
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

            // Retreat away from the nearest enemy if the first step is open
            int dx = selfPos.X - enemyPos.X;
            int dy = selfPos.Y - enemyPos.Y;
            int sx = dx == 0 ? 0 : (dx > 0 ? 1 : -1);
            int sy = dy == 0 ? 0 : (dy > 0 ? 1 : -1);
            var candidate = new GridPosition(selfPos.X + sx, selfPos.Y + sy);

            if (grid.IsPassable(candidate))
                return AIDecision.MakeRetreat(AIUtil.FleePoint(grid, selfPos, enemyPos, self.Speed),
                    "Fleeing from threat");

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
                        return AIDecision.MakeRetreat(AIUtil.FleePoint(grid, selfPos, ePos, self.Speed),
                            "Scout bloodied — fleeing");
                }
            }

            // Use pheromone burst (cooldown) if ready — even at range
            var burst = self.CooldownAbilities.FirstOrDefault(a => !a.IsOnCooldown);
            if (burst != null)
            {
                var burstTarget = grid.GetNearest(self, enemies);
                if (burstTarget != null)
                    return AIDecision.MakeAttack(burstTarget, burst, "Scout uses Pheromone Burst!");
            }

            // Close on the nearest and attack
            var target = grid.GetNearest(self, enemies);
            if (target == null) return AIDecision.MakeWait("No targets");

            var targetPos = grid.GetPosition(target);
            var atWill = self.AtWills.FirstOrDefault();
            if (atWill == null)
                return AIDecision.MakeMove(targetPos, target, "Scout moving to attack range");

            return AIDecision.MakeAttack(target, atWill,
                AIUtil.RangeReason(selfPos, targetPos, target, atWill));
        }
    }
}
