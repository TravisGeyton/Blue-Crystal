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
        /// <summary>Squares of movement it costs to enter: 2 for difficult terrain (VOL_RULES §5), else 1.</summary>
        public int MoveCost(GridPosition p) => TerrainRules.IsDifficult(TerrainAt(p)) ? 2 : 1;
        /// <summary>A walking step from a to the adjacent b: nobody in b, and Map.CanStep (terrain; a closed Door counts —
        /// the walker opens it on the way, see DoorOpener).</summary>
        public bool CanStep(GridPosition a, GridPosition b) => IsInBounds(b) && _occupants[b.X, b.Y] == null && Map.CanStep(a, b);

        /// <summary>A walking step for `mover` (VOL_RULES §5, RULED 2026-12-29): an ally's square may be passed through, an
        /// enemy's never. Passing is not ending: see CanEnd. mover null = every creature blocks (CanStep).</summary>
        public bool CanPass(Combatant mover, GridPosition a, GridPosition b)
        {
            if (!IsInBounds(b) || !Map.CanStep(a, b)) return false;
            var o = _occupants[b.X, b.Y];
            return o == null || o == mover || (mover != null && o.IsPlayerCharacter == mover.IsPlayerCharacter);
        }

        /// <summary>`mover` may end its movement in p: nobody else is there.</summary>
        public bool CanEnd(Combatant mover, GridPosition p)
            => IsInBounds(p) && (_occupants[p.X, p.Y] == null || _occupants[p.X, p.Y] == mover);

        /// <summary>
        /// Asked when a walker's next step is a closed Door (terrain pass 2): return true if it opens it (the runner spends its
        /// Simple Action); the square becomes Open and the step goes ahead. Null or false: the walker stops in front of it.
        /// </summary>
        public System.Func<Combatant, GridPosition, bool> DoorOpener;

        // ── Chokepoints (terrain pass 2) ──────────────────────────────────────

        bool Shut(int x, int y) => Map.InBounds(x, y) && TerrainRules.BlocksMove(Map.At(x, y)) && Map.At(x, y) != Terrain.Door;

        /// <summary>A doorway or a 1-wide passage square: walkable (a Door counts), with blocking terrain on both sides
        /// along one axis (west and east, or north and south). The map edge is not a side.</summary>
        public bool IsPassage(GridPosition p)
        {
            if (!IsInBounds(p)) return false;
            var t = TerrainAt(p);
            if (t != Terrain.Door && TerrainRules.BlocksMove(t)) return false;
            return (Shut(p.X - 1, p.Y) && Shut(p.X + 1, p.Y)) || (Shut(p.X, p.Y - 1) && Shut(p.X, p.Y + 1));
        }

        /// <summary>A square to hold: a passage/doorway square, or its mouth (a walkable square orthogonally next to one that is not one itself).</summary>
        public bool IsChokepoint(GridPosition p)
        {
            if (!IsInBounds(p) || TerrainRules.BlocksMove(TerrainAt(p))) return false;
            if (IsPassage(p)) return true;
            return new[] { new GridPosition(p.X + 1, p.Y), new GridPosition(p.X - 1, p.Y), new GridPosition(p.X, p.Y + 1), new GridPosition(p.X, p.Y - 1) }
                   .Any(IsPassage);
        }

        /// <summary>Walking distance (terrain only, doors passable) from `from` to every square.</summary>
        public int[,] WalkDistances(GridPosition from) => Costs(from, out _, creaturesBlock: false);

        // ── Placement ─────────────────────────────────────────────────────────

        /// <summary>Place a combatant at a position. Returns false if cell is occupied.</summary>
        public bool Place(Combatant combatant, GridPosition pos)
        {
            if (!IsInBounds(pos)) return false;
            if (_occupants[pos.X, pos.Y] != null) return false;
            if (TerrainRules.BlocksMove(TerrainAt(pos))) return false;   // Wall, Obstacle, DeepWater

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

        /// <summary>In bounds, nobody there, and terrain a creature can enter (not Wall, Obstacle or DeepWater).</summary>
        public bool IsPassable(GridPosition pos)
            => IsInBounds(pos) && _occupants[pos.X, pos.Y] == null && !TerrainRules.BlocksMove(TerrainAt(pos));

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

        /// <summary>Whether attacker can reach target with a ranged attack: Chebyshev distance and line of sight.</summary>
        public bool IsInRangedRange(Combatant attacker, Combatant target, int maxRange)
        {
            if (!TryGetPosition(attacker, out var aPos)) return false;
            if (!TryGetPosition(target,   out var tPos)) return false;
            return aPos.DistanceTo(tPos) <= maxRange && HasLineOfSight(aPos, tPos);
        }

        // ── Line of sight, Cover, Concealment (terrain pass 1) ────────────────

        /// <summary>
        /// Line of sight (and of effect) from square a to square t: from some corner of a, at least one line to a corner of
        /// t is not blocked by a Wall or Obstacle (VoL_Conditions' corner lines; creatures never block sight). Adjacent
        /// squares always see each other.
        /// </summary>
        public bool HasLineOfSight(GridPosition a, GridPosition t)
        {
            if (a.DistanceTo(t) <= 1 || !Map.HasTerrain) return true;
            foreach (var corner in Corners(a))
                if (BlockedLines(corner, a, t, SightBlocker) < 4) return true;
            return false;
        }

        bool SightBlocker(int x, int y) => TerrainRules.BlocksSight(Map.At(x, y));

        /// <summary>
        /// Cover against an attack from square a on the creature in square t (VoL_Conditions, RULED 2026-09-03): the
        /// attacker picks the corner of its square with the fewest blocked lines to the target's four corners (among corners
        /// with line of effect). A line is blocked when it crosses the inside of a Wall or Obstacle, of a creature
        /// `blocksAsCreature` names (the attacker's enemies), or of LowCover adjacent to the target; a line along a
        /// square's edge is not blocked. 1–2 blocked → Cover (2); 3–4 blocked by walls, obstacles or enemies → Superior
        /// Cover (5); low cover alone never gives more than Cover. Returns 0, 2 or 5.
        /// </summary>
        public int CoverPenalty(GridPosition a, GridPosition t, System.Func<Combatant, bool> blocksAsCreature)
        {
            bool Hard(int x, int y)
            {
                if (SightBlocker(x, y)) return true;
                var o = _occupants[x, y];
                return o != null && blocksAsCreature(o);
            }
            bool Any(int x, int y) => Hard(x, y) ||
                (Map.At(x, y) == Terrain.LowCover && new GridPosition(x, y).DistanceTo(t) <= 1);

            int bestAny = int.MaxValue, bestHard = int.MaxValue;
            foreach (var corner in Corners(a))
            {
                if (Map.HasTerrain && BlockedLines(corner, a, t, SightBlocker) == 4 && a.DistanceTo(t) > 1) continue;   // no line of effect from here
                int any = BlockedLines(corner, a, t, Any), hard = BlockedLines(corner, a, t, Hard);
                if (any < bestAny || (any == bestAny && hard < bestHard)) { bestAny = any; bestHard = hard; }
            }
            if (bestAny == int.MaxValue || bestAny == 0) return 0;
            return bestHard >= 3 ? 5 : 2;
        }

        /// <summary>Concealment from the target's square (VoL_Conditions, RULED 2026-09-03): Lightly Obscured → Partial (2);
        /// Heavily Obscured → Partial (2) to an adjacent attacker, Total (5) at range. Melee and ranged attacks only.</summary>
        public int TerrainConcealment(GridPosition a, GridPosition t) => TerrainAt(t) switch
        {
            Terrain.LightObscured => 2,
            Terrain.HeavyObscured => a.DistanceTo(t) <= 1 ? 2 : 5,
            _ => 0,
        };

        static IEnumerable<(double x, double y)> Corners(GridPosition p)
        {
            yield return (p.X, p.Y); yield return (p.X + 1, p.Y); yield return (p.X, p.Y + 1); yield return (p.X + 1, p.Y + 1);
        }

        /// <summary>How many of the 4 lines from `from` to t's corners cross the inside of a square `blocks` names
        /// (the attacker's square a and the target's square t never block).</summary>
        int BlockedLines((double x, double y) from, GridPosition a, GridPosition t, System.Func<int, int, bool> blocks)
        {
            int x0 = Mathf.Min(a.X, t.X), x1 = Mathf.Max(a.X, t.X), y0 = Mathf.Min(a.Y, t.Y), y1 = Mathf.Max(a.Y, t.Y);
            int n = 0;
            foreach (var to in Corners(t))
            {
                bool blocked = false;
                for (int x = x0; x <= x1 && !blocked; x++)
                for (int y = y0; y <= y1 && !blocked; y++)
                {
                    if ((x == a.X && y == a.Y) || (x == t.X && y == t.Y) || !blocks(x, y)) continue;
                    blocked = SegmentCrossesSquare(from.x, from.y, to.x, to.y, x, y);
                }
                if (!blocked) blocked = Pinched(from, to, a, t, blocks);
                if (blocked) n++;
            }
            return n;
        }

        /// <summary>
        /// A line that runs along an edge, or through a corner point, with a blocking square on both sides of it is blocked
        /// (terrain pass 2: no seeing along the seam between a wall and a closed door). One blocking square on one side
        /// still leaves it open, as the rule says.
        /// </summary>
        bool Pinched((double x, double y) from, (double x, double y) to, GridPosition a, GridPosition t, System.Func<int, int, bool> blocks)
        {
            int fx = (int)from.x, fy = (int)from.y, tx = (int)to.x, ty = (int)to.y;
            bool B(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && !(x == a.X && y == a.Y) && !(x == t.X && y == t.Y) && blocks(x, y);
            int dx = tx - fx, dy = ty - fy;
            if (dx == 0 && dy == 0) return false;
            if (dy == 0)   // along a horizontal grid line: the squares above and below each unit of it
            {
                for (int x = System.Math.Min(fx, tx); x < System.Math.Max(fx, tx); x++) if (B(x, fy - 1) && B(x, fy)) return true;
                return false;
            }
            if (dx == 0)
            {
                for (int y = System.Math.Min(fy, ty); y < System.Math.Max(fy, ty); y++) if (B(fx - 1, y) && B(fx, y)) return true;
                return false;
            }
            int g = Gcd(System.Math.Abs(dx), System.Math.Abs(dy)), sx = System.Math.Sign(dx), sy = System.Math.Sign(dy);
            for (int i = 1; i < g; i++)   // the lattice points strictly inside the segment
            {
                int px = fx + dx / g * i, py = fy + dy / g * i;
                bool pinch = sx == sy ? B(px, py - 1) && B(px - 1, py)   // passing (px-1,py-1) → (px,py)
                                      : B(px - 1, py - 1) && B(px, py);  // passing (px,py-1) → (px-1,py)
                if (pinch) return true;
            }
            return false;
        }

        static int Gcd(int a, int b) { while (b != 0) (a, b) = (b, a % b); return a; }

        /// <summary>Does the segment pass through the inside of square (cx, cy)? Running along an edge or touching a corner does not.</summary>
        static bool SegmentCrossesSquare(double x0, double y0, double x1, double y1, int cx, int cy)
        {
            double t0 = 0, t1 = 1, dx = x1 - x0, dy = y1 - y0;
            bool Clip(double p, double q)
            {
                if (System.Math.Abs(p) < 1e-12) return q >= 0;
                double r = q / p;
                if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
                else       { if (r < t0) return false; if (r < t1) t1 = r; }
                return true;
            }
            if (!Clip(-dx, x0 - cx) || !Clip(dx, cx + 1 - x0) || !Clip(-dy, y0 - cy) || !Clip(dy, cy + 1 - y0)) return false;
            if (t1 - t0 < 1e-9) return false;
            double tm = (t0 + t1) / 2, mx = x0 + dx * tm, my = y0 + dy * tm;
            const double e = 1e-9;
            return mx > cx + e && mx < cx + 1 - e && my > cy + e && my < cy + 1 - e;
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
                .Where(c => (includeSelf || c != origin) && HasLineOfSight(oPos, _positions[c]))   // line of effect from the origin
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

        /// <summary>Every Close Blast N placement BestBlast considers (the player chooses among them).</summary>
        public List<List<GridPosition>> BlastPlacements(Combatant origin, int n)
        {
            var all = new List<List<GridPosition>>();
            if (!TryGetPosition(origin, out var o)) return all;
            for (int x0 = o.X - n; x0 <= o.X + 1; x0++)
            for (int y0 = o.Y - n; y0 <= o.Y + 1; y0++)
            {
                var cells = new List<GridPosition>();
                int near = int.MaxValue;
                for (int x = x0; x < x0 + n; x++)
                for (int y = y0; y < y0 + n; y++) { var p = new GridPosition(x, y); near = Mathf.Min(near, p.DistanceTo(o)); cells.Add(p); }
                if (near == 1) all.Add(cells);
            }
            return all;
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
                if (!IsInBounds(p) || TerrainRules.BlocksSight(TerrainAt(p))) break;   // the edge, a Wall or an Obstacle ends the line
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
            return reach <= 1 ? GetAdjacent(pos) : GetAllInRadius(pos, reach).Where(o => o != c && HasLineOfSight(pos, _positions[o])).ToList();
        }

        /// <summary>
        /// Returns all combatants within a Burst X centred on a target position.
        /// </summary>
        public List<Combatant> GetBurst(GridPosition centre, int radius)
            => GetAllInRadius(centre, radius).Where(c => HasLineOfSight(centre, _positions[c])).ToList();   // line of effect from the centre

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
        /// Move a combatant toward `targetPos` until it is within `stopAtRange` (and, beyond 1, has line of sight to it),
        /// spending `speed` squares of movement: entering difficult terrain costs 2 (VOL_RULES §5). The route is the
        /// cheapest path (Dijkstra = A* without a heuristic, on a grid this small) around Walls, Obstacles, DeepWater and
        /// creatures; a diagonal step may not cut a Wall/Obstacle corner. No route to a goal square: it goes to the
        /// reachable square nearest the target by walking distance (creatures ignored), if that is nearer than where it
        /// stands. Returns the squares moved through.
        /// </summary>
        /// <param name="beforeLeave">Called with the square about to be left, before each step;
        /// return false to stop (the runner resolves Opportunity Attacks here).</param>
        public List<GridPosition> MoveToward(Combatant mover, GridPosition targetPos,
                                              int speed, int stopAtRange = 1,
                                              System.Func<GridPosition, bool> beforeLeave = null, bool doors = true)
        {
            var path = new List<GridPosition>();
            if (!TryGetPosition(mover, out var current) || !IsInBounds(targetPos)) return path;   // (-1,-1): the target left the grid
            bool Goal(GridPosition c) => c.DistanceTo(targetPos) <= stopAtRange &&
                                         (c.DistanceTo(targetPos) <= 1 || HasLineOfSight(c, targetPos));
            if (Goal(current)) return path;

            int remaining = speed;
            var route = Route(current, Goal, targetPos, mover, doors);
            for (int i = 0; i < route.Count; i++)
            {
                var next = route[i];
                if (!CanEnd(mover, next))
                {
                    // An ally's square (RULED 2026-12-29): pass through it, never stop in it. The run of allies' squares (and
                    // at most one closed door among them, opened on the way) and the free square after it is one hop: all of
                    // it affordable now, or the mover stays where it is.
                    int j = i, run = 0;
                    while (j < route.Count && (!CanEnd(mover, route[j]) || TerrainAt(route[j]) == Terrain.Door)) j++;
                    if (j >= route.Count) break;
                    var prevCell = current; bool ok = true; int doorsInRun = 0;
                    for (int k = i; k <= j && ok; k++)
                    {
                        ok = CanPass(mover, prevCell, route[k]); run += MoveCost(route[k]); prevCell = route[k];
                        if (TerrainAt(route[k]) == Terrain.Door) doorsInRun++;
                    }
                    if (!ok || run > remaining || doorsInRun > 1) break;
                    if (doorsInRun == 1)
                    {
                        var door = route.Skip(i).Take(j - i + 1).First(c => TerrainAt(c) == Terrain.Door);
                        if (DoorOpener == null || !DoorOpener(mover, door)) break;   // no Simple Action left
                        Map.Cells[door.X, door.Y] = Terrain.Open;
                    }
                    var at = current; bool stopped = false;
                    for (int k = i; k <= j; k++)
                    {
                        // Opportunity Attacks for every square left; the mover's recorded square stays `current` until it
                        // lands, so a mover downed mid-run is left in the last free square it stood in
                        if (beforeLeave != null && !beforeLeave(at)) { stopped = true; break; }
                        if (!TryGetPosition(mover, out var still) || still != current) { stopped = true; break; }
                        at = route[k];
                    }
                    if (stopped) break;
                    var land = route[j];
                    _occupants[current.X, current.Y] = null;
                    _occupants[land.X, land.Y] = mover;
                    _positions[mover] = land;
                    for (int k = i; k <= j; k++) path.Add(route[k]);
                    current = land; remaining -= run; i = j;
                    continue;
                }
                int cost = MoveCost(next);
                if (cost > remaining || !CanStep(current, next)) break;
                if (TerrainAt(next) == Terrain.Door)
                {
                    if (DoorOpener == null || !DoorOpener(mover, next)) break;   // no Simple Action left: stops at the door
                    Map.Cells[next.X, next.Y] = Terrain.Open;
                }
                if (beforeLeave != null && !beforeLeave(current)) break;
                if (!TryGetPosition(mover, out var now) || now != current) break;   // moved or removed while leaving

                _occupants[current.X, current.Y] = null;
                _occupants[next.X, next.Y] = mover;
                _positions[mover] = next;
                path.Add(next);
                current = next;
                remaining -= cost;
            }
            return path;
        }

        /// <summary>The squares (start excluded) of the cheapest route from `from` to the cheapest goal square, or toward
        /// the target when no goal square can be reached (see MoveToward). Empty = stay.</summary>
        List<GridPosition> Route(GridPosition from, System.Func<GridPosition, bool> goal, GridPosition target, Combatant mover, bool doors = true)
        {
            var cost = Costs(from, out var prev, creaturesBlock: true, mover, doors);
            GridPosition? best = null;
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var p = new GridPosition(x, y);
                if (cost[x, y] == int.MaxValue || !goal(p) || !CanEnd(mover, p)) continue;
                if (best == null || cost[x, y] < cost[best.Value.X, best.Value.Y] ||
                    (cost[x, y] == cost[best.Value.X, best.Value.Y] && p.DistanceTo(target) < best.Value.DistanceTo(target)))
                    best = p;
            }
            if (best == null)
            {
                // No goal square reachable (creatures in the way, or none exists): get as near as walking allows
                var walk = Costs(target, out _, creaturesBlock: false);
                long Near(GridPosition p) => walk[p.X, p.Y] == int.MaxValue ? 1_000_000L + p.DistanceTo(target) : walk[p.X, p.Y];
                long here = Near(from);
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    var p = new GridPosition(x, y);
                    if (cost[x, y] == int.MaxValue || !CanEnd(mover, p)) continue;
                    long n = Near(p);
                    if (n < here && (best == null || n < Near(best.Value) || (n == Near(best.Value) && cost[x, y] < cost[best.Value.X, best.Value.Y])))
                        best = p;
                }
                if (best == null) return new List<GridPosition>();
            }
            var route = new List<GridPosition>();
            for (var p = best.Value; p != from; p = prev[p.X, p.Y]) route.Add(p);
            route.Reverse();
            return route;
        }

        /// <summary>Cheapest movement cost from `from` to every square (int.MaxValue = unreachable); `creaturesBlock` false =
        /// terrain only. Bucket-queue Dijkstra: costs are small integers.</summary>
        int[,] Costs(GridPosition from, out GridPosition[,] prev, bool creaturesBlock, Combatant mover = null, bool doors = true)
        {
            var cost = new int[Width, Height];
            prev = new GridPosition[Width, Height];
            for (int x = 0; x < Width; x++) for (int y = 0; y < Height; y++) cost[x, y] = int.MaxValue;
            var buckets = new List<List<GridPosition>> { new List<GridPosition> { from } };
            cost[from.X, from.Y] = 0;
            for (int c = 0; c < buckets.Count; c++)
            {
                var b = buckets[c];
                for (int i = 0; i < b.Count; i++)
                {
                    var p = b[i];
                    if (cost[p.X, p.Y] != c) continue;
                    foreach (var n in p.Neighbours())
                    {
                        if (creaturesBlock ? !CanPass(mover, p, n) : !Map.CanStep(p, n)) continue;
                        if (!doors && TerrainAt(n) == Terrain.Door) continue;   // no Simple Action left to open one
                        int nc = c + MoveCost(n);
                        if (nc >= cost[n.X, n.Y]) continue;
                        cost[n.X, n.Y] = nc; prev[n.X, n.Y] = p;
                        while (buckets.Count <= nc) buckets.Add(new List<GridPosition>());
                        buckets[nc].Add(n);
                    }
                }
            }
            return cost;
        }

        /// <summary>The route MoveToward would walk to stand on `dest` (start excluded; empty = none). For the player's path preview.</summary>
        public List<GridPosition> PlanRoute(Combatant mover, GridPosition dest, bool doors = true)
            => TryGetPosition(mover, out var from) && IsInBounds(dest) ? Route(from, c => c == dest, dest, mover, doors) : new List<GridPosition>();

        /// <summary>Squares a walker can reach this move with `speed` squares of movement (start included), with the cost.</summary>
        public Dictionary<GridPosition, int> ReachableWithin(Combatant mover, int speed, bool doors = true)
        {
            var result = new Dictionary<GridPosition, int>();
            if (!TryGetPosition(mover, out var from)) return result;
            var cost = Costs(from, out _, creaturesBlock: true, mover, doors);
            for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                if (cost[x, y] <= speed && CanEnd(mover, new GridPosition(x, y))) result[new GridPosition(x, y)] = cost[x, y];
            return result;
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
                var from = current;
                var options = current.Neighbours()
                    .Where(p => CanStep(from, p) && TerrainAt(p) != Terrain.Door && p.DistanceTo(threat) > here && MoveCost(p) <= remaining)
                    .OrderByDescending(p => p.DistanceTo(threat))
                    .ThenBy(p => MoveCost(p))
                    .ThenBy(p => p.X).ThenBy(p => p.Y)
                    .ToList();
                if (options.Count == 0) break; // cornered
                if (beforeLeave != null && !beforeLeave(current)) break;
                if (!TryGetPosition(mover, out var now) || now != current) break;

                var next = options[0];
                _occupants[current.X, current.Y] = null;
                _occupants[next.X, next.Y] = mover;
                _positions[mover] = next;
                path.Add(next);
                current = next;
                remaining -= MoveCost(next);
            }
            return path;
        }

        /// <summary>The nearest in-bounds position.</summary>
        public GridPosition Clamp(GridPosition p)
            => new GridPosition(Mathf.Clamp(p.X, 0, Width - 1), Mathf.Clamp(p.Y, 0, Height - 1));

        /// <summary>
        /// Apply forced movement (Push/Pull/Slide) to a combatant.
        /// Push = away from source, Pull = toward source, Slide = any direction.
        /// Restrained combatants cannot be force-moved.
        /// Returns actual spaces moved. `prevented` = spaces a collision stopped (VoL §5): a creature in
        /// the way (`blocker`), or a Wall or Obstacle (`blocker` null, `wall` names it). The grid edge is
        /// not a wall: movement off it simply stops, no collision (RULED 2026-12-12); DeepWater stops it
        /// the same way. A Pull/Slide that reaches the square next to its source has simply arrived — not a
        /// collision either. Forced movement ignores difficult terrain's cost. Into a Pit: the creature ends in it, `wall` = Pit
        /// (terrain pass 2: the runner rolls the fall); a Pit with someone in it is a collision with them.
        /// </summary>
        public int ForcedMove(Combatant target, GridPosition source,
                               string moveType, int spaces, out int prevented, out Combatant blocker, out Terrain? wall)
        {
            prevented = 0; blocker = null; wall = null;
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
                var ter = TerrainAt(next);
                if (TerrainRules.Collides(ter)) { prevented = spaces - i; wall = ter; break; }   // into a Wall/Obstacle/Door: collision
                if (ter == Terrain.Pit && GetOccupant(next) == null)
                {
                    // into a Pit: it falls in and stops there (the runner rolls the fall); wall = Pit, nothing prevented
                    _occupants[current.X, current.Y] = null;
                    _occupants[next.X, next.Y] = target;
                    _positions[target] = next;
                    moved++; wall = Terrain.Pit;
                    break;
                }
                if (ter == Terrain.DeepWater) break;   // impassable, but nothing to hit: it just stops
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
        /// The nearest candidate it can actually walk up to (terrain pass 2): by the cheapest route to a square next to it,
        /// around terrain and creatures (doors count as passable). None reachable: the nearest as the crow flies (GetNearest).
        /// </summary>
        public Combatant GetNearestReachable(Combatant from, List<Combatant> candidates)
        {
            if (!TryGetPosition(from, out var fromPos)) return null;
            var cost = Costs(fromPos, out _, creaturesBlock: true, from);
            Combatant best = null; int bestCost = int.MaxValue;
            foreach (var c in candidates.Where(c => c.IsAlive && IsOnGrid(c)))
            {
                var p = GetPosition(c);
                int k = p.DistanceTo(fromPos) <= 1 ? 0 : p.Neighbours().Where(n => CanEnd(from, n)).Select(n => cost[n.X, n.Y]).DefaultIfEmpty(int.MaxValue).Min();
                if (k < bestCost) { best = c; bestCost = k; }
            }
            return best ?? GetNearest(from, candidates);
        }

        /// <summary>Why `mover` can't get next to `target` (for the log, terrain pass 2b): "enemies in the way" when no free
        /// square next to it can be reached at any cost (creatures that are not allies block), "closed door" when the cheapest
        /// route's next step is a closed door, otherwise "too far".</summary>
        public string BlockedReason(Combatant mover, Combatant target)
        {
            if (!TryGetPosition(mover, out var from) || !TryGetPosition(target, out var tp)) return "off the grid";
            var cost = Costs(from, out var prev, creaturesBlock: true, mover);
            GridPosition? best = null;
            foreach (var n in tp.Neighbours().Where(n => CanEnd(mover, n) && cost[n.X, n.Y] != int.MaxValue))
                if (best == null || cost[n.X, n.Y] < cost[best.Value.X, best.Value.Y]) best = n;
            if (best == null) return "enemies in the way";
            var p = best.Value;
            while (p != from && prev[p.X, p.Y] != from) p = prev[p.X, p.Y];
            return TerrainAt(p) == Terrain.Door ? "closed door" : "too far";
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
