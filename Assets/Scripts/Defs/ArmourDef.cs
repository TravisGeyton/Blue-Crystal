using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// Defines an armour archetype.
    /// Stat bonuses come from the Armor SKILL TREE, not the item.
    /// This Def only stores what the item itself provides.
    /// </summary>
    public class ArmourDef : BaseDef
    {
        // ── Category ──────────────────────────────────────────────────────────
        
        /// <summary>ExtraLight | Light | Medium | Heavy</summary>
        public string category;

        // ── Combat bonuses ────────────────────────────────────────────────────

        /// <summary>Flat bonus added to AD while wearing this armour.</summary>
        public int adBonus;

        /// <summary>
        /// Cap on the AGI term of Active Defense (VoL §1: min(floor(AGI ÷ 5), cap)). No armour def carries
        /// one yet, so a missing &lt;maxAgiCap&gt; means uncapped (Uncapped). FLAGGED: needs values per armour.
        /// </summary>
        public int maxAgiCap = Uncapped;
        public const int Uncapped = int.MaxValue;

        /// <summary>Speed modifier. Positive = faster (ExtraLight +2, Light +1).</summary>
        public int speedModifier;

        /// <summary>Bonus to Metal saving throws.</summary>
        public int metalSaveBonus;

        /// <summary>Bonus to Reflex saving throws.</summary>
        public int reflexSaveBonus;

        /// <summary>
        /// Fortify X: converts a critical hit to a normal hit X times per Dungeon.
        /// Passive, automatic trigger. 0 = no Fortify.
        /// </summary>
        public int fortify;

        // ── Economy ───────────────────────────────────────────────────────────
        
        public int baseValue;
        public string unlockedBy;

        /// <summary>
        /// If true, this armour must be custom-crafted for a specific character.
        /// Cannot be looted and equipped directly.
        /// </summary>
        public bool customFitted;

        // ── Loading ───────────────────────────────────────────────────────────

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            category        = ReadString(xml, "category", "Light");
            adBonus         = ReadInt   (xml, "adBonus");
            speedModifier   = ReadInt   (xml, "speedModifier");
            maxAgiCap       = ReadInt   (xml, "maxAgiCap", Uncapped);
            metalSaveBonus  = ReadInt   (xml, "metalSaveBonus");
            reflexSaveBonus = ReadInt   (xml, "reflexSaveBonus");
            fortify         = ReadInt   (xml, "fortify");
            baseValue       = ReadInt   (xml, "baseValue");
            unlockedBy      = ReadString(xml, "unlockedBy");
            customFitted    = ReadBool  (xml, "customFitted");
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        public bool IsExtraLight => category == "ExtraLight";
        public bool IsLight      => category == "Light";
        public bool IsMedium     => category == "Medium";
        public bool IsHeavy      => category == "Heavy";
        public bool HasFortify   => fortify > 0;
    }
}
