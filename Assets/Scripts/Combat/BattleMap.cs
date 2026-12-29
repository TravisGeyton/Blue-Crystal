using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// The cell types of a battlemap (terrain pass 1). Rules: VOL_RULES §5 (difficult terrain, collision, edge) and
    /// VoL_Conditions "Cover &amp; Concealment".
    /// </summary>
    public enum Terrain
    {
        /// <summary>Nothing.</summary>
        Open,
        /// <summary>Blocks movement and line of sight; gives Cover; forced movement into it is a collision.</summary>
        Wall,
        /// <summary>Blocks movement and line of sight; gives Cover; forced movement into it is a collision (a tree, a boulder).</summary>
        Obstacle,
        /// <summary>Difficult terrain; gives Cover to a creature adjacent to it (a low wall, a hedge, a fallen log).</summary>
        LowCover,
        /// <summary>Difficult terrain (undergrowth, mud, scree).</summary>
        Difficult,
        /// <summary>Lightly Obscured: Partial Concealment.</summary>
        LightObscured,
        /// <summary>Heavily Obscured: Partial Concealment to an adjacent attacker, Total at range.</summary>
        HeavyObscured,
        /// <summary>Difficult terrain.</summary>
        ShallowWater,
        /// <summary>Impassable; blocks nothing else (sight, attacks, forced movement stops at it with no collision).</summary>
        DeepWater,
        /// <summary>A closed door (terrain pass 2): blocks movement and line of sight like a Wall until a creature opens it by
        /// entering it (a Simple Action); then the square is Open. Forced movement into it is a collision.</summary>
        Door,
        /// <summary>A pit (terrain pass 2): nobody walks into or out of it; forced movement into it is a fall (1d6 Crushing,
        /// save for half) and the creature lands Prone in the pit, where it stays this pass. Blocks nothing else.</summary>
        Pit,
    }

    /// <summary>What each cell type does, and its one-character code in a map file and the log.</summary>
    public static class TerrainRules
    {
        // Codes: XML-safe, one character, readable as ASCII art
        static readonly (Terrain t, char c)[] Codes =
        {
            (Terrain.Open, '.'), (Terrain.Wall, '#'), (Terrain.Obstacle, 'O'), (Terrain.LowCover, '='),
            (Terrain.Difficult, ':'), (Terrain.LightObscured, '%'), (Terrain.HeavyObscured, '@'),
            (Terrain.ShallowWater, '~'), (Terrain.DeepWater, 'W'), (Terrain.Door, '+'), (Terrain.Pit, 'v'),
        };

        public static char Code(Terrain t) => Codes.First(x => x.t == t).c;

        public static bool TryParse(char c, out Terrain t)
        {
            foreach (var x in Codes) if (x.c == c) { t = x.t; return true; }
            t = Terrain.Open; return false;
        }

        public const string Legend = ". Open  # Wall  O Obstacle  = Low cover  : Difficult  % Lightly obscured  @ Heavily obscured  ~ Shallow water  W Deep water  + Door  v Pit";
        /// <summary>Underground names for the same cells (terrain pass 2): Rubble = LowCover, Pool = ShallowWater, Chasm = DeepWater.</summary>
        public const string Aliases = "Rubble = LowCover (=), Pool = ShallowWater (~), Chasm = DeepWater (W)";

        /// <summary>No creature can be placed in it or forced into it as a free square (a closed Door can be opened by walking in: Map.CanStep).</summary>
        public static bool BlocksMove(Terrain t) => t == Terrain.Wall || t == Terrain.Obstacle || t == Terrain.DeepWater || t == Terrain.Door || t == Terrain.Pit;
        /// <summary>Blocks line of sight and line of effect, and gives Cover on every line it crosses.</summary>
        public static bool BlocksSight(Terrain t) => t == Terrain.Wall || t == Terrain.Obstacle || t == Terrain.Door;
        /// <summary>Entering it costs 2 squares of movement (VOL_RULES §5: one kind of difficult terrain).</summary>
        public static bool IsDifficult(Terrain t) => t == Terrain.LowCover || t == Terrain.Difficult || t == Terrain.ShallowWater;
        /// <summary>Forced movement into it is a collision (Crushing, VOL_RULES §5). Deep water just stops it; a Pit is a fall.</summary>
        public static bool Collides(Terrain t) => BlocksSight(t);
    }

    /// <summary>A rectangle where one side's creatures are placed at the start of an encounter (inclusive bounds).</summary>
    public class SpawnZone
    {
        public string Side;   // "Party" or "Enemy"
        public int X0, Y0, X1, Y1;
        public bool Contains(GridPosition p) => p.X >= X0 && p.X <= X1 && p.Y >= Y0 && p.Y <= Y1;
    }

    /// <summary>
    /// A battlemap: size, a terrain code per cell, spawn zones per side. One file per map under
    /// <c>Assets/StreamingAssets/Data/Core/Maps/&lt;name&gt;.xml</c>; the generator (MapGenerator) writes the same format,
    /// and hand-made maps use it too. Row k of &lt;rows&gt; is y = k; column j of a row is x = j.
    /// </summary>
    public class BattleMap
    {
        public string Name = "";
        public int Width, Height;
        /// <summary>Generator provenance (empty on a hand-made map): dominant biome, the blended one, its share, water feature, seed.</summary>
        public string Biome = "", SecondaryBiome = "", Water = "";
        public int MixPercent;
        public int Seed;
        public Terrain[,] Cells;
        public List<SpawnZone> SpawnZones = new List<SpawnZone>();

        public BattleMap(int width, int height)
        {
            Width = width; Height = height;
            Cells = new Terrain[width, height];
        }

        /// <summary>The old flat field: every cell Open, no spawn zones (the runner's fixed placement is used).</summary>
        public static BattleMap OpenField(int width, int height) => new BattleMap(width, height) { Name = "Open field" };

        public bool InBounds(int x, int y) => x >= 0 && x < Width && y >= 0 && y < Height;
        public Terrain At(int x, int y) => InBounds(x, y) ? Cells[x, y] : Terrain.Open;
        public bool HasTerrain { get { foreach (var c in Cells) if (c != Terrain.Open) return true; return false; } }

        /// <summary>One line: name, biome, water, seed, size.</summary>
        public string Describe()
        {
            var sb = new StringBuilder(Name);
            if (!string.IsNullOrEmpty(Biome))
            {
                sb.Append($" — {Biome}");
                if (!string.IsNullOrEmpty(SecondaryBiome)) sb.Append($" + {SecondaryBiome} {MixPercent}%");
                sb.Append($", water {(string.IsNullOrEmpty(Water) ? "None" : Water)}, seed {Seed}");
            }
            sb.Append($", {Width}x{Height}");
            return sb.ToString();
        }

        // ── Spawning ──────────────────────────────────────────────────────────

        /// <summary>
        /// The cells of a side's spawn zones a creature can stand in and walk out of: passable, and connected by a
        /// walkable path to the other side's zone (a pocket sealed off by obstacles is not offered).
        /// </summary>
        public List<GridPosition> SpawnCells(string side)
        {
            var mine  = SpawnZones.Where(z => z.Side == side).ToList();
            var other = SpawnZones.Where(z => z.Side != side).ToList();
            var reach = Reachable(AllCells().Where(p => other.Any(z => z.Contains(p)) && !TerrainRules.BlocksMove(Cells[p.X, p.Y])));
            reach.RemoveWhere(p => TerrainRules.BlocksMove(Cells[p.X, p.Y]));   // doors on the way count, but nobody spawns in one
            return AllCells().Where(p => mine.Any(z => z.Contains(p)) && reach.Contains(p)).ToList();
        }

        IEnumerable<GridPosition> AllCells()
        {
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                yield return new GridPosition(x, y);
        }

        /// <summary>Every cell a walker can reach from any of `starts` (terrain only; diagonals may not cut a Wall/Obstacle corner).</summary>
        public HashSet<GridPosition> Reachable(IEnumerable<GridPosition> starts)
        {
            var seen = new HashSet<GridPosition>(starts);
            var q = new Queue<GridPosition>(seen);
            while (q.Count > 0)
            {
                var p = q.Dequeue();
                foreach (var n in p.Neighbours())
                    if (CanStep(p, n) && seen.Add(n)) q.Enqueue(n);
            }
            return seen;
        }

        /// <summary>A one-square step a walker may take, ignoring creatures: into a passable cell or a closed Door (the walker
        /// opens it), never into or out of a Pit; a diagonal step may not squeeze past the corner of a Wall, Obstacle or
        /// Door, nor go through a doorway.</summary>
        public bool CanStep(GridPosition a, GridPosition b)
        {
            if (!InBounds(b.X, b.Y)) return false;
            var tb = Cells[b.X, b.Y];
            if (tb != Terrain.Door && TerrainRules.BlocksMove(tb)) return false;
            if (At(a.X, a.Y) == Terrain.Pit) return false;   // can't climb out (this pass)
            if (a.X != b.X && a.Y != b.Y)
            {
                if (tb == Terrain.Door || At(a.X, a.Y) == Terrain.Door) return false;
                if (TerrainRules.BlocksSight(At(a.X, b.Y)) || TerrainRules.BlocksSight(At(b.X, a.Y))) return false;
            }
            return true;
        }

        /// <summary>A copy (a door opened in one encounter stays shut in the next).</summary>
        public BattleMap Clone()
        {
            var m = (BattleMap)MemberwiseClone();
            m.Cells = (Terrain[,])Cells.Clone();
            m.SpawnZones = new List<SpawnZone>(SpawnZones);
            return m;
        }

        // ── ASCII ─────────────────────────────────────────────────────────────

        /// <summary>The map as text, row y = 0 first; `overlay` puts a character on a cell (creatures).</summary>
        public List<string> Rows(Func<int, int, char?> overlay = null)
        {
            var rows = new List<string>();
            for (int y = 0; y < Height; y++)
            {
                var sb = new StringBuilder(Width);
                for (int x = 0; x < Width; x++)
                    sb.Append(overlay?.Invoke(x, y) ?? TerrainRules.Code(Cells[x, y]));
                rows.Add(sb.ToString());
            }
            return rows;
        }

        // ── File ──────────────────────────────────────────────────────────────

        public static string MapsFolder =>
            Path.Combine(UnityEngine.Application.streamingAssetsPath, "Data", "Core", "Maps");

        /// <summary>A path as given if that file exists, else Core/Maps/&lt;name&gt;(.xml).</summary>
        public static string Resolve(string nameOrPath)
        {
            if (File.Exists(nameOrPath)) return Path.GetFullPath(nameOrPath);
            var file = nameOrPath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? nameOrPath : nameOrPath + ".xml";
            var p = Path.Combine(MapsFolder, file);
            if (File.Exists(p)) return p;
            throw new FileNotFoundException($"Map '{nameOrPath}' not found (as a path, or in {MapsFolder})");
        }

        /// <summary>Load a map file. Any malformed part (size, row length, unknown code, a missing side's zone) throws.</summary>
        public static BattleMap Load(string path)
        {
            var root = XDocument.Load(path).Root;
            if (root == null || root.Name.LocalName != "Map") throw new FormatException($"{path}: root element must be <Map>");
            string Req(string n) => root.Element(n)?.Value.Trim() ?? throw new FormatException($"{path}: <{n}> missing");
            int Int(string s, string what) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                ? v : throw new FormatException($"{path}: {what} '{s}' is not an integer");

            var m = new BattleMap(Int(Req("width"), "width"), Int(Req("height"), "height"))
            {
                Name           = root.Element("name")?.Value.Trim() ?? Path.GetFileNameWithoutExtension(path),
                Biome          = root.Element("biome")?.Value.Trim() ?? "",
                SecondaryBiome = root.Element("secondaryBiome")?.Value.Trim() ?? "",
                Water          = root.Element("water")?.Value.Trim() ?? "",
            };
            if (m.Width < 2 || m.Height < 2) throw new FormatException($"{path}: map must be at least 2x2");
            if (root.Element("mixPercent") != null) m.MixPercent = Int(root.Element("mixPercent").Value.Trim(), "mixPercent");
            if (root.Element("seed") != null)       m.Seed       = Int(root.Element("seed").Value.Trim(), "seed");

            var rows = root.Element("rows")?.Elements("row").Select(r => r.Value.Trim()).ToList()
                       ?? throw new FormatException($"{path}: <rows> missing");
            if (rows.Count != m.Height) throw new FormatException($"{path}: {rows.Count} rows, height is {m.Height}");
            for (int y = 0; y < m.Height; y++)
            {
                if (rows[y].Length != m.Width) throw new FormatException($"{path}: row {y} has {rows[y].Length} cells, width is {m.Width}");
                for (int x = 0; x < m.Width; x++)
                    if (!TerrainRules.TryParse(rows[y][x], out m.Cells[x, y]))
                        throw new FormatException($"{path}: row {y} col {x}: unknown cell code '{rows[y][x]}' ({TerrainRules.Legend})");
            }

            foreach (var z in root.Element("spawnZones")?.Elements("zone") ?? Enumerable.Empty<XElement>())
            {
                string A(string n) => z.Attribute(n)?.Value ?? throw new FormatException($"{path}: <zone> needs {n}=");
                var zone = new SpawnZone { Side = A("side"), X0 = Int(A("x0"), "x0"), Y0 = Int(A("y0"), "y0"), X1 = Int(A("x1"), "x1"), Y1 = Int(A("y1"), "y1") };
                if (zone.Side != "Party" && zone.Side != "Enemy") throw new FormatException($"{path}: zone side must be Party or Enemy, got '{zone.Side}'");
                if (!m.InBounds(zone.X0, zone.Y0) || !m.InBounds(zone.X1, zone.Y1) || zone.X0 > zone.X1 || zone.Y0 > zone.Y1)
                    throw new FormatException($"{path}: {zone.Side} zone ({zone.X0},{zone.Y0})-({zone.X1},{zone.Y1}) is out of bounds or inverted");
                m.SpawnZones.Add(zone);
            }
            foreach (var side in new[] { "Party", "Enemy" })
                if (m.SpawnZones.All(z => z.Side != side)) throw new FormatException($"{path}: no {side} spawn zone");
            return m;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, ToXml(), new UTF8Encoding(false));
        }

        public string ToXml()
        {
            var root = new XElement("Map",
                new XElement("name", Name),
                new XElement("width", Width),
                new XElement("height", Height));
            if (!string.IsNullOrEmpty(Biome))
            {
                root.Add(new XElement("biome", Biome));
                if (!string.IsNullOrEmpty(SecondaryBiome))
                {
                    root.Add(new XElement("secondaryBiome", SecondaryBiome));
                    root.Add(new XElement("mixPercent", MixPercent));
                }
                root.Add(new XElement("water", string.IsNullOrEmpty(Water) ? "None" : Water));
                root.Add(new XElement("seed", Seed));
            }
            root.Add(new XElement("rows", Rows().Select(r => new XElement("row", r))));
            root.Add(new XElement("spawnZones", SpawnZones.Select(z => new XElement("zone",
                new XAttribute("side", z.Side), new XAttribute("x0", z.X0), new XAttribute("y0", z.Y0),
                new XAttribute("x1", z.X1), new XAttribute("y1", z.Y1)))));
            var doc = new XDocument(new XDeclaration("1.0", "utf-8", null),
                new XComment(" Battlemap (terrain pass 1). Row k = y k, column j = x j. Codes: " + TerrainRules.Legend + " "),
                root);
            return doc.Declaration + "\n" + doc.ToString() + "\n";
        }
    }
}
