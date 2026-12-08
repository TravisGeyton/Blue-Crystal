using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// Dice notation ("d8", "1d8", "2d8", "4d10"): NdM rolls N dice of M sides; a missing N is 1.
    /// The one place dice are parsed and rolled.
    /// </summary>
    public static class Dice
    {
        static readonly Regex Whole  = new Regex(@"^\s*(\d*)d(\d+)\s*$");
        static readonly Regex InText = new Regex(@"(?<![A-Za-z0-9])(\d*)d(\d+)(?![A-Za-z0-9])");

        public static bool TryParse(string notation, out int count, out int sides)
        {
            count = sides = 0;
            if (string.IsNullOrEmpty(notation)) return false;
            var m = Whole.Match(notation);
            return m.Success && Read(m, out count, out sides);
        }

        /// <summary>Every dice group in a formula, in order (e.g. "2d8 + POW Slashing" → (2, 8)).</summary>
        public static System.Collections.Generic.List<(int count, int sides)> FindAll(string text)
        {
            var found = new System.Collections.Generic.List<(int, int)>();
            if (string.IsNullOrEmpty(text)) return found;
            foreach (Match m in InText.Matches(text))
            {
                if (!Read(m, out int c, out int s))
                    throw new System.FormatException($"Bad dice '{m.Value}' in '{text}'");
                found.Add((c, s));
            }
            return found;
        }

        /// <summary>Roll a notation. Empty = 0. Anything that isn't NdM throws.</summary>
        public static int Roll(string notation)
        {
            if (string.IsNullOrEmpty(notation)) return 0;
            if (!TryParse(notation, out int count, out int sides))
                throw new System.FormatException($"Not dice notation: '{notation}'");
            return Roll(count, sides);
        }

        public static int Roll(int count, int sides)
        {
            int t = 0;
            for (int i = 0; i < count; i++) t += UnityEngine.Random.Range(1, sides + 1);
            return t;
        }

        static bool Read(Match m, out int count, out int sides)
        {
            count = m.Groups[1].Value.Length > 0 ? int.Parse(m.Groups[1].Value) : 1;
            sides = int.Parse(m.Groups[2].Value);
            return count >= 1 && sides >= 2;
        }
    }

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
