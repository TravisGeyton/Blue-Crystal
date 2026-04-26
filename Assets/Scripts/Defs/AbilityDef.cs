using System.Collections.Generic;
using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// Defines an ability (active or passive) in a skill tree.
    ///
    /// HYBRID DESIGN:
    /// AbilityDef stores all the DATA for an ability (stats, targeting, cooldown,
    /// damage values, stat references). The BEHAVIOUR is handled by C# IAbilityEffect
    /// implementations registered in AbilityEffectRegistry.
    ///
    /// XML says: "this ability deals 1[W]+[POW] damage and applies Prone"
    /// C# says:  what DealDamage and ApplyCondition_Prone actually DO in the game.
    ///
    /// This means designers can create new abilities entirely in XML as long as
    /// the effect types they need already exist in C#.
    /// </summary>
    public class AbilityDef : BaseDef
    {
        // ── Tree placement ────────────────────────────────────────────────────

        /// <summary>defName of the SkillTreeDef this ability belongs to.</summary>
        public string treeDefName;

        /// <summary>
        /// Slot within the tree.
        /// AtWill1 | AtWill2 | Utility | PassiveBase | Tier1 |
        /// Tier2Active | Tier2Passive | Tier3 | SynergyAW1 | etc.
        /// </summary>
        public string treeSlot;

        // ── Frequency ─────────────────────────────────────────────────────────

        /// <summary>AtWill | CooldownX | CooldownXEscalating | Cooldown10 | Passive</summary>
        public string cooldownType = "AtWill";

        /// <summary>Base cooldown in rounds. Only relevant for Cooldown types.</summary>
        public int cooldownValue;

        // ── Action economy ────────────────────────────────────────────────────

        /// <summary>Standard | Move | Simple | Free | Opportunity | Reaction</summary>
        public string actionType = "Standard";

        // ── Targeting ─────────────────────────────────────────────────────────

        /// <summary>
        /// Melee1 | Melee2 | CloseBurstX | CloseBlastX | BurstX | Spaces | Personal
        /// For ranged values, use "Spaces" and set rangeValue.
        /// </summary>
        public string rangeType = "Melee1";

        /// <summary>Range in spaces, used when rangeType is "Spaces" or burst/blast sizes.</summary>
        public int rangeValue;

        /// <summary>Maximum number of targets. 0 = unlimited (area).</summary>
        public int maxTargets = 1;

        // ── Attack roll ───────────────────────────────────────────────────────

        /// <summary>
        /// Stat(s) used to hit. e.g. "POW" or "POW,STA" for synergy abilities
        /// that let the attacker choose. Attacker always uses the higher value.
        /// </summary>
        public List<string> attackStats = new List<string>();

        /// <summary>
        /// Defense(s) targeted. e.g. "AD" or "AD,Reflex" for synergy abilities.
        /// Attacker always targets the lower defense.
        /// </summary>
        public List<string> targetDefenses = new List<string>();

        /// <summary>Flat hit bonus from this ability (stacks with tree base bonus).</summary>
        public int hitBonus;

        // ── Damage ────────────────────────────────────────────────────────────

        /// <summary>
        /// Weapon die multiplier. e.g. 1 = 1[W], 2 = 2[W], 0 = no weapon die.
        /// </summary>
        public int weaponDieCount = 1;

        /// <summary>
        /// Additional dice beyond weapon die. e.g. "1d6", "2d4", "1d8"
        /// Empty string = no additional dice.
        /// </summary>
        public string additionalDice;

        /// <summary>
        /// Stat(s) added to damage. e.g. "POW" or "POW,STA" for synergy.
        /// When multiple stats listed, all are added (unlike attack which picks highest).
        /// </summary>
        public List<string> damageStats = new List<string>();

        /// <summary>defName of the DamageTypeDef for this ability's damage.</summary>
        public string damageType;

        /// <summary>If true, a miss deals half damage.</summary>
        public bool halfDamageOnMiss;

        // ── Effects ───────────────────────────────────────────────────────────

        /// <summary>
        /// List of effect keys. Each key maps to an IAbilityEffect implementation
        /// registered in AbilityEffectRegistry. Applied on hit unless the effect
        /// itself specifies otherwise (e.g. "OnMiss_Push2" triggers on miss).
        ///
        /// Examples: "ApplyCondition_Prone", "ForcedMovement_Push2",
        ///           "GrantShielding_STA", "AllowRally", "DealDamage"
        /// </summary>
        public List<string> effects = new List<string>();

        /// <summary>
        /// Effects triggered on miss (separate from on-hit effects).
        /// </summary>
        public List<string> missEffects = new List<string>();

        // ── Miss behaviour ────────────────────────────────────────────────────

        /// <summary>
        /// Special miss behaviour key. e.g. "NoEffect" | "HalfDamage" | "Custom"
        /// </summary>
        public string onMiss = "NoEffect";

        // ── Passive data (for passive abilities) ──────────────────────────────

        /// <summary>
        /// Passive stat modifiers applied while this ability is in the character's tree.
        /// Key = stat/defense name, Value = modifier amount.
        /// e.g. "AD" → 1 means +1 AD while this passive is active.
        /// </summary>
        public Dictionary<string, int> passiveModifiers = new Dictionary<string, int>();

        // ── Flavour ───────────────────────────────────────────────────────────

        /// <summary>
        /// Short evocative quote or flavour text shown in the ability tooltip.
        /// </summary>
        public string flavourText;

        // ── Loading ───────────────────────────────────────────────────────────

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);

            treeDefName    = ReadString(xml, "treeDefName");
            treeSlot       = ReadString(xml, "treeSlot", "AtWill1");
            cooldownType   = ReadString(xml, "cooldownType", "AtWill");
            cooldownValue  = ReadInt   (xml, "cooldownValue");
            actionType     = ReadString(xml, "actionType", "Standard");
            rangeType      = ReadString(xml, "rangeType", "Melee1");
            rangeValue     = ReadInt   (xml, "rangeValue");
            maxTargets     = ReadInt   (xml, "maxTargets", 1);
            hitBonus       = ReadInt   (xml, "hitBonus");
            weaponDieCount = ReadInt   (xml, "weaponDieCount", 1);
            additionalDice = ReadString(xml, "additionalDice");
            damageType     = ReadString(xml, "damageType");
            halfDamageOnMiss = ReadBool(xml, "halfDamageOnMiss");
            onMiss         = ReadString(xml, "onMiss", "NoEffect");
            flavourText    = ReadString(xml, "flavourText");

            // Multi-value stat fields use comma-separated values
            attackStats    = ParseCommaSeparated(xml, "attackStats");
            targetDefenses = ParseCommaSeparated(xml, "targetDefenses");
            damageStats    = ParseCommaSeparated(xml, "damageStats");

            // Effect lists use <li> children
            effects        = ReadStringList(xml, "effects");
            missEffects    = ReadStringList(xml, "missEffects");

            // Passive modifiers: <passiveModifiers><AD>1</AD><Reflex>1</Reflex></passiveModifiers>
            passiveModifiers.Clear();
            var passiveEl = xml.Element("passiveModifiers");
            if (passiveEl != null)
                foreach (var el in passiveEl.Elements())
                    if (int.TryParse(el.Value, out int v))
                        passiveModifiers[el.Name.LocalName] = v;
        }

        private static List<string> ParseCommaSeparated(XElement xml, string elementName)
        {
            var result = new List<string>();
            var val = xml.Element(elementName)?.Value;
            if (string.IsNullOrEmpty(val)) return result;
            foreach (var part in val.Split(','))
            {
                var trimmed = part.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                    result.Add(trimmed);
            }
            return result;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        public bool IsPassive     => cooldownType == "Passive";
        public bool IsAtWill      => cooldownType == "AtWill";
        public bool HasCooldown   => !IsPassive && !IsAtWill;
        public bool IsAreaEffect  => rangeType.StartsWith("CloseBurst") ||
                                     rangeType.StartsWith("CloseBlast") ||
                                     rangeType.StartsWith("Burst");
        public bool IsMeleeRange  => rangeType == "Melee1" || rangeType == "Melee2";
        public bool IsSelfOnly    => rangeType == "Personal";
    }
}
