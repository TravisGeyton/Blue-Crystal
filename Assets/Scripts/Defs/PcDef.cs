using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// A test PC (PcDefs/*.xml): race, level, attribute priorities, armour, weapon and the abilities
    /// by tree and slot. CharacterBuilder.Build turns it into a Combatant through PcFormula; the
    /// attribute allocation rule (R25) stays in code — the def only lists the priorities.
    ///
    ///   &lt;racial&gt;   the race's tree:   &lt;AtWill1&gt;Lycopex_Bite&lt;/AtWill1&gt; …
    ///   &lt;slot1Tree&gt; + &lt;slot1&gt;  the slot-1 tree, same shape
    ///
    /// Each child of &lt;racial&gt; / &lt;slot1&gt; is named for the slot and holds an AbilityDef defName; the
    /// ability's own tree and slot must agree (checked when the PC is built). Abilities are added in
    /// XML order, racial first: that order is the order of the Combatant's AtWills / CooldownAbilities,
    /// which the AI reads. &lt;selfCheck&gt; holds the numbers CharacterBuilder.SelfCheck expects.
    /// Unknown fields are a load error.
    /// </summary>
    public class PcDef : BaseDef
    {
        static readonly HashSet<string> Known = new HashSet<string>
        {
            "defName", "label", "description", "race", "level", "attributePriorities",
            "armour", "weapon", "racial", "slot1Tree", "slot1", "selfCheck", "healsAllies",
        };

        /// <summary>The order of the numbers in a &lt;selfCheck&gt; level.</summary>
        public static readonly string[] CheckFields =
            { "POW", "AGI", "STA", "INT", "CUN", "PER", "AD", "Reflex", "Metal", "Moxie", "PD", "RallyValue", "Rallies", "Initiative", "Speed", "LifePoints" };

        public string race;
        public int    level;
        public List<string> attributePriorities = new List<string>();
        public string armour;
        /// <summary>The equipped WeaponDef: every Weapon-keyword ability rolls its die and deals its type.</summary>
        public string weapon = "";
        /// <summary>
        /// Sim tactic (Mosskin): before attacking, if an ally is below 60 % PD and has a Rally, spend the
        /// Standard Action to have that ally spend a Rally and regain the Rally value (VOL_RULES §12: the
        /// target spends the Rally). Not tied to an ability or a cooldown yet.
        /// </summary>
        public bool healsAllies;
        public string slot1Tree;
        /// <summary>(tree, slot, ability defName) in XML order, racial first.</summary>
        public List<(string tree, string slot, string ability)> abilities = new List<(string, string, string)>();
        /// <summary>Level → expected numbers in CheckFields order.</summary>
        public Dictionary<int, int[]> selfCheck = new Dictionary<int, int[]>();

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            string where = $"PcDef '{defName}'";
            foreach (var el in xml.Elements())
                if (!Known.Contains(el.Name.LocalName))
                    throw new System.FormatException($"{where}: unknown field <{el.Name.LocalName}>");

            race   = Required(xml, "race", where);
            level  = int.TryParse(Required(xml, "level", where), out int lv) && lv >= 1 ? lv
                   : throw new System.FormatException($"{where}: <level> must be a whole number ≥ 1");
            attributePriorities = Required(xml, "attributePriorities", where)
                .Split(',').Select(s => s.Trim()).Where(s => s != "").ToList();
            foreach (var s in attributePriorities)
                if (System.Array.IndexOf(AbilityDef.Stats, s) < 0)
                    throw new System.FormatException($"{where}: unknown attribute '{s}' in <attributePriorities>");
            if (attributePriorities.Count < 2 || attributePriorities.Distinct().Count() != attributePriorities.Count)
                throw new System.FormatException($"{where}: <attributePriorities> needs at least two different attributes");
            armour    = Required(xml, "armour", where);
            weapon    = ReadString(xml, "weapon");
            var heals = ReadString(xml, "healsAllies", "false");
            healsAllies = bool.TryParse(heals, out bool hb) ? hb
                        : throw new System.FormatException($"{where}: <healsAllies> must be true or false, not '{heals}'");
            slot1Tree = Required(xml, "slot1Tree", where);

            abilities.Clear();
            ReadGroup(xml, "racial", race, where);
            ReadGroup(xml, "slot1", slot1Tree, where);

            selfCheck.Clear();
            var chk = xml.Element("selfCheck");
            if (chk != null)
                foreach (var l in chk.Elements())
                {
                    var name = l.Name.LocalName;
                    if (!name.StartsWith("L") || !int.TryParse(name.Substring(1), out int at))
                        throw new System.FormatException($"{where}: <selfCheck> children are <L1>, <L11> …, not <{name}>");
                    var nums = l.Value.Split(',').Select(s => s.Trim()).ToArray();
                    if (nums.Length != CheckFields.Length || nums.Any(n => !int.TryParse(n, out _)))
                        throw new System.FormatException($"{where}: <selfCheck><{name}> needs {CheckFields.Length} numbers ({string.Join(" ", CheckFields)})");
                    selfCheck[at] = nums.Select(int.Parse).ToArray();
                }
        }

        void ReadGroup(XElement xml, string group, string tree, string where)
        {
            var g = xml.Element(group) ?? throw new System.FormatException($"{where}: <{group}> is required");
            foreach (var el in g.Elements())
            {
                if (System.Array.IndexOf(AbilityDef.Slots, el.Name.LocalName) < 0)
                    throw new System.FormatException($"{where}: <{group}><{el.Name.LocalName}> is not a slot. Valid: {string.Join(", ", AbilityDef.Slots)}");
                if (string.IsNullOrWhiteSpace(el.Value))
                    throw new System.FormatException($"{where}: <{group}><{el.Name.LocalName}> is empty");
                abilities.Add((tree, el.Name.LocalName, el.Value.Trim()));
            }
        }

        static string Required(XElement xml, string name, string where)
        {
            var v = xml.Element(name)?.Value;
            if (string.IsNullOrEmpty(v)) throw new System.FormatException($"{where}: <{name}> is required");
            return v;
        }
    }
}
