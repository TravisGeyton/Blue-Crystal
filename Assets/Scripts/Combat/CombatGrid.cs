using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// The tactical combat grid.
    /// Stores occupancy, handles movement, adjacency, flanking, and area targeting.
    /// All game rules that reference position go through here.
    /// </summary>
    public class CombatGrid
    {
        // ── Dimensions ────────────────────────────────────────────────────────
        public readonly int Width;
        public readonly int Height;

        // ── Occupancy ─────────────────────────────────────────────────────────
        private readonly Combatant[,] _occupants;
        private readonly Dictionary<Combatant, GridPosition> _positions
            = new Dictionary<Combatant, GridPosition>();

        // ── Constructor ───────────────────────────────────────────────────────

        /// <summary>The battlemap: terrain per cell and spawn zones (terrain pass 1).</summary>
        public readonly BattleMap Map;

        public CombatGrid(BattleMap map)
        {
            Map    = map;
            Width  = map.Width;
            Height = map.Height;
            _occupants = new Combatant[Width, Height];
        }

        /// <summary>The open field: every cell Open, no spawn zones.</summary>
        public CombatGrid(int width, int height) : this(BattleMap.OpenField(width, height)) { }

        public Terrain TerrainAt(GridPosition p) => Map.At(p.X, p.Y);

        // ── Placement ─────────────────────────────────────────────────────────

        /// <summary>Place a combatant at a position. Returns false if cell is occupied.</summary>
        public bool Place(Combatant combatant, GridPosition pos)
        {
            if (!IsInBounds(pos)) return false;
            if (_occupants[pos.X, pos.Y] != null) return false;

            // Remove from old position if already on grid
            if (_positions.TryGetValue(combatant, out var oldPos))
                _occupants[oldPos.X, oldPos.Y] = null;

            _occupants[pos.X, pos.Y] = combatant;
            _positions[combatant] = pos;
            return true;
        }

        /// <summary>Remove a combatant from the grid (on death).</summary>
        public void Remove(Combatant combatant)
        {
            if (_positions.TryGetValue(combatant, out var pos))
            {
                _occupants[pos.X, pos.Y] = null;
                _positions.Remove(combatant);
            }
        }

        // ── Queries ───────────────────────────────────────────────────────────

        public bool IsInBounds(GridPosition pos)
            => pos.X >= 0 && pos.X < Width && pos.Y >= 0 && pos.Y < Height;

        public bool IsOccupied(GridPosition pos)
            => IsInBounds(pos) && _occupants[pos.X, pos.Y] != null;

        public bool IsPassable(GridPosition pos)
            => IsInBounds(pos) && _occupants[pos.X, pos.Y] == null;

        public Combatant GetOccupant(GridPosition pos)
            => IsInBounds(pos) ? _occupants[pos.X, pos.Y] : null;

        public bool TryGetPosition(Combatant combatant, out GridPosition pos)
            => _positions.TryGetValue(combatant, out pos);

        public GridPosition GetPosition(Combatant combatant)
            => _positions.TryGetValue(combatant, out var pos) ? pos : new GridPosition(-1, -1);

        public bool IsOnGrid(Combatant combatant)
            => _positions.ContainsKey(combatant);

        // ── Range & Adjacency ─────────────────────────────────────────────────

        /// <summary>
        /// Whether attacker can reach target with an attack of given melee range.
        /// Melee 1 = adjacent, Melee 2 = within 2, etc.
        /// </summary>
        public bool IsInMeleeRange(Combatant attacker, Combatant target, int range = 1)
        {
            if (!TryGetPosition(attacker, out var aPos)) return false;
            if (!TryGetPosition(target,   out var tPos)) return false;
            return aPos.DistanceTo(tPos) <= range;
        }

        /// <summary>
        /// Whether attacker can reach target with a ranged attack.
        /// Uses Chebyshev distance, no line-of-sight check (flat grid, no terrain yet).
        /// </summary>
        public bool IsInRangedRange(Combatant attacker, Combatant target, int maxRange)
        {
            if (!TryGetPosition(attacker, out var aPos)) return false;
            if (!TryGetPosition(target,   out var tPos)) return false;
            return aPos.DistanceTo(tPos) <= maxRange;
        }

        // ── Flanking ──────────────────────────────────────────────────────────

        /// <summary>
        /// Returns true if `attacker` has Combat Superiority from flanking against `target`.
        /// Flanking requires an ally on the opposite side of the target from the attacker.
        /// Uses Chebyshev adjacency — attacker must be adjacent to target.
        /// </summary>
        public bool HasFlankingBonus(Combatant attacker, Combatant target, List<Combatant> allies)
        {
            if (!TryGetPosition(attacker, out var aPos)) return false;
            if (!TryGetPosition(target,   out var tPos)) return false;
            if (!attacker.CanFlank) return false;   // Stunned / Blinded cannot flank (VoL §7)

            // Attacker must be adjacent
            if (aPos.DistanceTo(tPos) > 1) return false;

            // Check if any ally occupies a flanking position
            foreach (var ally in allies)
            {
                if (ally == attacker || !ally.CanFlank) continue;
                if (!TryGetPosition(ally, out var allyPos)) continue;
                if (allyPos.DistanceTo(tPos) > 1) continue;

                // Ally must be on the opposite side — check the 3-space flanking zone
                if (IsFlankingPosition(aPos, tPos, allyPos))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Determines if allyPos is in the flanking zone relative to attackerPos and targetPos.
        /// The flanking zone is the 3 spaces on the opposite side of the target from the attacker.
        /// </summary>
        private bool IsFlankingPosition(GridPosition attackerPos, GridPosition targetPos,
                                         GridPosition allyPos)
        {
            // Vector from target to attacker
            int dx = attackerPos.X - targetPos.X;
            int dy = attackerPos.Y - targetPos.Y;

            // Opposite direction from target
            int ox = targetPos.X - dx;
            int oy = targetPos.Y - dy;

            // The flanking zone is the opposite position plus its two diagonal neighbours
            var flankZone = new[]
            {
                new GridPosition(ox, oy),
                new GridPosition(ox + (dy == 0 ? 0 : 1), oy + (dx == 0 ? 0 : 1)),
                new GridPosition(ox - (dy == 0 ? 0 : 1), oy - (dx == 0 ? 0 : 1)),
            };

            return flankZone.Any(p => p == allyPos);
        }

        // ── Area Targeting ────────────────────────────────────────────────────

        /// <summary>
        /// Returns all combatants within a Close Burst X centred on the origin combatant.
        /// Does not include the origin combatant unless specified.
        /// </summary>
        public List<Combatant> GetCloseBurst(Combatant origin, int radius,
                                              bool includeSelf = false)
        {
            if (!TryGetPosition(origin, out var oPos)) return new List<Combatant>();
            return GetAllInRadius(oPos, radius)
                .Where(c => includeSelf || c != origin)
                .ToList();
        }

        /// <summary>
        /// Close Blast N (pass 8a): an N×N square adjacent to the origin, on whichever side the user chooses.
        /// Every placement whose squares exclude the origin and touch it (Chebyshev 1, diagonals included) is
        /// a candidate. The choice (the AI's): the most creatures for which `counts` is true; ties go to a
        /// placement holding `prefer`, then to the first in scan order. Squares off the grid hold nobody.
        /// </summary>
        public List<GridPosition> BestBlast(Combatant origin, int n, System.Func<Combatant, bool> counts, Combatant prefer)
        {
            if (!TryGetPosition(origin, out var o)) return new List<GridPosition>();
            List<GridPosition> best = null; int bestScore = -1;
            for (int x0 = o.X - n; x0 <= o.X + 1; x0++)
            for (int y0 = o.Y - n; y0 <= o.Y + 1; y0++)
            {
                var cells = new List<GridPosition>();
                int near = int.MaxValue;
                for (int x = x0; x < x0 + n; x++)
                for (int y = y0; y < y0 + n; y++)
                {
                    var p = new GridPosition(x, y);
                    near = Mathf.Min(near, p.DistanceTo(o));
                    cells.Add(p);
                }
                if (near != 1) continue;   // must not contain the origin, must touch it
                int score = Score(cells, counts, prefer);
                if (score > bestScore) { best = cells; bestScore = score; }
            }
            return best ?? new List<GridPosition>();
        }

        /// <summary>
        /// Line N (pass 8a): N squares in a straight line from the origin (not including it). Candidate
        /// lines run from the origin through each creature within N for which `counts` is true, extended to
        /// N squares (Bresenham), stopping at the grid edge. The choice (the AI's): the most such creatures;
        /// ties go to a line through `prefer`, then to the first candidate.
        /// </summary>
        public List<GridPosition> BestLine(Combatant origin, int n, System.Func<Combatant, bool> counts, Combatant prefer)
        {
            if (!TryGetPosition(origin, out var o)) return new List<GridPosition>();
            List<GridPosition> best = null; int bestScore = -1;
            foreach (var c in GetAllInRadius(o, n).Where(c => c != origin && counts(c)))
            {
                var t = _positions[c];
                int dx = t.X - o.X, dy = t.Y - o.Y, k = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
                var end = new GridPosition(o.X + Mathf.RoundToInt(dx * (float)n / k), o.Y + Mathf.RoundToInt(dy * (float)n / k));
                var cells = LineCells(o, end, n);
                if (!cells.Contains(t)) cells = LineCells(o, t, n);   // rounding missed it: aim at it exactly
                int score = Score(cells, counts, prefer);
                if (score > bestScore) { best = cells; bestScore = score; }
            }
            return best ?? new List<GridPosition>();
        }

        /// <summary>Bresenham from `from` toward `to` (then onward in the same direction), up to n in-bounds squares, `from` excluded.</summary>
        public List<GridPosition> LineCells(GridPosition from, GridPosition to, int n)
        {
            var cells = new List<GridPosition>();
            int dx = Mathf.Abs(to.X - from.X), dy = -Mathf.Abs(to.Y - from.Y);
            int sx = from.X < to.X ? 1 : -1, sy = from.Y < to.Y ? 1 : -1, err = dx + dy;
            int x = from.X, y = from.Y;
            if (dx == 0 && dy == 0) return cells;
            while (cells.Count < n)
            {
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x += sx; }
                if (e2 <= dx) { err += dx; y += sy; }
                var p = new GridPosition(x, y);
                if (!IsInBounds(p)) break;
                cells.Add(p);
            }
            return cells;
        }

        /// <summary>Two points per counted creature, one for holding `prefer` (the tie-break).</summary>
        int Score(List<GridPosition> cells, System.Func<Combatant, bool> counts, Combatant prefer)
        {
            int score = 0;
            foreach (var p in cells)
            {
                var occ = GetOccupant(p);
                if (occ == null || !occ.IsAlive || !counts(occ)) continue;
                score += 2;
                if (occ == prefer) score += 1;
            }
            return score;
        }

        /// <summary>
        /// Living creatures within `reach` of a combatant, nearest scan first: reach 1 in Neighbours() order
        /// (as GetAdjacentTo), farther reaches in GetAllInRadius order. For "one or two targets" abilities.
        /// </summary>
        public List<Combatant> GetWithin(Combatant c, int reach)
        {
            if (!TryGetPosition(c, out var pos)) return new List<Combatant>();
            return reach <= 1 ? GetAdjacent(pos) : GetAllInRadius(pos, reach).Where(o => o != c).ToList();
        }

        /// <summary>
        /// Returns all combatants within a Burst X centred on a target position.
        /// </summary>
        public List<Combatant> GetBurst(GridPosition centre, int radius)
            => GetAllInRadius(centre, radius);

        /// <summary>
        /// Returns all combatants within radius of a position (Chebyshev).
        /// </summary>
        private List<Combatant> GetAllInRadius(GridPosition centre, int radius)
        {
            var result = new List<Combatant>();
            for (int x = centre.X - radius; x <= centre.X + radius; x++)
            for (int y = centre.Y - radius; y <= centre.Y + radius; y++)
            {
                var pos = new GridPosition(x, y);
                if (!IsInBounds(pos)) continue;
                var occ = _occupants[x, y];
                if (occ != null && occ.IsAlive) result.Add(occ);
            }
            return result;
        }

        // ── Movement ──────────────────────────────────────────────────────────

        /// <summary>
        /// Move a combatant up to `speed` spaces toward `targetPos`.
        /// If the direct path is blocked by another combatant, tries alternative
        /// adjacent cells rather than stopping dead.
        /// Returns the path taken (list of positions moved through).
        /// </summary>
        /// <param name="beforeLeave">Called with the square about to be left, before each step;
        /// return false to stop (the runner resolves Opportunity Attacks here).</param>
        public List<GridPosition> MoveToward(Combatant mover, GridPosition targetPos,
                                              int speed, int stopAtRange = 1,
                                              System.Func<GridPosition, bool> beforeLeave = null)
        {
            var path = new List<GridPosition>();
            if (!TryGetPosition(mover, out var current)) return path;

            int remaining = speed;
            while (remaining > 0 && current.DistanceTo(targetPos) > stopAtRange)
            {
                var next = BestStepToward(current, targetPos);
                if (next == current) break; // fully blocked — no passable neighbours
                if (beforeLeave != null && !beforeLeave(current)) break;

                // Move one step
                _occupants[current.X, current.Y] = null;
                _occupants[next.X, next.Y] = mover;
                _positions[mover] = next;
                path.Add(next);
                current = next;
                remaining--;
            }
            return path;
        }

        /// <summary>
        /// Move a combatant up to `speed` spaces directly away from `threat`, stopping once it is
        /// `stopAtDistance` away. Each step takes the passable neighbour that most increases the
        /// distance (ties: lowest X, then lowest Y, so runs replay). Returns the path taken.
        /// </summary>
        /// <param name="beforeLeave">Called with the square about to be left, before each step;
        /// return false to stop (the runner resolves Opportunity Attacks here).</param>
        public List<GridPosition> MoveAwayFrom(Combatant mover, GridPosition threat,
                                                int speed, int stopAtDistance,
                                                System.Func<GridPosition, bool> beforeLeave = null)
        {
            var path = new List<GridPosition>();
            if (!TryGetPosition(mover, out var current)) return path;

            int remaining = speed;
            while (remaining > 0 && current.DistanceTo(threat) < stopAtDistance)
            {
                int here = current.DistanceTo(threat);
                var options = current.Neighbours()
                    .Where(p => IsPassable(p) && p.DistanceTo(threat) > here)
                    .OrderByDescending(p => p.DistanceTo(threat))
                    .ThenBy(p => p.X).ThenBy(p => p.Y)
                    .ToList();
                if (options.Count == 0) break; // cornered
                if (beforeLeave != null && !beforeLeave(current)) break;

                var next = options[0];
                _occupants[current.X, current.Y] = null;
                _occupants[next.X, next.Y] = mover;
                _positions[mover] = next;
                path.Add(next);
                current = next;
                remaining--;
            }
            return path;
        }

        /// <summary>The nearest in-bounds position.</summary>
        public GridPosition Clamp(GridPosition p)
            => new GridPosition(Mathf.Clamp(p.X, 0, Width - 1), Mathf.Clamp(p.Y, 0, Height - 1));

        /// <summary>
        /// Returns the best passable step from `from` toward `target`.
        /// Tries the direct step first, then all 8 neighbours ordered by distance to target.
        /// Returns `from` unchanged if no passable neighbour exists.
        /// </summary>
        private GridPosition BestStepToward(GridPosition from, GridPosition target)
        {
            // Try direct step first
            var direct = from.StepToward(target);
            if (IsPassable(direct)) return direct;

            // Direct is blocked — try all 8 neighbours ordered by proximity to target
            var candidates = from.Neighbours()
                .Where(p => IsInBounds(p) && IsPassable(p))
                .OrderBy(p => p.DistanceTo(target))
                .ToList();

            if (candidates.Count > 0) return candidates[0];

            // Fully surrounded — can't move
            return from;
        }

        /// <summary>
        /// Apply forced movement (Push/Pull/Slide) to a combatant.
        /// Push = away from source, Pull = toward source, Slide = any direction.
        /// Restrained combatants cannot be force-moved.
        /// Returns actual spaces moved. `prevented` = spaces a collision stopped (VoL §5): only a
        /// creature in the way (`blocker`). The grid edge is not a wall: movement off it simply stops,
        /// no collision (RULED 2026-12-12). A Pull/Slide that reaches the square next to its source
        /// has simply arrived — not a collision either.
        /// </summary>
        public int ForcedMove(Combatant target, GridPosition source,
                               string moveType, int spaces, out int prevented, out Combatant blocker)
        {
            prevented = 0; blocker = null;
            if (target.HasCondition("Restrained")) return 0;
            if (!TryGetPosition(target, out var tPos)) return 0;

            int moved = 0;
            var current = tPos;

            for (int i = 0; i < spaces; i++)
            {
                GridPosition next;
                if (moveType == "Push")
                {
                    // Away from source
                    int dx = current.X - source.X;
                    int dy = current.Y - source.Y;
                    int sx = dx == 0 ? 0 : (dx > 0 ? 1 : -1);
                    int sy = dy == 0 ? 0 : (dy > 0 ? 1 : -1);
                    next = new GridPosition(current.X + sx, current.Y + sy);
                }
                else if (moveType == "Pull")
                {
                    next = current.StepToward(source);
                }
                else // Slide
                {
                    // Default slide: same direction as last step (or away from source)
                    next = current.StepToward(source);
                }

                if (!IsInBounds(next)) break;   // the edge stops it; no collision (VoL §5)
                if (!IsPassable(next))
                {
                    bool arrived = moveType != "Push" && (next == source || current.DistanceTo(source) <= 1);
                    if (!arrived)
                    {
                        prevented = spaces - i;
                        blocker   = GetOccupant(next);   // never null here: in bounds and occupied
                    }
                    break;
                }

                _occupants[current.X, current.Y] = null;
                _occupants[next.X, next.Y] = target;
                _positions[target] = next;
                current = next;
                moved++;
            }
            return moved;
        }

        // ── Nearest Target ────────────────────────────────────────────────────

        /// <summary>
        /// Finds the nearest living combatant from a list, by grid distance.
        /// </summary>
        public Combatant GetNearest(Combatant from, List<Combatant> candidates)
        {
            if (!TryGetPosition(from, out var fromPos)) return null;
            return candidates
                .Where(c => c.IsAlive && IsOnGrid(c))   // Downed creatures count (RULES_GAP X.8)
                .OrderBy(c => fromPos.DistanceTo(GetPosition(c)))
                .FirstOrDefault();
        }

        /// <summary>
        /// Returns all living combatants adjacent to a position.
        /// </summary>
        public List<Combatant> GetAdjacent(GridPosition pos)
        {
            var result = new List<Combatant>();
            foreach (var n in pos.Neighbours())
            {
                if (!IsInBounds(n)) continue;
                var occ = _occupants[n.X, n.Y];
                if (occ != null && occ.IsAlive) result.Add(occ);
            }
            return result;
        }

        /// <summary>
        /// Returns all living combatants adjacent to a combatant.
        /// </summary>
        public List<Combatant> GetAdjacentTo(Combatant c)
        {
            if (!TryGetPosition(c, out var pos)) return new List<Combatant>();
            return GetAdjacent(pos);
        }

        // ── Debug ─────────────────────────────────────────────────────────────

        public string DebugDump()
        {
            var sb = new System.Text.StringBuilder();
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    var occ = _occupants[x, y];
                    sb.Append(occ == null ? "." : occ.Name.Substring(0, 1));
                    sb.Append(" ");
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
