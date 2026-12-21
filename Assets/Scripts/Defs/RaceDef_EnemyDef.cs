using System.Collections.Generic;
using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// Defines a playable race. Racial trees are always present and never synergize
    /// with Slot 1, 2, or 3. The stat array here is applied on top of the base stat
    /// value of 1 for all stats.
    /// </summary>
    public class RaceDef : BaseDef
    {
        // ── Stat array ────────────────────────────────────────────────────────
        // All stats start at 1. These are the bonuses added on top.

        public int powBonus;
        public int agiBonus;
        public int staBonus;
        public int intBonus;
        public int cunBonus;
        public int perBonus;

        /// <summary>Base Speed by species (VoL §1); armour adds its speedModifier. Required.</summary>
        public int baseSpeed;

        // ── Attack stat rules (from Racial GDD) ───────────────────────────────

        /// <summary>
        /// The stat used to hit with racial abilities.
        /// Always the race's second-highest stat modifier.
        /// </summary>
        public string racialToHitStat;

        /// <summary>
        /// The stat added to damage with racial abilities.
        /// Always the race's highest stat modifier.
        /// </summary>
        public string racialDamageStat;

        // ── Racial tree ───────────────────────────────────────────────────────

        /// <summary>
        /// defNames of abilities in this race's racial tree, in slot order.
        /// Order: AW1, AW2, Utility, PassiveBase, Tier1, Tier2, Tier3
        /// </summary>
        public List<string> racialAbilities = new List<string>();

        // ── Flavour ───────────────────────────────────────────────────────────

        public string analogue;  // e.g. "Wolf / Canine"

        // ── Loading ───────────────────────────────────────────────────────────

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            powBonus        = ReadInt   (xml, "powBonus");
            agiBonus        = ReadInt   (xml, "agiBonus");
            staBonus        = ReadInt   (xml, "staBonus");
            intBonus        = ReadInt   (xml, "intBonus");
            cunBonus        = ReadInt   (xml, "cunBonus");
            perBonus        = ReadInt   (xml, "perBonus");
            baseSpeed       = ReadInt   (xml, "baseSpeed");
            if (baseSpeed < 1)
                throw new System.FormatException($"RaceDef '{defName}' has no <baseSpeed> (VoL §1: Verdanthos 5, Theranyx 7, others 6)");
            racialToHitStat = ReadString(xml, "racialToHitStat");
            racialDamageStat= ReadString(xml, "racialDamageStat");
            analogue        = ReadString(xml, "analogue");
            racialAbilities = ReadStringList(xml, "racialAbilities");
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        /// <summary>Returns base stat value (1) plus racial bonus for a named stat.</summary>
        public int GetBaseStat(string statName) => statName switch
        {
            "POW" => 1 + powBonus,
            "AGI" => 1 + agiBonus,
            "STA" => 1 + staBonus,
            "INT" => 1 + intBonus,
            "CUN" => 1 + cunBonus,
            "PER" => 1 + perBonus,
            _     => 1,
        };
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Defines an enemy type including all combat statistics.
    /// Enemies use the same six stats as players — needed to calculate saves
    /// and damage bonuses consistently.
    /// </summary>
    public class EnemyDef : BaseDef
    {
        // ── Classification ────────────────────────────────────────────────────

        /// <summary>Minion | Standard | Elite | Prime</summary>
        public string enemyType = "Standard";

        /// <summary>
        /// Monster role (VoL §2) — required. A def without a valid role fails to load;
        /// it is a data error, not a default.
        /// </summary>
        public string role;

        public static readonly string[] Roles =
            { "Brute", "Soldier", "Skirmisher", "Controller", "Lurker", "Artillery" };

        /// <summary>Dungeon level this enemy is designed for.</summary>
        public int dungeonLevel = 1;

        /// <summary>
        /// Monster Level (VoL §2) — required; defenses, PD, attack and damage come from level + role + tier (MonsterMath).
        /// Set from dungeonLevel when added (RULES_GAP R10).
        /// </summary>
        public int level;

        public static readonly string[] Tiers = { "Minion", "Standard", "Elite", "Prime" };

        /// <summary>
        /// AI behaviour key. Maps to a registered IAIBehaviour in AIBehaviourRegistry.
        /// e.g. "Aggressive" | "Scout" | "Predator" | "Prey" | "Mindless"
        /// </summary>
        public string aiBehaviour = "Aggressive";

        /// <summary>EP cost to include in an encounter budget.</summary>
        public int epCost;

        // ── Stats ─────────────────────────────────────────────────────────────
        // Attributes are live (VoL §2): any rule or ability that names one
        // ("Ongoing INT Acid") reads it. They never feed defenses, PD, attack or damage.

        public int pow, agi, sta, intel, cun, per;

        // ── Legacy numbers: FLAVOUR ONLY ──────────────────────────────────────
        // Defenses, pd and lifePoints are not read by combat: MonsterMath derives defenses and PD
        // from level + role + tier (VoL §2), and monsters have no Life Points (VoL §8, RULED
        // 2026-12-16). Kept so the defs still load.

        public int ad;
        public int reflex;
        public int moxie;
        public int metal;

        // ── Health ────────────────────────────────────────────────────────────

        /// <summary>
        /// Passive Defense. For Minions this is always 1 (hardcoded by type).
        /// </summary>
        public int pd;

        /// <summary>Not read: monsters have no Life Points (VoL §8, RULED 2026-12-16). Flavour, like pd.</summary>
        public int lifePoints;

        // ── Movement ──────────────────────────────────────────────────────────

        public int speed = 5;

        // ── Resistances ───────────────────────────────────────────────────────

        /// <summary>
        /// Flat damage reduction per type.
        /// Key = DamageType defName, Value = resistance amount.
        /// e.g. "Void" → 5, "Fire" → 5
        /// </summary>
        public Dictionary<string, int> resistances = new Dictionary<string, int>();

        // ── Abilities ─────────────────────────────────────────────────────────

        /// <summary>Abilities available at will. Enemy uses these every turn.</summary>
        public List<EnemyAbilityEntry> atWillAbilities = new List<EnemyAbilityEntry>();

        /// <summary>Abilities triggered by specific conditions.</summary>
        public List<EnemyAbilityEntry> triggeredAbilities = new List<EnemyAbilityEntry>();

        /// <summary>
        /// Abilities with a flat cooldown (XML list name kept from 4E). No recharge dice —
        /// see EnemyRechargeAbility.
        /// </summary>
        public List<EnemyRechargeAbility> rechargeAbilities = new List<EnemyRechargeAbility>();

        // ── Minion fixed damage ───────────────────────────────────────────────

        /// <summary>
        /// For Minions only: fixed damage dealt on a hit.
        /// Determined by dungeon level, not rolled.
        /// </summary>
        public int minionFixedDamage;

        /// <summary>defName of DamageTypeDef for minion fixed damage.</summary>
        public string minionDamageType;

        // ── Prime special rules ───────────────────────────────────────────────

        /// <summary>
        /// Primes save against all ongoing effects at the START of their turn
        /// in addition to the END. Most conditions fall off after one round.
        /// </summary>
        public bool isPrime => enemyType == "Prime";

        /// <summary>
        /// The block carries Defiance (VoL §2, Monster Math §B.2): no Rally, once per encounter,
        /// restores 0.50 × max PD, +2 all defenses until the start of its next turn. &lt;defiance&gt;true&lt;/defiance&gt;.
        /// </summary>
        public bool defiance;

        /// <summary>
        /// Auras (VoL §2): &lt;auras&gt;&lt;li&gt;&lt;name/&gt;&lt;radius/&gt;&lt;damage/&gt;&lt;damageType/&gt;&lt;binary/&gt;&lt;/li&gt;&lt;/auras&gt;.
        /// A damage aura hits an enemy that ends its turn inside it. No def carries one yet.
        /// </summary>
        public List<EnemyAuraEntry> auras = new List<EnemyAuraEntry>();

        // ── Loading ───────────────────────────────────────────────────────────

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            enemyType       = ReadString(xml, "enemyType", "Standard");
            role            = ReadString(xml, "role").Trim();
            aiBehaviour     = ReadString(xml, "aiBehaviour", "Aggressive");
            dungeonLevel    = ReadInt   (xml, "dungeonLevel", 1);
            level           = ReadInt   (xml, "level");
            epCost          = ReadInt   (xml, "epCost");
            pow             = ReadInt   (xml, "pow", 1);
            agi             = ReadInt   (xml, "agi", 1);
            sta             = ReadInt   (xml, "sta", 1);
            intel           = ReadInt   (xml, "int", 1);
            cun             = ReadInt   (xml, "cun", 1);
            per             = ReadInt   (xml, "per", 1);
            ad              = ReadInt   (xml, "ad");
            reflex          = ReadInt   (xml, "reflex");
            moxie           = ReadInt   (xml, "moxie");
            metal           = ReadInt   (xml, "metal");
            pd              = enemyType == "Minion" ? 1 : ReadInt(xml, "pd");
            lifePoints      = ReadInt   (xml, "lifePoints");
            speed           = ReadInt   (xml, "speed", 5);
            minionFixedDamage = ReadInt (xml, "minionFixedDamage");
            minionDamageType  = ReadString(xml, "minionDamageType");
            defiance          = string.Equals(ReadString(xml, "defiance").Trim(), "true", System.StringComparison.OrdinalIgnoreCase);

            // Resistances: <resistances><Void>5</Void><Fire>5</Fire></resistances>
            resistances.Clear();
            var resistEl = xml.Element("resistances");
            if (resistEl != null)
                foreach (var el in resistEl.Elements())
                    if (int.TryParse(el.Value, out int v))
                        resistances[el.Name.LocalName] = v;

            // At-will abilities
            atWillAbilities.Clear();
            var atWillEl = xml.Element("atWillAbilities");
            if (atWillEl != null)
                foreach (var el in atWillEl.Elements("li"))
                    atWillAbilities.Add(EnemyAbilityEntry.FromXml(el));

            // Triggered abilities
            triggeredAbilities.Clear();
            var triggeredEl = xml.Element("triggeredAbilities");
            if (triggeredEl != null)
                foreach (var el in triggeredEl.Elements("li"))
                    triggeredAbilities.Add(EnemyAbilityEntry.FromXml(el));

            // Auras
            auras.Clear();
            var aurasEl = xml.Element("auras");
            if (aurasEl != null)
                foreach (var el in aurasEl.Elements("li"))
                    auras.Add(new EnemyAuraEntry
                    {
                        name       = el.Element("name")?.Value.Trim() ?? "",
                        radius     = int.TryParse(el.Element("radius")?.Value, out int r) ? r : 1,
                        damage     = int.TryParse(el.Element("damage")?.Value, out int d) ? d : 0,
                        damageType = el.Element("damageType")?.Value.Trim() ?? "",
                        binary     = string.Equals(el.Element("binary")?.Value.Trim(), "true", System.StringComparison.OrdinalIgnoreCase),
                    });

            // Recharge abilities
            rechargeAbilities.Clear();
            var rechargeEl = xml.Element("rechargeAbilities");
            if (rechargeEl != null)
                foreach (var el in rechargeEl.Elements("li"))
                    rechargeAbilities.Add(EnemyRechargeAbility.FromXml(el));

            Validate();
        }

        /// <summary>
        /// Load-time checks. Throws FormatException; DefLoader reports it as a load error
        /// and the def is not registered.
        /// </summary>
        void Validate()
        {
            string where = $"EnemyDef '{defName}'";
            if (string.IsNullOrEmpty(role))
                throw new System.FormatException($"{where} has no <role>. Every monster needs one of: {string.Join(", ", Roles)}");
            if (System.Array.IndexOf(Roles, role) < 0)
                throw new System.FormatException($"{where}: unknown role '{role}'. Valid: {string.Join(", ", Roles)}");
            if (level < 1)
                throw new System.FormatException($"{where} has no <level> (or it is below 1). Every monster needs one (VoL §2)");
            if (System.Array.IndexOf(Tiers, enemyType) < 0)
                throw new System.FormatException($"{where}: unknown enemyType '{enemyType}'. Valid: {string.Join(", ", Tiers)}");
            foreach (var r in resistances.Keys)
                DamageTypes.Require(r, $"{where} resistances");
            if (IsMinion)
                DamageTypes.Require(minionDamageType, $"{where} minionDamageType");
            foreach (var a in atWillAbilities)      a.damageTypes = DamageFormula.Types(a.damageFormula, $"{where} ability '{a.name}'");
            foreach (var a in triggeredAbilities)
            {
                a.damageTypes = DamageFormula.Types(a.damageFormula, $"{where} ability '{a.name}'");
                if (a.action != "" && System.Array.IndexOf(EnemyAbilityEntry.TriggerActions, a.action) < 0)
                    throw new System.FormatException($"{where} triggered '{a.name}': unknown <action> '{a.action}'. Valid: {string.Join(", ", EnemyAbilityEntry.TriggerActions)}");
            }
            foreach (var a in rechargeAbilities)    a.damageTypes = DamageFormula.Types(a.damageFormula, $"{where} ability '{a.name}'");
            foreach (var a in auras)
            {
                if (string.IsNullOrEmpty(a.name)) throw new System.FormatException($"{where}: an aura has no <name>");
                if (a.damage > 0) DamageTypes.Require(a.damageType, $"{where} aura '{a.name}'");
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        public bool IsMinion   => enemyType == "Minion";
        public bool IsStandard => enemyType == "Standard";
        public bool IsElite    => enemyType == "Elite";
        public bool IsPrime    => enemyType == "Prime";
        public int  GetResistance(string damageType)
            => resistances.TryGetValue(damageType, out int r) ? r : 0;
    }

    /// <summary>An aura on an EnemyDef (VoL §2).</summary>
    public class EnemyAuraEntry
    {
        public string name, damageType;
        public int    radius = 1, damage;
        public bool   binary;
    }

    /// <summary>Inline ability data embedded in an EnemyDef.</summary>
    public class EnemyAbilityEntry
    {
        public string name;
        public string attackFormula;   // e.g. "AGI vs AD"
        public string damageFormula;   // e.g. "1d6 + AGI Slashing"
        /// <summary>Damage types named in damageFormula, checked at load (empty = no damage).</summary>
        public List<string> damageTypes = new List<string>();
        public List<string> effects = new List<string>();
        public string triggerCondition; // For triggered abilities only
        /// <summary>Triggered only: Reaction | Interrupt | Free | Passive. Empty = read from the description (VoL §5).</summary>
        public string action;
        public static readonly string[] TriggerActions = { "Reaction", "Interrupt", "Free", "Passive" };
        public string description;

        public static EnemyAbilityEntry FromXml(XElement el)
        {
            var entry = new EnemyAbilityEntry
            {
                name             = el.Element("name")?.Value ?? "",
                attackFormula    = el.Element("attackFormula")?.Value ?? "",
                damageFormula    = el.Element("damageFormula")?.Value ?? "",
                triggerCondition = el.Element("triggerCondition")?.Value ?? "",
                action           = el.Element("action")?.Value.Trim() ?? "",
                description      = el.Element("description")?.Value ?? "",
            };
            var effectsEl = el.Element("effects");
            if (effectsEl != null)
                foreach (var li in effectsEl.Elements("li"))
                    entry.effects.Add(li.Value.Trim());
            return entry;
        }
    }

    /// <summary>
    /// Cooldown ability embedded in an EnemyDef (the XML list is still called rechargeAbilities).
    /// VoL §6: nobody rolls recharge dice. Using the ability sets CD = cooldown; it ticks down
    /// once per round and is usable at 0.
    /// </summary>
    public class EnemyRechargeAbility : EnemyAbilityEntry
    {
        /// <summary>Flat cooldown in rounds (CD N).</summary>
        public int cooldown = 6;

        /// <summary>
        /// The VoL ladder for 4E recharge values: CD = round(6 ÷ faces), faces = 7 − rechargeOn.
        /// Recharge 4–6 → CD 2 · 5–6 → CD 3 · 6 → CD 6.
        /// </summary>
        public static int CooldownFromRechargeOn(int rechargeOn)
        {
            if (rechargeOn < 2 || rechargeOn > 6)
                throw new System.FormatException($"rechargeOn must be 2–6, got {rechargeOn}");
            return (int)System.Math.Round(6.0 / (7 - rechargeOn), System.MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// Reads &lt;cooldown&gt;N&lt;/cooldown&gt;, or converts a legacy &lt;rechargeOn&gt; by the ladder.
        /// Neither present = CD 6 (the old default of recharge 6).
        /// </summary>
        public new static EnemyRechargeAbility FromXml(XElement el)
        {
            var entry = new EnemyRechargeAbility
            {
                name             = el.Element("name")?.Value ?? "",
                attackFormula    = el.Element("attackFormula")?.Value ?? "",
                damageFormula    = el.Element("damageFormula")?.Value ?? "",
                description      = el.Element("description")?.Value ?? "",
            };
            var cdEl = el.Element("cooldown");
            var roEl = el.Element("rechargeOn");
            if (cdEl != null)
            {
                if (!int.TryParse(cdEl.Value.Trim(), out int cd) || cd < 1)
                    throw new System.FormatException($"Ability '{entry.name}': cooldown must be a positive integer, got '{cdEl.Value}'");
                entry.cooldown = cd;
            }
            else if (roEl != null)
            {
                if (!int.TryParse(roEl.Value.Trim(), out int ro))
                    throw new System.FormatException($"Ability '{entry.name}': rechargeOn must be an integer, got '{roEl.Value}'");
                entry.cooldown = CooldownFromRechargeOn(ro);
            }
            var effectsEl = el.Element("effects");
            if (effectsEl != null)
                foreach (var li in effectsEl.Elements("li"))
                    entry.effects.Add(li.Value.Trim());
            return entry;
        }
    }
}
