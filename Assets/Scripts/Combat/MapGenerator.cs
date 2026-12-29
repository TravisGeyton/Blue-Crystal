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
            ParseSpec(biomeSpec, out var domName, out var secName, out int mixAsked);
            var dom = Biome(domName, biomeSpec);
            var sec = secName != null ? Biome(secName, biomeSpec) : null;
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
        static void Scatter(BattleMap m, Random rng, BiomeDef[,] biome, Terrain type, Func<BiomeDef, float> density, bool line)
        {
            double want = 0; float max = 0;
            for (int x = 0; x < m.Width; x++)
            for (int y = 0; y < m.Height; y++)
            {
                float d = density(biome[x, y]);
                want += d; max = Math.Max(max, d);
            }
            int target = (int)Math.Round(want), placed = 0;
            if (target == 0 || max <= 0) return;

            for (int attempt = 0; attempt < 4000 && placed < target; attempt++)
            {
                int x0 = rng.Next(m.Width), y0 = rng.Next(m.Height);
                if (m.Cells[x0, y0] != Terrain.Open) continue;
                if (rng.NextDouble() * max > density(biome[x0, y0])) continue;
                var b = biome[x0, y0];
                int size = Math.Min(target - placed, 1 + rng.Next(b.clusterSize));

                if (line)
                {
                    bool horiz = rng.Next(2) == 0;
                    for (int i = 0; i < size; i++)
                    {
                        int x = x0 + (horiz ? i : 0), y = y0 + (horiz ? 0 : i);
                        if (!m.InBounds(x, y) || m.Cells[x, y] != Terrain.Open) break;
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
                                        .Where(p => m.InBounds(p.X, p.Y) && m.Cells[p.X, p.Y] == Terrain.Open).Distinct().ToList();
                    if (frontier.Count == 0) break;
                    var n = frontier[rng.Next(frontier.Count)];
                    m.Cells[n.X, n.Y] = type; placed++;
                    clump.Add(n);
                }
            }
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
            int Enter(Terrain t) => TerrainRules.BlocksSight(t) ? 10 : t == Terrain.DeepWater ? 6 : TerrainRules.IsDifficult(t) ? 2 : 1;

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
                if (TerrainRules.BlocksSight(t)) m.Cells[p.Value.X, p.Value.Y] = Terrain.Open;
                else if (t == Terrain.DeepWater) m.Cells[p.Value.X, p.Value.Y] = Terrain.ShallowWater;
            }
        }
    }
}
