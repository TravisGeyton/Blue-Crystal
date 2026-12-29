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
        static readonly HashSet<string> Known = new HashSet<string>
        {
            "defName", "label", "description",
            "obstacle", "lowCover", "difficult", "lightObscured", "heavyObscured", "shallowWater", "clusterSize", "water",
        };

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
            if (clusterSize < 1) throw new FormatException($"BiomeDef {defName}: <clusterSize> must be at least 1");
            water = xml.Element("water")?.Elements("li").Select(e => e.Value.Trim()).ToList() ?? new List<string>();
            if (water.Count == 0) water.Add("None");
            foreach (var w in water)
                if (!WaterStyles.Contains(w))
                    throw new FormatException($"BiomeDef {defName}: water style '{w}' is not one of {string.Join(", ", WaterStyles)}");
        }
    }
}
