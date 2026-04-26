using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// Defines a damage type. All damage has a type — types interact with
    /// resistances and with the Instar adaptation system between cycles.
    /// </summary>
    public class DamageTypeDef : BaseDef
    {
        /// <summary>Physical | Elemental | Other</summary>
        public string category;

        /// <summary>
        /// Display colour in hex for UI indicators. e.g. "FF4444" for fire.
        /// </summary>
        public string displayColour;

        /// <summary>
        /// Which skill tree primarily produces this damage type.
        /// Used by the Instar adaptation tracker.
        /// </summary>
        public string primaryTree;

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            category      = ReadString(xml, "category", "Physical");
            displayColour = ReadString(xml, "displayColour", "FFFFFF");
            primaryTree   = ReadString(xml, "primaryTree");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Defines a condition (status effect). Conditions are binary states —
    /// a character either has a condition or they don't.
    /// Specific rules override the defaults defined here.
    /// </summary>
    public class ConditionDef : BaseDef
    {
        /// <summary>
        /// Default duration. "SaveEnds" | "EndOfNextTurn" | "Permanent" | "Custom"
        /// </summary>
        public string defaultDuration = "EndOfNextTurn";

        /// <summary>Whether this condition grants Combat Superiority to attackers.</summary>
        public bool grantsCS;

        /// <summary>Whether this condition prevents the target from taking actions.</summary>
        public bool preventsActions;

        /// <summary>Whether this condition prevents flanking contribution/benefit.</summary>
        public bool preventsFlanking;

        /// <summary>Whether this condition prevents Opportunity Actions.</summary>
        public bool preventsOpportunityActions;

        /// <summary>Flat modifier to the affected character's Speed. Negative = slower.</summary>
        public int speedModifier;

        /// <summary>Whether hits against this character automatically crit (Helpless).</summary>
        public bool autoCrit;

        /// <summary>Whether the character is immobile (can still be force-moved).</summary>
        public bool immobilized;

        /// <summary>Whether the character cannot be force-moved (Restrained).</summary>
        public bool cannotBeForceMoved;

        /// <summary>Damage reduction while in this condition (Insubstantial = 0.5).</summary>
        public float damageMultiplier = 1f;

        /// <summary>Flat modifier to all attack rolls while in this condition.</summary>
        public int attackRollModifier;

        /// <summary>Flat modifier to all defenses while in this condition.</summary>
        public int defenseModifier;

        /// <summary>
        /// For conditions that deal damage each turn (Ongoing X damage).
        /// Damage amount defined by the ability that applies the condition, not here.
        /// </summary>
        public bool dealsOngoingDamage;

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            defaultDuration            = ReadString(xml, "defaultDuration", "EndOfNextTurn");
            grantsCS                   = ReadBool  (xml, "grantsCS");
            preventsActions            = ReadBool  (xml, "preventsActions");
            preventsFlanking           = ReadBool  (xml, "preventsFlanking");
            preventsOpportunityActions = ReadBool  (xml, "preventsOpportunityActions");
            speedModifier              = ReadInt   (xml, "speedModifier");
            autoCrit                   = ReadBool  (xml, "autoCrit");
            immobilized                = ReadBool  (xml, "immobilized");
            cannotBeForceMoved         = ReadBool  (xml, "cannotBeForceMoved");
            damageMultiplier           = ReadFloat (xml, "damageMultiplier", 1f);
            attackRollModifier         = ReadInt   (xml, "attackRollModifier");
            defenseModifier            = ReadInt   (xml, "defenseModifier");
            dealsOngoingDamage         = ReadBool  (xml, "dealsOngoingDamage");
        }
    }
}
