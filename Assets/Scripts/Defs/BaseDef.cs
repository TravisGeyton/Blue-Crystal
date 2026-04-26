using System.Xml.Linq;
using UnityEngine;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// Root class for every game data definition.
    /// All Defs are identified by their defName — a unique string key
    /// used by the DefDatabase and referenced in XML cross-links.
    /// </summary>
    public abstract class BaseDef
    {
        // ── Identity ──────────────────────────────────────────────────────────
        
        /// <summary>Unique identifier. Used for all cross-references in XML.</summary>
        public string defName;
        
        /// <summary>Human-readable display name shown in UI.</summary>
        public string label;
        
        /// <summary>Flavour / tooltip text.</summary>
        public string description;

        // ── Loading ───────────────────────────────────────────────────────────

        /// <summary>
        /// Populate this Def from an XElement. Override in subclasses to load
        /// type-specific fields. Always call base.LoadFromXml(xml) first.
        /// </summary>
        public virtual void LoadFromXml(XElement xml)
        {
            defName     = xml.Element("defName")?.Value ?? "";
            label       = xml.Element("label")?.Value ?? defName;
            description = xml.Element("description")?.Value ?? "";

            if (string.IsNullOrEmpty(defName))
                Debug.LogWarning($"[BlueCrystal] Def of type {GetType().Name} loaded with empty defName.");
        }

        /// <summary>
        /// Called after ALL defs are loaded. Use to resolve cross-references
        /// (e.g. look up a damage type by defName and cache the reference).
        /// </summary>
        public virtual void ResolveReferences() { }

        // ── Utilities ─────────────────────────────────────────────────────────

        public override string ToString() => $"{GetType().Name}({defName})";

        /// <summary>
        /// Safely read a string element value.
        /// </summary>
        protected static string ReadString(XElement xml, string elementName, string fallback = "")
            => xml.Element(elementName)?.Value ?? fallback;

        /// <summary>
        /// Safely read an int element value.
        /// </summary>
        protected static int ReadInt(XElement xml, string elementName, int fallback = 0)
            => int.TryParse(xml.Element(elementName)?.Value, out int v) ? v : fallback;

        /// <summary>
        /// Safely read a float element value.
        /// </summary>
        protected static float ReadFloat(XElement xml, string elementName, float fallback = 0f)
            => float.TryParse(xml.Element(elementName)?.Value,
               System.Globalization.NumberStyles.Float,
               System.Globalization.CultureInfo.InvariantCulture,
               out float v) ? v : fallback;

        /// <summary>
        /// Safely read a bool element value.
        /// </summary>
        protected static bool ReadBool(XElement xml, string elementName, bool fallback = false)
            => bool.TryParse(xml.Element(elementName)?.Value, out bool v) ? v : fallback;

        /// <summary>
        /// Read a list of string values from an element containing &lt;li&gt; children.
        /// e.g. &lt;properties&gt;&lt;li&gt;Heavy&lt;/li&gt;&lt;li&gt;Reach&lt;/li&gt;&lt;/properties&gt;
        /// </summary>
        protected static System.Collections.Generic.List<string> ReadStringList(XElement xml, string elementName)
        {
            var result = new System.Collections.Generic.List<string>();
            var container = xml.Element(elementName);
            if (container == null) return result;
            foreach (var li in container.Elements("li"))
                if (!string.IsNullOrEmpty(li.Value))
                    result.Add(li.Value.Trim());
            return result;
        }
    }
}
