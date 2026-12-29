using System;
using System.Collections.Generic;
using System.Linq;
using BlueCrystal.Database;
using BlueCrystal.Defs;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// Battlemap generator (terrain pass 1): seed + biome + size → a BattleMap (write it with BattleMap.Save).
    /// Same seed and spec = same map. Uses its own System.Random, never UnityEngine.Random, so generating a map does not
    /// shift the combat dice.
    ///
    /// Biome spec: "Forest" (pure) · "Forest+Marsh" (Marsh blended in on one side, 0–30 % by the seed) ·
    /// "Forest+Marsh:20" (20 %). Biomes are BiomeDefs (Core/Defs/BiomeDefs).
    ///
    /// Steps: biome per cell (the blend is a band along one map side with a ragged edge) → the water feature (one the
    /// dominant biome allows, by the seed: None, Pond, River with 1–2 fords of ShallowWater, or LakeEdge = DeepWater along
    /// the top or bottom) → scattered clumps of each cell type at the cell's biome density → spawn zones (Party: the 4
    /// left columns, Enemy: the 5 right columns; obstacles cleared there) → the guarantee: if no walkable path joins the
    /// two zones, the cheapest path is carved (Obstacle → Open, DeepWater → ShallowWater) until one does.
    /// </summary>
    public static class MapGenerator
    {
        public const int DefaultWidth = 24, DefaultHeight = 16;
        public const int MaxMixPercent = 30;
        public const int PartyZoneWidth = 4, EnemyZoneWidth = 5;

        public static void ParseSpec(string spec, out string dominant, out string secondary, out int mixPercent)
        {
            secondary = null; mixPercent = -1;
            var s = (spec ?? "").Trim();
            int colon = s.IndexOf(':');
            if (colon >= 0)
            {
                if (!int.TryParse(s.Substring(colon + 1), out mixPercent) || mixPercent < 0 || mixPercent > MaxMixPercent)
                    throw new ArgumentException($"Biome spec '{spec}': the blend after ':' must be 0–{MaxMixPercent} (percent)");
                s = s.Substring(0, colon);
            }
            var parts = s.Split('+');
            dominant = parts[0].Trim();
            if (parts.Length > 2) throw new ArgumentException($"Biome spec '{spec}': at most one secondary biome (Dominant+Secondary[:percent])");
            if (parts.Length == 2) secondary = parts[1].Trim();
            if (secondary == null && mixPercent >= 0) throw new ArgumentException($"Biome spec '{spec}': a blend percent needs a secondary biome");
        }

        static BiomeDef Biome(string name, string spec)
        {
            var b = DefDatabase<BiomeDef>.GetNamedSilent(name);
            if (b == null)
                throw new ArgumentException($"Biome '{name}' (in '{spec}') is not a BiomeDef; known: " +
                                            string.Join(", ", DefDatabase<BiomeDef>.AllDefs.Select(d => d.defName)));
            return b;
        }

        public static BattleMap Generate(int seed, string biomeSpec, int width = DefaultWidth, int height = DefaultHeight)
        {
            if (width < 12 || height < 8) throw new ArgumentException($"Generated maps must be at least 12x8 (asked {width}x{height})");
            if (TryUnderground(biomeSpec, out var ug))
                return ug.family == "Cave" ? Cave(seed, ug, width, height) : Dungeon(seed, ug, width, height);
            ParseSpec(biomeSpec, out var domName, out var secName, out int mixAsked);
            var dom = Biome(domName, biomeSpec);
            var sec = secName != null ? Biome(secName, biomeSpec) : null;
            if (dom.family != "Wilderness" || (sec != null && sec.family != "Wilderness"))
                throw new ArgumentException($"Biome spec '{biomeSpec}': Cave and Dungeon can't be blended; use Cave[:Palette] / Dungeon[:Palette]");
            var rng = new Random(seed);

            int mix = sec == null ? 0 : (mixAsked >= 0 ? mixAsked : rng.Next(0, MaxMixPercent + 1));
            var m = new BattleMap(width, height)
            {
                Name = $"gen_{dom.defName}{(sec != null ? "+" + sec.defName : "")}_{seed}",
                Biome = dom.defName, SecondaryBiome = sec?.defName ?? "", MixPercent = mix, Seed = seed,
            };

            // 1. Biome per cell: the secondary fills a band `mix` % deep along one side, edge ragged by a random walk
            var biome = new BiomeDef[width, height];
            for (int x = 0; x < width; x++) for (int y = 0; y < height; y++) biome[x, y] = dom;
            if (sec != null && mix > 0)
            {
                int side = rng.Next(4);                      // 0 top (y = 0), 1 bottom, 2 left, 3 right
                bool rowsAlong = side <= 1;
                int depthDim = rowsAlong ? height : width, lineDim = rowsAlong ? width : height;
                int band = (int)Math.Round(depthDim * mix / 100.0);
                int jitter = 0;
                for (int i = 0; i < lineDim; i++)
                {
                    jitter = Math.Max(-2, Math.Min(2, jitter + rng.Next(-1, 2)));
                    int depth = Math.Max(0, band + (band > 0 ? jitter : 0));
                    for (int d = 0; d < depth && d < depthDim; d++)
                    {
                        int x = rowsAlong ? i : (side == 2 ? d : width - 1 - d);
                        int y = rowsAlong ? (side == 0 ? d : height - 1 - d) : i;
                        biome[x, y] = sec;
                    }
                }
            }

            // 2. Water feature
            m.Water = dom.water[rng.Next(dom.water.Count)];
            switch (m.Water)
            {
                case "Pond":     Pond(m, rng); break;
                case "River":    River(m, rng); break;
                case "LakeEdge": LakeEdge(m, rng); break;
            }

            // 3. Scattered clumps, at each cell's biome density
            Scatter(m, rng, biome, Terrain.Obstacle,      b => b.obstacle,      line: false);
            Scatter(m, rng, biome, Terrain.LowCover,      b => b.lowCover,      line: true);
            Scatter(m, rng, biome, Terrain.HeavyObscured, b => b.heavyObscured, line: false);
            Scatter(m, rng, biome, Terrain.LightObscured, b => b.lightObscured, line: false);
            Scatter(m, rng, biome, Terrain.Difficult,     b => b.difficult,     line: false);
            Scatter(m, rng, biome, Terrain.ShallowWater,  b => b.shallowWater,  line: false);

            // 4. Spawn zones: left and right strips, cleared of anything that blocks a creature but water
            m.SpawnZones.Add(new SpawnZone { Side = "Party", X0 = 0, Y0 = 0, X1 = PartyZoneWidth - 1, Y1 = height - 1 });
            m.SpawnZones.Add(new SpawnZone { Side = "Enemy", X0 = width - EnemyZoneWidth, Y0 = 0, X1 = width - 1, Y1 = height - 1 });
            foreach (var z in m.SpawnZones)
                for (int x = z.X0; x <= z.X1; x++)
                for (int y = z.Y0; y <= z.Y1; y++)
                    if (TerrainRules.BlocksSight(m.Cells[x, y])) m.Cells[x, y] = Terrain.Open;

            // 5. Guarantee a walkable path between the zones
            for (int guard = 0; guard < 100 && !Connected(m); guard++) Carve(m);
            if (!Connected(m)) throw new InvalidOperationException($"Map {m.Name}: could not connect the spawn zones");
            return m;
        }

        // ── Water ─────────────────────────────────────────────────────────────

        /// <summary>A round pond in the middle third: DeepWater, ringed with ShallowWater.</summary>
        static void Pond(BattleMap m, Random rng)
        {
            int cx = m.Width / 3 + rng.Next(m.Width / 3 + 1), cy = m.Height / 4 + rng.Next(m.Height / 2 + 1);
            double r = 1.2 + rng.NextDouble() * 1.3;
            for (int x = 0; x < m.Width; x++)
            for (int y = 0; y < m.Height; y++)
            {
                double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (d <= r) m.Cells[x, y] = Terrain.DeepWater;
                else if (d <= r + 1.0) m.Cells[x, y] = Terrain.ShallowWater;
            }
        }

        /// <summary>A river two cells wide from the top edge to the bottom, meandering in the middle third, with 1–2 fords
        /// (two rows of ShallowWater) — it runs between the spawn zones, so it must be crossed.</summary>
        static void River(BattleMap m, Random rng)
        {
            int lo = m.Width / 3, hi = 2 * m.Width / 3 - 1;
            int x = m.Width / 2 - 1 + rng.Next(-2, 3);
            var riverX = new int[m.Height];
            for (int y = 0; y < m.Height; y++)
            {
                if (y > 0 && rng.Next(3) == 0) x += rng.Next(2) == 0 ? -1 : 1;
                x = Math.Max(lo, Math.Min(hi, x));
                riverX[y] = x;
                m.Cells[x, y] = Terrain.DeepWater;
                m.Cells[x + 1, y] = Terrain.DeepWater;   // a shift of one keeps the 2-wide channel joined orthogonally
            }
            int fords = 1 + rng.Next(2);
            var used = new HashSet<int>();
            for (int f = 0; f < fords; f++)
            {
                int y0 = 1 + rng.Next(m.Height - 3);
                if (!used.Add(y0) || used.Contains(y0 - 1) || used.Contains(y0 + 1)) continue;
                for (int y = y0; y <= y0 + 1; y++)
                    for (int xx = 0; xx < m.Width; xx++)
                        if (m.Cells[xx, y] == Terrain.DeepWater) m.Cells[xx, y] = Terrain.ShallowWater;
            }
        }

        /// <summary>DeepWater along the top or bottom edge, 2–4 deep (ragged), with a ShallowWater fringe.</summary>
        static void LakeEdge(BattleMap m, Random rng)
        {
            bool top = rng.Next(2) == 0;
            int depth = 2 + rng.Next(2);
            for (int x = 0; x < m.Width; x++)
            {
                if (rng.Next(3) == 0) depth = Math.Max(2, Math.Min(4, depth + (rng.Next(2) == 0 ? -1 : 1)));
                for (int d = 0; d <= depth; d++)
                {
                    int y = top ? d : m.Height - 1 - d;
                    m.Cells[x, y] = d < depth ? Terrain.DeepWater : Terrain.ShallowWater;
                }
            }
        }

        // ── Scatter ───────────────────────────────────────────────────────────

        /// <summary>
        /// Clumps of `type` on Open cells until the map holds Σ density(cell's biome) of them. A clump starts on a random
        /// Open cell (kept with chance density ÷ the highest density, so a blended band gets its own amount) and grows to
        /// 1..clusterSize cells: into random Open neighbours, or — `line` (low walls, hedges) — straight along a row or column.
        /// </summary>
        static void Scatter(BattleMap m, Random rng, BiomeDef[,] biome, Terrain type, Func<BiomeDef, float> density, bool line,
                            Func<int, int, bool> allowed = null)
        {
            double want = 0; float max = 0;
            for (int x = 0; x < m.Width; x++)
            for (int y = 0; y < m.Height; y++)
            {
                if (allowed != null && !allowed(x, y)) continue;
                float d = density(biome[x, y]);
                want += d; max = Math.Max(max, d);
            }
            int target = (int)Math.Round(want), placed = 0;
            if (target == 0 || max <= 0) return;

            for (int attempt = 0; attempt < 4000 && placed < target; attempt++)
            {
                int x0 = rng.Next(m.Width), y0 = rng.Next(m.Height);
                if (m.Cells[x0, y0] != Terrain.Open || (allowed != null && !allowed(x0, y0))) continue;
                if (rng.NextDouble() * max > density(biome[x0, y0])) continue;
                var b = biome[x0, y0];
                int size = Math.Min(target - placed, 1 + rng.Next(b.clusterSize));

                if (line)
                {
                    bool horiz = rng.Next(2) == 0;
                    for (int i = 0; i < size; i++)
                    {
                        int x = x0 + (horiz ? i : 0), y = y0 + (horiz ? 0 : i);
                        if (!m.InBounds(x, y) || m.Cells[x, y] != Terrain.Open || (allowed != null && !allowed(x, y))) break;
                        m.Cells[x, y] = type; placed++;
                    }
                    continue;
                }

                var clump = new List<GridPosition> { new GridPosition(x0, y0) };
                m.Cells[x0, y0] = type; placed++;
                for (int i = 1; i < size; i++)
                {
                    var frontier = clump.SelectMany(p => new[] { new GridPosition(p.X + 1, p.Y), new GridPosition(p.X - 1, p.Y),
                                                                 new GridPosition(p.X, p.Y + 1), new GridPosition(p.X, p.Y - 1) })
                                        .Where(p => m.InBounds(p.X, p.Y) && m.Cells[p.X, p.Y] == Terrain.Open && (allowed == null || allowed(p.X, p.Y))).Distinct().ToList();
                    if (frontier.Count == 0) break;
                    var n = frontier[rng.Next(frontier.Count)];
                    m.Cells[n.X, n.Y] = type; placed++;
                    clump.Add(n);
                }
            }
        }

        // ── Underground (terrain pass 2) ──────────────────────────────────────

        /// <summary>"Cave", "Cave:Flooded", "Dungeon:Ruin" → the BiomeDef (Cave, Cave_Flooded, Dungeon_Ruin). False for a wilderness spec.</summary>
        static bool TryUnderground(string spec, out BiomeDef def)
        {
            def = null;
            var s = (spec ?? "").Trim();
            int c = s.IndexOf(':');
            string fam = c >= 0 ? s.Substring(0, c).Trim() : s, pal = c >= 0 ? s.Substring(c + 1).Trim() : null;
            var baseDef = DefDatabase<BiomeDef>.GetNamedSilent(fam);
            if (baseDef == null || baseDef.family == "Wilderness") return false;
            if (string.IsNullOrEmpty(pal)) { def = baseDef; return true; }
            def = DefDatabase<BiomeDef>.GetNamedSilent($"{fam}_{pal}");
            if (def == null || def.family != baseDef.family)
                throw new ArgumentException($"Biome spec '{spec}': no {fam} palette '{pal}'; known: " +
                    string.Join(", ", DefDatabase<BiomeDef>.AllDefs.Where(d => d.defName.StartsWith(fam + "_")).Select(d => d.defName.Substring(fam.Length + 1))));
            return true;
        }

        static BiomeDef[,] Fill(BattleMap m, BiomeDef b)
        {
            var a = new BiomeDef[m.Width, m.Height];
            for (int x = 0; x < m.Width; x++) for (int y = 0; y < m.Height; y++) a[x, y] = b;
            return a;
        }

        static readonly (int dx, int dy)[] Orth = { (1, 0), (-1, 0), (0, 1), (0, -1) };

        /// <summary>
        /// Cave: cellular-automaton caverns. Rock starts at `wallFill` (the border is always rock; a deployment pocket at
        /// each end is kept open), then `smoothing` passes of "rock if 5+ of 8 neighbours are rock, open if 3 or fewer".
        /// Pockets under 6 cells are filled in; the remaining chambers are joined to the party's by 1–2 wide passages dug
        /// along the shortest gap. Then pillars (Obstacle, only where all 8 neighbours are open), rubble (LowCover), loose
        /// ground (Difficult), pools (ShallowWater), `chasms` cracks of DeepWater; spawn strips at both ends; the walkable
        /// path between them guaranteed as for the wilderness.
        /// </summary>
        static BattleMap Cave(int seed, BiomeDef b, int W, int H)
        {
            var rng = new Random(seed);
            var m = new BattleMap(W, H) { Name = $"gen_{b.defName}_{seed}", Biome = b.defName, Seed = seed, Water = b.chasms > 0 ? "Chasm" : "None" };
            int mid = H / 2;
            bool Pocket(int x, int y) => Math.Abs(y - mid) <= 2 && ((x >= 1 && x <= 3) || (x >= W - 5 && x <= W - 2));
            bool Border(int x, int y) => x == 0 || y == 0 || x == W - 1 || y == H - 1;

            var rock = new bool[W, H];
            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++)
                rock[x, y] = Border(x, y) || (!Pocket(x, y) && rng.NextDouble() < b.wallFill);
            for (int it = 0; it < b.smoothing; it++)
            {
                var next = new bool[W, H];
                for (int x = 0; x < W; x++) for (int y = 0; y < H; y++)
                {
                    if (Border(x, y)) { next[x, y] = true; continue; }
                    if (Pocket(x, y)) continue;
                    int n = 0;
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                        if ((dx != 0 || dy != 0) && (!m.InBounds(x + dx, y + dy) || rock[x + dx, y + dy])) n++;
                    next[x, y] = n >= 5 || (n > 3 && rock[x, y]);
                }
                rock = next;
            }
            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) m.Cells[x, y] = rock[x, y] ? Terrain.Wall : Terrain.Open;

            JoinChambers(m, rng, new GridPosition(2, mid));

            var biome = Fill(m, b);
            bool Free(int x, int y) => !Pocket(x, y);
            Pillars(m, rng, b.obstacle, Free);
            Scatter(m, rng, biome, Terrain.LowCover,     d => d.lowCover,     line: false, Free);
            Scatter(m, rng, biome, Terrain.Difficult,    d => d.difficult,    line: false, Free);
            Scatter(m, rng, biome, Terrain.ShallowWater, d => d.shallowWater, line: false, Free);
            for (int i = 0; i < b.chasms; i++) Chasm(m, rng, Free);

            m.SpawnZones.Add(new SpawnZone { Side = "Party", X0 = 0, Y0 = 0, X1 = PartyZoneWidth, Y1 = H - 1 });
            m.SpawnZones.Add(new SpawnZone { Side = "Enemy", X0 = W - EnemyZoneWidth, Y0 = 0, X1 = W - 1, Y1 = H - 1 });
            for (int guard = 0; guard < 100 && !Connected(m); guard++) Carve(m);
            if (!Connected(m)) throw new InvalidOperationException($"Map {m.Name}: could not connect the spawn zones");
            return m;
        }

        /// <summary>Fill chambers under 6 cells; join every other chamber to the one holding `start` by a passage 1 or 2 wide
        /// (by the seed) dug as an L between the two nearest cells.</summary>
        static void JoinChambers(BattleMap m, Random rng, GridPosition start)
        {
            for (int guard = 0; guard < 60; guard++)
            {
                var regions = Regions(m, p => m.Cells[p.X, p.Y] != Terrain.Wall);
                foreach (var r in regions.Where(r => r.Count < 6 && !r.Contains(start)).ToList())
                {
                    foreach (var p in r) m.Cells[p.X, p.Y] = Terrain.Wall;
                    regions.Remove(r);
                }
                if (regions.Count <= 1) return;
                var main = regions.FirstOrDefault(r => r.Contains(start)) ?? regions.OrderByDescending(r => r.Count).First();
                GridPosition a = default, bb = default; int best = int.MaxValue;
                foreach (var r in regions.Where(r => r != main))
                    foreach (var p in r)
                        foreach (var q in main)
                        {
                            int d = Math.Abs(p.X - q.X) + Math.Abs(p.Y - q.Y);
                            if (d < best) { best = d; a = q; bb = p; }
                        }
                DigL(m, rng, a, bb, 1 + rng.Next(2), corridor: null);
            }
        }

        /// <summary>Orthogonally connected groups of cells for which `inside` is true.</summary>
        static List<HashSet<GridPosition>> Regions(BattleMap m, Func<GridPosition, bool> inside)
        {
            var seen = new HashSet<GridPosition>();
            var result = new List<HashSet<GridPosition>>();
            for (int y = 0; y < m.Height; y++) for (int x = 0; x < m.Width; x++)
            {
                var s0 = new GridPosition(x, y);
                if (seen.Contains(s0) || !inside(s0)) continue;
                var r = new HashSet<GridPosition> { s0 }; seen.Add(s0);
                var q = new Queue<GridPosition>(); q.Enqueue(s0);
                while (q.Count > 0)
                {
                    var p = q.Dequeue();
                    foreach (var (dx, dy) in Orth)
                    {
                        var n = new GridPosition(p.X + dx, p.Y + dy);
                        if (!m.InBounds(n.X, n.Y) || seen.Contains(n) || !inside(n)) continue;
                        seen.Add(n); r.Add(n); q.Enqueue(n);
                    }
                }
                result.Add(r);
            }
            return result;
        }

        /// <summary>Dig an L-shaped passage `width` wide (1 or 2) from a to b through rock (never the outer border); the
        /// cells dug through rock are added to `corridor`.</summary>
        static void DigL(BattleMap m, Random rng, GridPosition a, GridPosition b, int width, HashSet<GridPosition> corridor)
        {
            bool horizFirst = rng.Next(2) == 0;
            var corner = horizFirst ? new GridPosition(b.X, a.Y) : new GridPosition(a.X, b.Y);
            void Dig(int x, int y)
            {
                if (x < 1 || y < 1 || x > m.Width - 2 || y > m.Height - 2) return;
                if (m.Cells[x, y] == Terrain.Wall) { m.Cells[x, y] = Terrain.Open; corridor?.Add(new GridPosition(x, y)); }
            }
            void Segment(GridPosition from, GridPosition to)
            {
                int sx = Math.Sign(to.X - from.X), sy = Math.Sign(to.Y - from.Y);
                var p = from;
                while (true)
                {
                    Dig(p.X, p.Y);
                    if (width > 1) { if (sx != 0) Dig(p.X, p.Y + 1); else Dig(p.X + 1, p.Y); }
                    if (p == to) break;
                    p = new GridPosition(p.X + sx, p.Y + sy);
                }
            }
            Segment(a, corner);
            Segment(corner, b);
        }

        /// <summary>Single Obstacle pillars on open cells whose 8 neighbours are all open, about `density` of the open cells.</summary>
        static void Pillars(BattleMap m, Random rng, float density, Func<int, int, bool> allowed)
        {
            int open = 0;
            for (int x = 0; x < m.Width; x++) for (int y = 0; y < m.Height; y++) if (m.Cells[x, y] == Terrain.Open && allowed(x, y)) open++;
            int target = (int)Math.Round(open * density);
            for (int attempt = 0; attempt < 2000 && target > 0; attempt++)
            {
                int x = rng.Next(1, m.Width - 1), y = rng.Next(1, m.Height - 1);
                if (m.Cells[x, y] != Terrain.Open || !allowed(x, y)) continue;
                bool clear = true;
                for (int dx = -1; dx <= 1 && clear; dx++) for (int dy = -1; dy <= 1 && clear; dy++)
                    if (m.At(x + dx, y + dy) != Terrain.Open) clear = false;
                if (!clear) continue;
                m.Cells[x, y] = Terrain.Obstacle; target--;
            }
        }

        /// <summary>A chasm: a crack of DeepWater 4–7 cells long, wandering from a random open cell; it only replaces open floor.</summary>
        static void Chasm(BattleMap m, Random rng, Func<int, int, bool> allowed)
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                int x = rng.Next(2, m.Width - 2), y = rng.Next(2, m.Height - 2);
                if (m.Cells[x, y] != Terrain.Open || !allowed(x, y)) continue;
                var (dx, dy) = Orth[rng.Next(4)];
                int len = 4 + rng.Next(4);
                for (int i = 0; i < len; i++)
                {
                    if (!m.InBounds(x, y) || m.Cells[x, y] == Terrain.Wall || !allowed(x, y)) break;
                    m.Cells[x, y] = Terrain.DeepWater;
                    if (rng.Next(10) < 3) { var t = Orth[rng.Next(4)]; if (t.dx != -dx || t.dy != -dy) (dx, dy) = t; }
                    x += dx; y += dy;
                }
                return;
            }
        }

        /// <summary>
        /// Dungeon: rooms (`roomMin`..`roomMax` a side, up to `rooms` of them, a wall at least 1 thick between) joined by a
        /// minimum spanning tree of L-shaped corridors, 1 or 2 wide (`wideCorridors`), plus one loop half the time. A 1-wide
        /// room entrance gets a Door with `doorChance`; `collapse` of the corridor squares become Difficult or rubble in
        /// short runs; rubble / loose ground / pillars scatter in the rooms; `floodedRooms` rooms fill with ShallowWater;
        /// `pits` (expected count) Pits in the middle of rooms; `breaches` broken walls (rubble) with LightObscured around
        /// them (Ruin). Spawn zones are two rooms at least two rooms apart by the corridor graph: the party's is the
        /// left-most room, the enemies' the farthest from it. A layout that can't give that is redrawn (another seed step).
        /// </summary>
        static BattleMap Dungeon(int seed, BiomeDef b, int W, int H)
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                var m = TryDungeon(seed, attempt == 0 ? seed : unchecked(seed * 31 + attempt), b, W, H);
                if (m != null) return m;
            }
            throw new InvalidOperationException($"Dungeon {b.defName} seed {seed}: no layout with spawn rooms two rooms apart in 40 tries");
        }

        struct Room { public int X, Y, W, H; public GridPosition Centre => new GridPosition(X + W / 2, Y + H / 2);
                      public bool Contains(int x, int y) => x >= X && x < X + W && y >= Y && y < Y + H; }

        static BattleMap TryDungeon(int seed, int rngSeed, BiomeDef b, int W, int H)
        {
            var rng = new Random(rngSeed);
            var m = new BattleMap(W, H) { Name = $"gen_{b.defName}_{seed}", Biome = b.defName, Seed = seed, Water = b.floodedRooms > 0 ? "FloodedRoom" : "None" };
            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) m.Cells[x, y] = Terrain.Wall;

            var rooms = new List<Room>();
            for (int t = 0; t < 400 && rooms.Count < b.rooms; t++)
            {
                int w = rng.Next(b.roomMin, Math.Min(b.roomMax, W - 2) + 1), h = rng.Next(b.roomMin, Math.Min(b.roomMax, H - 2) + 1);
                int x = rng.Next(1, W - w), y = rng.Next(1, H - h);
                var r = new Room { X = x, Y = y, W = w, H = h };
                if (rooms.Any(o => x - 1 < o.X + o.W && o.X < x + w + 1 && y - 1 < o.Y + o.H && o.Y < y + h + 1)) continue;
                rooms.Add(r);
            }
            if (rooms.Count < 3) return null;
            int RoomAt(int x, int y) { for (int i = 0; i < rooms.Count; i++) if (rooms[i].Contains(x, y)) return i; return -1; }
            foreach (var r in rooms) for (int x = r.X; x < r.X + r.W; x++) for (int y = r.Y; y < r.Y + r.H; y++) m.Cells[x, y] = Terrain.Open;

            // Corridors: Prim's tree on centre distance, plus one loop half the time
            int Dist(int i, int j) => Math.Abs(rooms[i].Centre.X - rooms[j].Centre.X) + Math.Abs(rooms[i].Centre.Y - rooms[j].Centre.Y);
            var inTree = new HashSet<int> { 0 }; var edges = new List<(int, int)>();
            while (inTree.Count < rooms.Count)
            {
                var e = inTree.SelectMany(i => Enumerable.Range(0, rooms.Count).Where(j => !inTree.Contains(j)).Select(j => (i, j)))
                              .OrderBy(p => Dist(p.i, p.j)).First();
                edges.Add(e); inTree.Add(e.j);
            }
            if (rng.Next(2) == 0)
            {
                var extra = Enumerable.Range(0, rooms.Count).SelectMany(i => Enumerable.Range(i + 1, rooms.Count - i - 1).Select(j => (i, j)))
                                      .Where(p => !edges.Contains(p) && !edges.Contains((p.j, p.i))).OrderBy(p => Dist(p.i, p.j)).FirstOrDefault();
                if (extra != default) edges.Add(extra);
            }
            var corridor = new HashSet<GridPosition>();
            foreach (var (i, j) in edges) DigL(m, rng, rooms[i].Centre, rooms[j].Centre, rng.NextDouble() < b.wideCorridors ? 2 : 1, corridor);

            // Room graph through corridors (a corridor group touching several rooms joins them all)
            var adj = Enumerable.Range(0, rooms.Count).Select(_ => new HashSet<int>()).ToList();
            foreach (var grp in Regions(m, p => corridor.Contains(p)))
            {
                var touch = new HashSet<int>();
                foreach (var p in grp) foreach (var (dx, dy) in Orth) { int r = RoomAt(p.X + dx, p.Y + dy); if (r >= 0) touch.Add(r); }
                foreach (var a in touch) foreach (var c in touch) if (a != c) adj[a].Add(c);
            }
            int party = Enumerable.Range(0, rooms.Count).OrderBy(i => rooms[i].Centre.X).ThenByDescending(i => rooms[i].W * rooms[i].H).First();
            var hops = new int[rooms.Count]; for (int i = 0; i < hops.Length; i++) hops[i] = -1;
            var bq = new Queue<int>(); hops[party] = 0; bq.Enqueue(party);
            while (bq.Count > 0) { int r = bq.Dequeue(); foreach (var n in adj[r]) if (hops[n] < 0) { hops[n] = hops[r] + 1; bq.Enqueue(n); } }
            int enemy = Enumerable.Range(0, rooms.Count).OrderByDescending(i => hops[i]).ThenByDescending(i => rooms[i].Centre.X).First();
            if (hops[enemy] < 2) return null;
            bool Spawn(int x, int y) { int r = RoomAt(x, y); return r == party || r == enemy; }
            bool InOtherRoom(int x, int y) { int r = RoomAt(x, y); return r >= 0 && r != party && r != enemy; }

            // Doors on 1-wide room entrances
            bool Rock(int x, int y) => !m.InBounds(x, y) || m.Cells[x, y] == Terrain.Wall;
            foreach (var c in corridor.OrderBy(p => p.Y).ThenBy(p => p.X).ToList())
            {
                if (m.Cells[c.X, c.Y] != Terrain.Open || RoomAt(c.X, c.Y) >= 0) continue;
                bool entrance = Orth.Any(o => RoomAt(c.X + o.dx, c.Y + o.dy) >= 0);
                bool narrow = (Rock(c.X - 1, c.Y) && Rock(c.X + 1, c.Y)) || (Rock(c.X, c.Y - 1) && Rock(c.X, c.Y + 1));
                bool nextToDoor = Orth.Any(o => m.At(c.X + o.dx, c.Y + o.dy) == Terrain.Door);
                if (entrance && narrow && !nextToDoor && rng.NextDouble() < b.doorChance) m.Cells[c.X, c.Y] = Terrain.Door;
            }

            // Collapsed corridor runs
            var open = corridor.Where(p => m.Cells[p.X, p.Y] == Terrain.Open && RoomAt(p.X, p.Y) < 0).OrderBy(p => p.Y).ThenBy(p => p.X).ToList();
            int runs = (int)Math.Round(open.Count * b.collapse / 2.0);
            for (int i = 0; i < runs && open.Count > 0; i++)
            {
                var p = open[rng.Next(open.Count)];
                var t = rng.Next(5) < 3 ? Terrain.Difficult : Terrain.LowCover;
                for (int k = 0, len = 1 + rng.Next(3); k < len; k++)
                {
                    if (m.Cells[p.X, p.Y] != Terrain.Open) break;
                    m.Cells[p.X, p.Y] = t;
                    var nx = Orth.Select(o => new GridPosition(p.X + o.dx, p.Y + o.dy)).Where(q => open.Contains(q) && m.Cells[q.X, q.Y] == Terrain.Open).ToList();
                    if (nx.Count == 0) break;
                    p = nx[rng.Next(nx.Count)];
                }
            }

            // Room dressing (not the spawn rooms)
            var biome = Fill(m, b);
            Pillars(m, rng, b.obstacle, InOtherRoom);
            Scatter(m, rng, biome, Terrain.LowCover,  d => d.lowCover,  line: false, InOtherRoom);
            Scatter(m, rng, biome, Terrain.Difficult, d => d.difficult, line: false, InOtherRoom);
            var others = Enumerable.Range(0, rooms.Count).Where(i => i != party && i != enemy).OrderBy(_ => rng.Next()).ToList();
            foreach (var i in others.Take(b.floodedRooms))
                for (int x = rooms[i].X; x < rooms[i].X + rooms[i].W; x++) for (int y = rooms[i].Y; y < rooms[i].Y + rooms[i].H; y++)
                    if (m.Cells[x, y] == Terrain.Open || m.Cells[x, y] == Terrain.Difficult) m.Cells[x, y] = Terrain.ShallowWater;

            // Spawn zones = the two rooms
            var pr = rooms[party]; var er = rooms[enemy];
            m.SpawnZones.Add(new SpawnZone { Side = "Party", X0 = pr.X, Y0 = pr.Y, X1 = pr.X + pr.W - 1, Y1 = pr.Y + pr.H - 1 });
            m.SpawnZones.Add(new SpawnZone { Side = "Enemy", X0 = er.X, Y0 = er.Y, X1 = er.X + er.W - 1, Y1 = er.Y + er.H - 1 });

            // Pits: mid-room only, and never one that cuts the spawn rooms apart
            int pits = (int)b.pits + (rng.NextDouble() < b.pits - (int)b.pits ? 1 : 0);
            for (int i = 0, tries = 0; i < pits && tries < 200; tries++)
            {
                int x = rng.Next(1, W - 1), y = rng.Next(1, H - 1);
                if (!InOtherRoom(x, y) || m.Cells[x, y] != Terrain.Open) continue;
                bool mid = true;
                for (int dx = -1; dx <= 1 && mid; dx++) for (int dy = -1; dy <= 1 && mid; dy++) if (RoomAt(x + dx, y + dy) < 0) mid = false;
                if (!mid) continue;
                m.Cells[x, y] = Terrain.Pit;
                if (!Connected(m)) { m.Cells[x, y] = Terrain.Open; continue; }
                i++;
            }

            // Breaches (Ruin): a broken stretch of room wall becomes rubble; light leaks in around it (LightObscured)
            for (int i = 0, tries = 0; i < b.breaches && tries < 300; tries++)
            {
                int x = rng.Next(1, W - 1), y = rng.Next(1, H - 1);
                if (m.Cells[x, y] != Terrain.Wall || !Orth.Any(o => RoomAt(x + o.dx, y + o.dy) >= 0)) continue;
                m.Cells[x, y] = Terrain.LowCover;
                for (int dx = -2; dx <= 2; dx++) for (int dy = -2; dy <= 2; dy++)
                    if (m.InBounds(x + dx, y + dy) && m.Cells[x + dx, y + dy] == Terrain.Open && !Spawn(x + dx, y + dy))
                        m.Cells[x + dx, y + dy] = Terrain.LightObscured;
                i++;
            }

            for (int guard = 0; guard < 100 && !Connected(m); guard++) Carve(m);
            return Connected(m) ? m : null;
        }

        // ── Connectivity ──────────────────────────────────────────────────────

        static IEnumerable<GridPosition> ZoneCells(BattleMap m, string side)
        {
            foreach (var z in m.SpawnZones.Where(z => z.Side == side))
                for (int x = z.X0; x <= z.X1; x++)
                for (int y = z.Y0; y <= z.Y1; y++)
                    yield return new GridPosition(x, y);
        }

        /// <summary>Both sides have room to deploy (Party 4, Enemy 8 connected cells) and a walkable path joins them.</summary>
        static bool Connected(BattleMap m) => m.SpawnCells("Party").Count >= 4 && m.SpawnCells("Enemy").Count >= 8;

        /// <summary>
        /// The cheapest path from the party zone to the enemy zone where an Obstacle/Wall costs 10 and DeepWater 6 to cross;
        /// every blocking cell on it is opened (Obstacle/Wall → Open, DeepWater → ShallowWater: a ford).
        /// </summary>
        static void Carve(BattleMap m)
        {
            int W = m.Width, H = m.Height;
            var cost = new int[W, H]; var prev = new GridPosition?[W, H];
            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) cost[x, y] = int.MaxValue;
            var open = new SortedSet<(int c, int x, int y)>();
            foreach (var p in ZoneCells(m, "Party").Where(p => !TerrainRules.BlocksMove(m.Cells[p.X, p.Y])))
            { cost[p.X, p.Y] = 0; open.Add((0, p.X, p.Y)); }
            if (open.Count == 0) { var p = ZoneCells(m, "Party").First(); m.Cells[p.X, p.Y] = Terrain.Open; return; }
            int Enter(Terrain t) => t == Terrain.Door ? 1 : TerrainRules.BlocksSight(t) ? 10 : t == Terrain.DeepWater || t == Terrain.Pit ? 6 : TerrainRules.IsDifficult(t) ? 2 : 1;

            GridPosition? goal = null;
            var enemyZone = new HashSet<GridPosition>(ZoneCells(m, "Enemy"));
            while (open.Count > 0)
            {
                var (c, cx, cy) = open.Min; open.Remove(open.Min);
                var here = new GridPosition(cx, cy);
                if (c > cost[cx, cy]) continue;
                if (enemyZone.Contains(here)) { goal = here; break; }
                // orthogonal steps only, so a carved path has no corner to squeeze past
                foreach (var n in new[] { new GridPosition(cx + 1, cy), new GridPosition(cx - 1, cy), new GridPosition(cx, cy + 1), new GridPosition(cx, cy - 1) })
                {
                    if (!m.InBounds(n.X, n.Y)) continue;
                    int nc = c + Enter(m.Cells[n.X, n.Y]);
                    if (nc >= cost[n.X, n.Y]) continue;
                    cost[n.X, n.Y] = nc; prev[n.X, n.Y] = here; open.Add((nc, n.X, n.Y));
                }
            }
            for (var p = goal; p.HasValue; p = prev[p.Value.X, p.Value.Y])
            {
                var t = m.Cells[p.Value.X, p.Value.Y];
                if (t == Terrain.Door) continue;   // a door is a way through already
                if (TerrainRules.BlocksSight(t) || t == Terrain.Pit) m.Cells[p.Value.X, p.Value.Y] = Terrain.Open;
                else if (t == Terrain.DeepWater) m.Cells[p.Value.X, p.Value.Y] = Terrain.ShallowWater;
            }
        }
    }
}
