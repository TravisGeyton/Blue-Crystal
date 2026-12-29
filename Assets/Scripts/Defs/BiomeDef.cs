using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// A biome for the battlemap generator (terrain pass 1): how much of each cell type it scatters, how big its clumps
    /// grow, and which water features it allows. Densities are the share of the map's cells (0.10 = a tenth).
    /// Unknown fields are a load error.
    /// </summary>
    public class BiomeDef : BaseDef
    {
        public static readonly string[] WaterStyles = { "None", "Pond", "River", "LakeEdge" };
        public static readonly string[] Families    = { "Wilderness", "Cave", "Dungeon" };
        static readonly HashSet<string> Known = new HashSet<string>
        {
            "defName", "label", "description", "family",
            "obstacle", "lowCover", "difficult", "lightObscured", "heavyObscured", "shallowWater", "clusterSize", "water",
            "wallFill", "smoothing", "chasms",
            "roomMin", "roomMax", "rooms", "doorChance", "wideCorridors", "collapse", "pits", "floodedRooms", "breaches",
        };

        /// <summary>Which generator (terrain pass 2): Wilderness (pass 1), Cave (cellular automaton), Dungeon (rooms and
        /// corridors). A Cave/Dungeon palette is named Family_Palette (Cave_Flooded) and asked for as "Cave:Flooded".</summary>
        public string family = "Wilderness";
        // Cave: the share of cells that start as rock, the smoothing passes, how many chasm cracks.
        // obstacle = pillars, lowCover = rubble, shallowWater = pools, difficult = loose ground.
        public float wallFill = 0.45f;
        public int   smoothing = 4;
        public int   chasms;
        // Dungeon: room side range, how many rooms to try for, the chance a 1-wide room entrance gets a door, the share of
        // corridors 2 wide, the share of corridor squares collapsed (Difficult / rubble), expected pits, flooded rooms, and
        // breaches (broken walls with LightObscured around them; Ruin). obstacle/lowCover/difficult scatter inside rooms.
        public int   roomMin = 4, roomMax = 8, rooms = 6;
        public float doorChance = 0.6f, wideCorridors = 0.3f, collapse = 0.1f, pits;
        public int   floodedRooms, breaches;

        public float obstacle, lowCover, difficult, lightObscured, heavyObscured, shallowWater;
        /// <summary>A scattered feature grows into a clump of 1..clusterSize cells.</summary>
        public int clusterSize = 3;
        /// <summary>The water features this biome allows (WaterStyles); the generator picks one by the seed.</summary>
        public List<string> water = new List<string>();

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            foreach (var e in xml.Elements())
                if (!Known.Contains(e.Name.LocalName))
                    throw new FormatException($"BiomeDef {defName}: unknown field <{e.Name.LocalName}>");

            float F(string n)
            {
                var s = xml.Element(n)?.Value.Trim();
                if (s == null) return 0f;
                if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) || v < 0f || v > 1f)
                    throw new FormatException($"BiomeDef {defName}: <{n}> must be a share between 0 and 1, got '{s}'");
                return v;
            }
            obstacle      = F("obstacle");
            lowCover      = F("lowCover");
            difficult     = F("difficult");
            lightObscured = F("lightObscured");
            heavyObscured = F("heavyObscured");
            shallowWater  = F("shallowWater");
            clusterSize   = ReadInt(xml, "clusterSize", 3);
            family        = xml.Element("family")?.Value.Trim() ?? "Wilderness";
            if (!Families.Contains(family)) throw new FormatException($"BiomeDef {defName}: family '{family}' is not one of {string.Join(", ", Families)}");
            if (xml.Element("wallFill") != null) wallFill = F("wallFill");
            smoothing     = ReadInt(xml, "smoothing", 4);
            chasms        = ReadInt(xml, "chasms", 0);
            roomMin       = ReadInt(xml, "roomMin", 4);
            roomMax       = ReadInt(xml, "roomMax", 8);
            rooms         = ReadInt(xml, "rooms", 6);
            if (roomMin < 3 || roomMax < roomMin) throw new FormatException($"BiomeDef {defName}: need 3 <= roomMin <= roomMax");
            if (xml.Element("doorChance") != null)    doorChance    = F("doorChance");
            if (xml.Element("wideCorridors") != null) wideCorridors = F("wideCorridors");
            if (xml.Element("collapse") != null)      collapse      = F("collapse");
            var ps = xml.Element("pits")?.Value.Trim();
            if (ps != null && (!float.TryParse(ps, NumberStyles.Float, CultureInfo.InvariantCulture, out pits) || pits < 0))
                throw new FormatException($"BiomeDef {defName}: <pits> must be a number >= 0 (expected count), got '{ps}'");
            floodedRooms  = ReadInt(xml, "floodedRooms", 0);
            breaches      = ReadInt(xml, "breaches", 0);
            if (clusterSize < 1) throw new FormatException($"BiomeDef {defName}: <clusterSize> must be at least 1");
            water = xml.Element("water")?.Elements("li").Select(e => e.Value.Trim()).ToList() ?? new List<string>();
            if (water.Count == 0) water.Add("None");
            foreach (var w in water)
                if (!WaterStyles.Contains(w))
                    throw new FormatException($"BiomeDef {defName}: water style '{w}' is not one of {string.Join(", ", WaterStyles)}");
        }
    }
}
