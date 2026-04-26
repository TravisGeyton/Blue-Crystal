using System.Collections.Generic;
using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// Defines a weapon archetype. Materials modify base stats separately —
    /// this entry represents the weapon type, not a specific material instance.
    /// </summary>
    public class WeaponDef : BaseDef
    {
        // ── Combat stats ──────────────────────────────────────────────────────
        
        /// <summary>defName of the DamageTypeDef this weapon deals.</summary>
        public string damageType;

        /// <summary>Die notation for weapon damage. e.g. "d6", "d8", "d12", "2d4"</summary>
        public string weaponDie;

        /// <summary>Which stat adds to damage. e.g. "POW", "AGI"</summary>
        public string damageStat;

        /// <summary>Flat bonus or penalty to hit rolls.</summary>
        public int hitBonus;

        /// <summary>Critical hit chance as a decimal. Default 0.05 (5%).</summary>
        public float critChance = 0.05f;

        // ── Handling ──────────────────────────────────────────────────────────

        /// <summary>OneHanded | TwoHanded | Flexible | OffHand</summary>
        public string hands;

        /// <summary>
        /// If Flexible, the two-handed weapon die. e.g. Longsword is d8 one-handed,
        /// d10 two-handed. Store the two-handed die here.
        /// </summary>
        public string flexibleDie;

        // ── Economy ───────────────────────────────────────────────────────────
        
        public int baseValue;

        /// <summary>defName of the tech tree node that unlocks this weapon.</summary>
        public string unlockedBy;

        // ── Properties ────────────────────────────────────────────────────────

        /// <summary>
        /// Property tags. e.g. "Heavy", "Reach", "Light", "Thrown 4", "Brutal 1"
        /// These are string keys matched against property handler logic at runtime.
        /// </summary>
        public List<string> properties = new List<string>();

        // ── Loading ───────────────────────────────────────────────────────────

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            damageType  = ReadString(xml, "damageType");
            weaponDie   = ReadString(xml, "weaponDie", "d4");
            damageStat  = ReadString(xml, "damageStat", "POW");
            hitBonus    = ReadInt   (xml, "hitBonus");
            critChance  = ReadFloat (xml, "critChance", 0.05f);
            hands       = ReadString(xml, "hands", "OneHanded");
            flexibleDie = ReadString(xml, "flexibleDie");
            baseValue   = ReadInt   (xml, "baseValue");
            unlockedBy  = ReadString(xml, "unlockedBy");
            properties  = ReadStringList(xml, "properties");
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        public bool IsFlexible   => hands == "Flexible";
        public bool IsTwoHanded  => hands == "TwoHanded";
        public bool IsOneHanded  => hands == "OneHanded";
        public bool IsOffHand    => hands == "OffHand";
        public bool HasProperty(string prop) => properties.Contains(prop);
    }
}
