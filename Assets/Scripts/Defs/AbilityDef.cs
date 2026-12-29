using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// One PC ability (AbilityDefs/*.xml, one file per tree). The fields mirror what the sim's
    /// CombatAbility takes — CharacterBuilder.FromDef copies them one to one — plus the tree and slot
    /// the ability sits in and its treeLevel. <c>description</c> keeps the design text; it is NOT copied to
    /// CombatAbility.Description (CombatAbility.Reach guesses a reach from that text).
    ///
    /// kind:  AtWill   → the Combatant's AtWills list (usable every turn, whatever its cooldown says)
    ///        Cooldown → CooldownAbilities (ticks once per round, usable at 0)
    ///        Passive  → no list; its passive fields (adBonus, reflexBonus, resistances,
    ///                   vulnerableOnHit) are applied when the PC is built. A passive with none is
    ///                   description only (nothing in the sim implements it).
    ///
    /// keywords: the sheet's Keywords line. "Weapon" makes it a weapon attack ([W]): it states only
    /// &lt;weaponDice&gt;N; the die and the damage type come from the PC's equipped WeaponDef when the
    /// attack resolves (VoL §12, RULED 2026-12-28), so &lt;weaponDie&gt; / &lt;damageType&gt; on it are a load
    /// error. Natural attacks (no Weapon keyword) carry their own die and type.
    ///
    /// Every child element must be a known field: an unknown one is a load error.
    /// </summary>
    public class AbilityDef : BaseDef
    {
        public static readonly string[] Kinds       = { "AtWill", "Cooldown", "Passive" };
        public static readonly string[] Stats       = { "POW", "AGI", "STA", "INT", "CUN", "PER" };
        public static readonly string[] Defenses    = { "AD", "Metal", "Reflex", "Moxie" };
        public static readonly string[] AttackKinds = { "Melee", "Ranged", "Close" };
        /// <summary>The action an ability takes (VoL §5): Standard (default), Move or Simple (once per round).</summary>
        public static readonly string[] Actions     = { "Standard", "Move", "Simple", "Free" };
        /// <summary>How a condition an ability applies ends (pass 8b). "Your" = the user's turns; "Targets" = the affected creature's.</summary>
        public static readonly string[] Ends        = { "SaveEnds", "EndOfYourNextTurn", "StartOfYourNextTurn", "EndOfTargetsNextTurn", "EndOfEncounter" };

        static readonly HashSet<string> Known = new HashSet<string>
        {
            "defName", "label", "description",
            "tree", "treeLevel", "kind", "cooldown", "keywords", "action",
            "attackStat", "attackStat2", "targetDefense", "targetDefense2",
            "weaponDice", "weaponDie", "damageStat", "damageStat2", "damageType", "bonusDice",
            "condition", "forcedMovement", "missDamage", "missDamageStat", "healRallyValue",
            "engages", "opportunityWhenEngagedMoves",
            "grantsRally", "selfHealStat", "shieldingStat", "selfUtility",
            "burst", "blast", "line", "targets", "attackKind", "range", "bonusPerEnemyWithin",
            "ongoingStat", "ongoingType", "regenStat", "regenFlat", "vulnerability", "vulnerabilityType",
            "pushOnHitWhileOnCooldown", "hitsAllies", "allyTarget", "resetsDefiance", "saveBonus", "saveBonusAgainst",
            "weaponDamageType", "weaponMissDamageStat", "weaponCritBonus",
            "conditionEnds", "conditionValueStat", "conditionValueDivisor",
            "selfCondition", "selfConditionValue", "selfConditionEnds", "teleport",
            "areaBurst", "damageCentreOnly", "zone", "zonePull", "zoneCondition",
            "rangeBonus", "vulnerableOnMissToo", "vulnerableEnds",
            "damageFlat", "hitBonusVsTarget", "onHitRepeat", "attacksWith", "attackCount", "bonusIfAllHitDice", "bonusIfAllHitStat", "pdBonus",
            "conditionNeedsCS", "conditionCascade", "rerollOn", "rerollBonusDice",
            "ongoingWeaponType", "selfGainDice", "selfGainStat", "damageEqualsGain", "moveDefenseBonus", "moveDefenseSpaces",
            "buffTurns", "buffRegenStat", "buffAdBonus", "buffSaveBonus", "buffAdjacentStartDamage", "buffAdjacentStartCondition", "selfMove", "chargeBonusDice", "chargeCondition", "alliesAttack", "allyShift", "allyAttackVs",
            "adBonus", "reflexBonus", "resistances", "vulnerableOnHit", "vulnerableOnHitType",
        };

        static readonly HashSet<string> PassiveOnly = new HashSet<string>
            { "adBonus", "reflexBonus", "resistances", "vulnerableOnHit", "vulnerableOnHitType",
              "weaponDamageType", "weaponMissDamageStat", "weaponCritBonus", "saveBonus", "saveBonusAgainst",
              "rangeBonus", "vulnerableOnMissToo", "vulnerableEnds", "pdBonus", "chargeBonusDice", "chargeCondition",
              "moveDefenseBonus", "moveDefenseSpaces" };

        // ── Placement ─────────────────────────────────────────────────────────
        /// <summary>The tree: a race for racial abilities (Lycopex), else the slot tree (TwoHanded).</summary>
        public string tree;
        /// <summary>
        /// The ability's row in its tree sheet (D:\VoL\&lt;Tree&gt;_vNN.xlsx; the Racial GDD's tier table), 1 = first
        /// row (VOL_RULES §12, RULED 2026-12-28). 0 = a base passive the sheet names but gives no row (Void Step).
        /// </summary>
        public int    treeLevel;
        public string kind;
        /// <summary>"AtWill", "CD&lt;N&gt;" or "CD&lt;N&gt;Esc" — CombatAbility.CooldownType.</summary>
        public string cooldown;
        /// <summary>The sheet's Keywords, in order ("Weapon", "2-Handed", "Crushing" ...).</summary>
        public List<string> keywords = new List<string>();
        /// <summary>A [W] attack: dice count here, die and damage type from the equipped weapon.</summary>
        public bool IsWeaponAttack => keywords.Contains("Weapon");
        /// <summary>The sheet's Action line: Standard (default), Move or Simple (pass 8b).</summary>
        public string action = "Standard";

        // ── Attack ────────────────────────────────────────────────────────────
        public string attackStat = "", attackStat2 = "", targetDefense = "", targetDefense2 = "";
        /// <summary>Melee | Ranged | Close, with range; empty = unstated (CombatAbility.Reach guesses).</summary>
        public string attackKind = "";
        public int    range;
        /// <summary>Close Burst N: every enemy within N of the user (0 = none).</summary>
        public int    burst;
        /// <summary>Close Blast N: an N×N square adjacent to the user, on the side it chooses (pass 8a).</summary>
        public int    blast;
        /// <summary>Line N: N squares in a straight line from the user (pass 8a).</summary>
        public int    line;
        /// <summary>"One or two creatures": up to this many targets within reach (default 1).</summary>
        public int    targets = 1;
        /// <summary>+1 damage per enemy within this attribute's value in spaces of the user (Jailbreak: STA).</summary>
        public string bonusPerEnemyWithin = "";
        public bool   selfUtility;

        // ── Damage ────────────────────────────────────────────────────────────
        public int    weaponDice;
        public string weaponDie = "", damageStat = "", damageStat2 = "", damageType = "", bonusDice = "";
        /// <summary>Damage on a miss: missDamage (flat) + the attacker's missDamageStat (Unavoidable Blow: POW).</summary>
        public int    missDamage;
        public string missDamageStat = "";
        public string ongoingStat = "", ongoingType = "";

        // ── Effects ───────────────────────────────────────────────────────────
        public string condition = "", forcedMovement = "";
        public bool   grantsRally;
        /// <summary>Self utility: regain PD equal to the Rally value without spending a Rally (Triage).</summary>
        public bool   healRallyValue;
        /// <summary>Using it (hit or miss) Engages the target with you; you Engage one target at a time (VoL §7).</summary>
        public bool   engages;
        /// <summary>Also an Opportunity Attack when a creature you Engage leaves a square adjacent to you (Prey).</summary>
        public bool   opportunityWhenEngagedMoves;
        public string selfHealStat = "", shieldingStat = "", regenStat = "";
        public int    regenFlat;
        public int    vulnerability;
        public string vulnerabilityType = "";
        /// <summary>While this ability is on cooldown, the user may push any target it hits with an attack N spaces (Expertise: 2).</summary>
        public int    pushOnHitWhileOnCooldown;
        /// <summary>The area takes allies too ("all creatures in burst", Hammer Slam); the user is never in its own area.</summary>
        public bool   hitsAllies;
        /// <summary>
        /// "Self or one creature within &lt;range&gt; spaces": no attack roll; its effects (grantsRally, healRallyValue,
        /// resetsDefiance) go to the user or one ally within range (Get Up and Fight, Battlefield Medicine, Triage).
        /// </summary>
        public bool   allyTarget;
        /// <summary>The target's Defiance cooldown resets to 0 (the sheet's "regains the use of their Second Wind"; Defiance replaced Second Wind, VoL §8).</summary>
        public bool   resetsDefiance;

        /// <summary>How &lt;condition&gt; ends (Ends; default SaveEnds) and its magnitude: ceil(the user's conditionValueStat ÷ conditionValueDivisor).</summary>
        public string conditionEnds = "SaveEnds", conditionValueStat = "";
        public int    conditionValueDivisor = 1;
        /// <summary>A condition the user gains when it uses the ability (Fold Space: "AD Bonus" 2 until the end of your next turn).</summary>
        public string selfCondition = "", selfConditionEnds = "EndOfYourNextTurn";
        public int    selfConditionValue;
        /// <summary>The user teleports up to N spaces (no Opportunity Attacks, VoL §5).</summary>
        public int    teleport;
        /// <summary>Area Burst N: a burst of radius N centred on a square within &lt;range&gt; (Black Hole). The AI centres it on an enemy.</summary>
        public int    areaBurst;
        /// <summary>Only the creature in the centre square takes the damage; the conditions and forced movement (toward the centre) take every creature in the burst.</summary>
        public bool   damageCentreOnly;
        /// <summary>
        /// The area stays as a zone while the user sustains it (Concentration, Combat GDD §8.8: a Move Action each turn, one at a
        /// time; the cooldown starts when it ends). At the start of each enemy's turn in it: pulled zonePull toward the centre
        /// and gains zoneCondition until the end of that turn.
        /// </summary>
        public bool   zone;
        public int    zonePull;
        public string zoneCondition = "";
        /// <summary>Passive: the range of all the user's attacks (melee and ranged; not close areas) increases by N (Wormhole).</summary>
        public int    rangeBonus;
        /// <summary>Passive vulnerableOnHit applies on a miss too ("whenever you attack"); vulnerableEnds is its duration (Ends).</summary>
        /// <summary>Flat damage added to a hit (Punch, Claw: +1).</summary>
        public int    damageFlat;
        /// <summary>On a hit: +N to hit against the same target until the end of your next turn (Punch: 2). Refreshes, never stacks.</summary>
        public int    hitBonusVsTarget;
        /// <summary>On a hit: make this attack once more against the same target as a free action (Claw). The repeat does not repeat.</summary>
        public bool   onHitRepeat;
        /// <summary>
        /// The ability is attackCount attacks with another AbilityDef (attacksWith) against one target, as free actions (Crush:
        /// 2 Claws); if all hit, the target takes bonusIfAllHitDice + bonusIfAllHitStat more (that attack's type). It rolls nothing itself.
        /// </summary>
        public string attacksWith = "", bonusIfAllHitDice = "", bonusIfAllHitStat = "";
        public int    attackCount;
        /// <summary>&lt;condition&gt; lands only if the user has Combat Superiority against the target (Snap).</summary>
        public bool   conditionNeedsCS;
        /// <summary>The ongoing damage takes the equipped weapon's type (Physician's Strike, VOL_RULES §12).</summary>
        public bool   ongoingWeaponType;
        /// <summary>
        /// On a hit the user gains PD: a Rally if grantsRally (the Rally value; a Rally spent) plus selfGainDice + selfGainStat;
        /// with damageEqualsGain the target loses that total as the ability's damage type (Entropic Leach, VOL_RULES §12).
        /// </summary>
        public string selfGainDice = "", selfGainStat = "";
        public bool   damageEqualsGain;
        /// <summary>Passive: +moveDefenseBonus AD until the start of your next turn once you have moved moveDefenseSpaces+ spaces this turn (Void Step).</summary>
        public int    moveDefenseBonus, moveDefenseSpaces;
        /// <summary>
        /// On use, for buffTurns of the user's turns: Regeneration buffRegenStat, +buffAdBonus AD, +buffSaveBonus to all saves; with
        /// buffAdjacentStartDamage any enemy that starts its turn adjacent to the user takes the ability's hit damage and gains
        /// buffAdjacentStartCondition until the end of the user's next turn (Avalanche, VOL_RULES §12).
        /// </summary>
        public int    buffTurns, buffAdBonus, buffSaveBonus;
        public string buffRegenStat = "", buffAdjacentStartCondition = "";
        public bool   buffAdjacentStartDamage;
        /// <summary>
        /// A free triggered re-roll (Memory of the Extyn): when the user fails a roll named in rerollOn ("Save", "Attack"), it
        /// re-rolls the d20 with + rerollBonusDice and uses the new result; the ability's cooldown then starts. AI: only when
        /// the bonus die could turn the failure into a success.
        /// </summary>
        public List<string> rerollOn = new List<string>();
        public string rerollBonusDice = "";
        /// <summary>
        /// Save-ends cascade after &lt;condition&gt; (Fragrance: "Dazed, Slowed"): each successful save replaces the condition with the
        /// next stage instead of ending it; a save on the last stage ends it.
        /// </summary>
        public List<string> conditionCascade = new List<string>();
        /// <summary>Self utility: the user moves up to N spaces toward the nearest enemy (Stalk: 3); ordinary movement, so it provokes.</summary>
        public int    selfMove;
        /// <summary>Passive: when the user Charges (GDD §8.7) and hits, + chargeBonusDice damage and chargeCondition (Predator's Charge).</summary>
        public string chargeBonusDice = "", chargeCondition = "";
        /// <summary>
        /// Self utility: up to N allies within &lt;range&gt; may each make an allyShift-space Combat Maneuver and a basic attack
        /// (its first melee at-will) against allyAttackVs (Bloodthirsty Pack: 2, 1, AD). The allies make the attacks.
        /// </summary>
        public int    alliesAttack, allyShift;
        public string allyAttackVs = "";
        /// <summary>Passive: +N max PD (Unyielding: 10); the Rally value follows (max PD ÷ 4).</summary>
        public int    pdBonus;
        public bool   vulnerableOnMissToo;
        public string vulnerableEnds = "SaveEnds";

        // ── Passive ───────────────────────────────────────────────────────────
        public int adBonus, reflexBonus;
        /// <summary>Resist N per damage type, in XML order: &lt;resistances&gt;&lt;Slashing&gt;5&lt;/Slashing&gt;…</summary>
        public List<KeyValuePair<string, int>> resistances = new List<KeyValuePair<string, int>>();
        public int    vulnerableOnHit;
        public string vulnerableOnHitType = "";
        /// <summary>
        /// "With a [type] weapon" passives (Crushing): when an attack that uses the equipped weapon (a Weapon-keyword
        /// ability) and that weapon deals weaponDamageType — a miss still deals the attacker's weaponMissDamageStat,
        /// and its crit chance is weaponCritBonus % higher.
        /// </summary>
        public string weaponDamageType = "", weaponMissDamageStat = "";
        public int    weaponCritBonus;
        /// <summary>Passive: +saveBonus to saving throws against the conditions named in saveBonusAgainst ("Ongoing Poison, Disease").</summary>
        public int    saveBonus;
        public List<string> saveBonusAgainst = new List<string>();

        public bool IsPassive => kind == "Passive";

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            string where = $"AbilityDef '{defName}'";

            foreach (var el in xml.Elements())
                if (!Known.Contains(el.Name.LocalName))
                    throw new System.FormatException($"{where}: unknown field <{el.Name.LocalName}>");

            tree     = Required(xml, "tree", where);
            treeLevel = int.TryParse(Required(xml, "treeLevel", where), out int tl) && tl >= 0 ? tl
                      : throw new System.FormatException($"{where}: <treeLevel> must be a whole number ≥ 0");
            kind     = OneOf(Required(xml, "kind", where), Kinds, "kind", where);
            cooldown = ReadString(xml, "cooldown", "AtWill");
            action   = OneOf(ReadString(xml, "action", "Standard"), Actions, "action", where);
            var kw   = ReadString(xml, "keywords");
            keywords = kw == "" ? new List<string>()
                     : kw.Split(',').Select(k => k.Trim()).Where(k => k != "").ToList();

            attackStat     = Stat(ReadString(xml, "attackStat"),  where);
            attackStat2    = Stat(ReadString(xml, "attackStat2"), where);
            targetDefense  = Def (ReadString(xml, "targetDefense"),  where);
            targetDefense2 = Def (ReadString(xml, "targetDefense2"), where);
            attackKind     = ReadString(xml, "attackKind");
            if (attackKind != "") OneOf(attackKind, AttackKinds, "attackKind", where);
            range          = ReadInt(xml, "range");
            burst          = ReadInt(xml, "burst");
            blast          = ReadInt(xml, "blast");
            line           = ReadInt(xml, "line");
            targets        = ReadInt(xml, "targets", 1);
            bonusPerEnemyWithin = Stat(ReadString(xml, "bonusPerEnemyWithin"), where);
            selfUtility    = ReadStrictBool(xml, "selfUtility", where);

            weaponDice     = ReadInt(xml, "weaponDice");
            weaponDie      = ReadString(xml, "weaponDie");
            damageStat     = Stat(ReadString(xml, "damageStat"),  where);
            damageStat2    = Stat(ReadString(xml, "damageStat2"), where);
            damageType     = ReadString(xml, "damageType");
            bonusDice      = ReadString(xml, "bonusDice");
            missDamage     = ReadInt(xml, "missDamage");
            missDamageStat = Stat(ReadString(xml, "missDamageStat"), where);
            ongoingStat    = Stat(ReadString(xml, "ongoingStat"), where);
            ongoingType    = ReadString(xml, "ongoingType");

            condition      = ReadString(xml, "condition");
            forcedMovement = ReadString(xml, "forcedMovement");
            grantsRally    = ReadStrictBool(xml, "grantsRally", where);
            healRallyValue = ReadStrictBool(xml, "healRallyValue", where);
            engages        = ReadStrictBool(xml, "engages", where);
            opportunityWhenEngagedMoves = ReadStrictBool(xml, "opportunityWhenEngagedMoves", where);
            selfHealStat   = Stat(ReadString(xml, "selfHealStat"),  where);
            shieldingStat  = Stat(ReadString(xml, "shieldingStat"), where);
            regenStat      = Stat(ReadString(xml, "regenStat"),     where);
            regenFlat      = ReadInt(xml, "regenFlat");
            vulnerability  = ReadInt(xml, "vulnerability");
            vulnerabilityType = ReadString(xml, "vulnerabilityType");
            pushOnHitWhileOnCooldown = ReadInt(xml, "pushOnHitWhileOnCooldown");
            hitsAllies     = ReadStrictBool(xml, "hitsAllies", where);
            allyTarget     = ReadStrictBool(xml, "allyTarget", where);
            conditionEnds  = OneOf(ReadString(xml, "conditionEnds", "SaveEnds"), Ends, "conditionEnds", where);
            conditionValueStat    = Stat(ReadString(xml, "conditionValueStat"), where);
            conditionValueDivisor = ReadInt(xml, "conditionValueDivisor", 1);
            selfCondition      = ReadString(xml, "selfCondition");
            selfConditionValue = ReadInt(xml, "selfConditionValue");
            selfConditionEnds  = OneOf(ReadString(xml, "selfConditionEnds", "EndOfYourNextTurn"), Ends, "selfConditionEnds", where);
            teleport       = ReadInt(xml, "teleport");
            areaBurst      = ReadInt(xml, "areaBurst");
            damageCentreOnly = ReadStrictBool(xml, "damageCentreOnly", where);
            zone           = ReadStrictBool(xml, "zone", where);
            zonePull       = ReadInt(xml, "zonePull");
            zoneCondition  = ReadString(xml, "zoneCondition");
            rangeBonus     = ReadInt(xml, "rangeBonus");
            damageFlat     = ReadInt(xml, "damageFlat");
            hitBonusVsTarget = ReadInt(xml, "hitBonusVsTarget");
            onHitRepeat    = ReadStrictBool(xml, "onHitRepeat", where);
            attacksWith    = ReadString(xml, "attacksWith");
            attackCount    = ReadInt(xml, "attackCount");
            bonusIfAllHitDice = ReadString(xml, "bonusIfAllHitDice");
            bonusIfAllHitStat = Stat(ReadString(xml, "bonusIfAllHitStat"), where);
            pdBonus        = ReadInt(xml, "pdBonus");
            conditionNeedsCS = ReadStrictBool(xml, "conditionNeedsCS", where);
            ongoingWeaponType = ReadStrictBool(xml, "ongoingWeaponType", where);
            selfGainDice   = ReadString(xml, "selfGainDice");
            selfGainStat   = Stat(ReadString(xml, "selfGainStat"), where);
            damageEqualsGain = ReadStrictBool(xml, "damageEqualsGain", where);
            moveDefenseBonus  = ReadInt(xml, "moveDefenseBonus");
            moveDefenseSpaces = ReadInt(xml, "moveDefenseSpaces");
            buffTurns      = ReadInt(xml, "buffTurns");
            buffRegenStat  = Stat(ReadString(xml, "buffRegenStat"), where);
            buffAdBonus    = ReadInt(xml, "buffAdBonus");
            buffSaveBonus  = ReadInt(xml, "buffSaveBonus");
            buffAdjacentStartDamage    = ReadStrictBool(xml, "buffAdjacentStartDamage", where);
            buffAdjacentStartCondition = ReadString(xml, "buffAdjacentStartCondition");
            if (ongoingWeaponType && (!IsWeaponAttack || ongoingType != "" || ongoingStat == ""))
                throw new System.FormatException($"{where}: <ongoingWeaponType> is for a Weapon ability with <ongoingStat> and no <ongoingType>");
            if (selfGainDice != "" && !Regex.IsMatch(selfGainDice, @"^\d+d\d+$"))
                throw new System.FormatException($"{where}: selfGainDice '{selfGainDice}' is not NdM");
            if (damageEqualsGain && (damageType == "" || weaponDice > 0 || damageStat != "" || bonusDice != ""))
                throw new System.FormatException($"{where}: <damageEqualsGain> takes a <damageType> and no other damage fields");
            if ((moveDefenseBonus > 0) != (moveDefenseSpaces > 0))
                throw new System.FormatException($"{where}: <moveDefenseBonus> and <moveDefenseSpaces> go together");
            if (buffTurns == 0 && (buffRegenStat != "" || buffAdBonus != 0 || buffSaveBonus != 0 || buffAdjacentStartDamage || buffAdjacentStartCondition != ""))
                throw new System.FormatException($"{where}: the <buff…> fields need <buffTurns>");
            var ro = ReadString(xml, "rerollOn");
            rerollOn = ro == "" ? new List<string>() : ro.Split(',').Select(k => k.Trim()).Where(k => k != "").ToList();
            foreach (var r in rerollOn) OneOf(r, new[] { "Save", "Attack" }, "rerollOn", where);
            rerollBonusDice = ReadString(xml, "rerollBonusDice");
            if (rerollOn.Count > 0 && (kind != "Cooldown" || action != "Free" || attackStat != ""))
                throw new System.FormatException($"{where}: a <rerollOn> ability is kind Cooldown, action Free, with no attack");
            if (rerollBonusDice != "" && !Regex.IsMatch(rerollBonusDice, @"^\d+d\d+$"))
                throw new System.FormatException($"{where}: rerollBonusDice '{rerollBonusDice}' is not NdM");
            var cc = ReadString(xml, "conditionCascade");
            conditionCascade = cc == "" ? new List<string>() : cc.Split(',').Select(k => k.Trim()).Where(k => k != "").ToList();
            if (conditionCascade.Count > 0 && (condition == "" || conditionEnds != "SaveEnds"))
                throw new System.FormatException($"{where}: <conditionCascade> needs a save-ends <condition>");
            selfMove       = ReadInt(xml, "selfMove");
            chargeBonusDice = ReadString(xml, "chargeBonusDice");
            chargeCondition = ReadString(xml, "chargeCondition");
            alliesAttack   = ReadInt(xml, "alliesAttack");
            allyShift      = ReadInt(xml, "allyShift");
            allyAttackVs   = Def(ReadString(xml, "allyAttackVs"), where);
            if (conditionNeedsCS && condition == "") throw new System.FormatException($"{where}: <conditionNeedsCS> needs a <condition>");
            if ((selfMove > 0 || alliesAttack > 0) && !selfUtility) throw new System.FormatException($"{where}: <selfMove> / <alliesAttack> are <selfUtility> effects");
            if (alliesAttack > 0 && range < 1) throw new System.FormatException($"{where}: <alliesAttack> needs a <range> (the allies within it)");
            if (chargeBonusDice != "" && !Regex.IsMatch(chargeBonusDice, @"^\d+d\d+$"))
                throw new System.FormatException($"{where}: chargeBonusDice '{chargeBonusDice}' is not NdM");
            if ((attacksWith != "") != (attackCount > 0))
                throw new System.FormatException($"{where}: <attacksWith> and <attackCount> go together");
            if (attacksWith != "" && (attackStat != "" || weaponDice > 0 || damageStat != "" || bonusDice != ""))
                throw new System.FormatException($"{where}: an <attacksWith> ability rolls nothing itself — no attack or damage fields");
            if (bonusIfAllHitDice != "" && !Regex.IsMatch(bonusIfAllHitDice, @"^\d+d\d+$"))
                throw new System.FormatException($"{where}: bonusIfAllHitDice '{bonusIfAllHitDice}' is not NdM");
            vulnerableOnMissToo = ReadStrictBool(xml, "vulnerableOnMissToo", where);
            vulnerableEnds = OneOf(ReadString(xml, "vulnerableEnds", "SaveEnds"), Ends, "vulnerableEnds", where);
            if (conditionValueDivisor < 1) throw new System.FormatException($"{where}: <conditionValueDivisor> is 1 or more");
            if ((conditionValueStat != "" || conditionEnds != "SaveEnds") && condition == "")
                throw new System.FormatException($"{where}: <conditionEnds> / <conditionValueStat> need a <condition>");
            if (areaBurst > 0 && (burst > 0 || blast > 0 || line > 0 || range < 1))
                throw new System.FormatException($"{where}: <areaBurst> is the only area, and needs a <range>");
            if ((damageCentreOnly || zone) && areaBurst == 0)
                throw new System.FormatException($"{where}: <damageCentreOnly> / <zone> are for an <areaBurst>");
            if ((zonePull > 0 || zoneCondition != "") && !zone)
                throw new System.FormatException($"{where}: <zonePull> / <zoneCondition> need <zone>");
            if (teleport > 0 && !selfUtility)
                throw new System.FormatException($"{where}: <teleport> is a <selfUtility> effect");
            resetsDefiance = ReadStrictBool(xml, "resetsDefiance", where);
            saveBonus      = ReadInt(xml, "saveBonus");
            var sba        = ReadString(xml, "saveBonusAgainst");
            saveBonusAgainst = sba == "" ? new List<string>() : sba.Split(',').Select(k => k.Trim()).Where(k => k != "").ToList();
            if ((saveBonus != 0) != (saveBonusAgainst.Count > 0))
                throw new System.FormatException($"{where}: <saveBonus> and <saveBonusAgainst> go together");
            if (allyTarget && (selfUtility || attackStat != "" || range < 1))
                throw new System.FormatException($"{where}: <allyTarget> has no attack and no <selfUtility>, and needs <range> ≥ 1");
            if (resetsDefiance && !allyTarget && !selfUtility)
                throw new System.FormatException($"{where}: <resetsDefiance> is for an <allyTarget> or <selfUtility> ability");
            weaponDamageType     = ReadString(xml, "weaponDamageType");
            weaponMissDamageStat = Stat(ReadString(xml, "weaponMissDamageStat"), where);
            weaponCritBonus      = ReadInt(xml, "weaponCritBonus");

            adBonus        = ReadInt(xml, "adBonus");
            reflexBonus    = ReadInt(xml, "reflexBonus");
            resistances.Clear();
            var res = xml.Element("resistances");
            if (res != null)
                foreach (var r in res.Elements())
                {
                    DamageTypes.Require(r.Name.LocalName, where + " <resistances>");
                    if (!int.TryParse(r.Value, out int n)) throw new System.FormatException($"{where}: resistance '{r.Name.LocalName}' is not a number");
                    resistances.Add(new KeyValuePair<string, int>(r.Name.LocalName, n));
                }
            vulnerableOnHit     = ReadInt(xml, "vulnerableOnHit");
            vulnerableOnHitType = ReadString(xml, "vulnerableOnHitType");

            // ── Consistency ───────────────────────────────────────────────────
            if (weaponDie != "" && !Regex.IsMatch(weaponDie, @"^d\d+$"))
                throw new System.FormatException($"{where}: weaponDie '{weaponDie}' is not dN");
            if (bonusDice != "" && !Regex.IsMatch(bonusDice, @"^\d+d\d+$"))
                throw new System.FormatException($"{where}: bonusDice '{bonusDice}' is not NdM");
            if (forcedMovement != "" && !Regex.IsMatch(forcedMovement, @"^(Push|Pull|Slide)\d+$"))
                throw new System.FormatException($"{where}: forcedMovement '{forcedMovement}' is not Push/Pull/Slide N");
            foreach (var (field, type) in new[] { ("damageType", damageType), ("ongoingType", ongoingType),
                                                  ("vulnerabilityType", vulnerabilityType), ("vulnerableOnHitType", vulnerableOnHitType) })
                if (type != "") DamageTypes.Require(type, $"{where} <{field}>");
            if ((burst > 0 ? 1 : 0) + (blast > 0 ? 1 : 0) + (line > 0 ? 1 : 0) > 1)
                throw new System.FormatException($"{where}: one area shape only — <burst>, <blast> or <line>");
            if (targets < 1 || (targets > 1 && (burst > 0 || blast > 0 || line > 0)))
                throw new System.FormatException($"{where}: <targets> is 1 or more, and only on an ability without an area");
            if ((blast > 0 || line > 0) && (attackKind != "Close" || range != System.Math.Max(blast, line)))
                throw new System.FormatException($"{where}: a blast or line is attackKind Close with range = its size");
            if (IsWeaponAttack && weaponDie != "")
                throw new System.FormatException($"{where}: a Weapon attack takes its die from the equipped weapon — remove <weaponDie>");
            if (IsWeaponAttack && damageType != "")
                throw new System.FormatException($"{where}: a Weapon attack takes its damage type from the equipped weapon — remove <damageType>");
            if (!IsWeaponAttack && weaponDice > 0 && weaponDie == "")
                throw new System.FormatException($"{where}: <weaponDice> without <weaponDie> on a natural attack (add the Weapon keyword for [W])");
            if (cooldown != "AtWill")
                try { CooldownLengthCheck(cooldown); }
                catch (System.ArgumentException) { throw new System.FormatException($"{where}: unknown cooldown '{cooldown}' (AtWill, CD<N>, CD<N>Esc)"); }
            if (weaponDamageType != "") DamageTypes.Require(weaponDamageType, $"{where} <weaponDamageType>");
            if ((weaponMissDamageStat != "" || weaponCritBonus != 0) && weaponDamageType == "")
                throw new System.FormatException($"{where}: <weaponMissDamageStat> / <weaponCritBonus> need <weaponDamageType> (the weapon they apply with)");
            if (hitsAllies && burst == 0 && blast == 0 && line == 0)
                throw new System.FormatException($"{where}: <hitsAllies> is for an area (<burst>, <blast> or <line>)");
            if (pushOnHitWhileOnCooldown > 0 && kind != "Cooldown")
                throw new System.FormatException($"{where}: <pushOnHitWhileOnCooldown> needs kind Cooldown");
            if (kind == "Cooldown" && cooldown == "AtWill")
                throw new System.FormatException($"{where}: kind Cooldown needs a <cooldown>");
            if (IsPassive)
            {
                var active = xml.Elements().Select(e => e.Name.LocalName)
                    .Where(n => !PassiveOnly.Contains(n) && n != "defName" && n != "label" && n != "description" &&
                                n != "tree" && n != "treeLevel" && n != "kind" && n != "keywords").ToList();
                if (active.Count > 0) throw new System.FormatException($"{where}: a Passive cannot have <{active[0]}>");
            }
            else
            {
                var passive = xml.Elements().Select(e => e.Name.LocalName).FirstOrDefault(PassiveOnly.Contains);
                if (passive != null) throw new System.FormatException($"{where}: <{passive}> is for kind Passive only");
            }
        }

        /// <summary>Same grammar as CombatAbility.CooldownLength (which lives in BlueCrystal.Combat).</summary>
        static void CooldownLengthCheck(string cd)
        {
            if (!Regex.IsMatch(cd, @"^CD[1-9]\d*(Esc)?$")) throw new System.ArgumentException(cd);
        }

        static string Required(XElement xml, string name, string where)
        {
            var v = xml.Element(name)?.Value;
            if (string.IsNullOrEmpty(v)) throw new System.FormatException($"{where}: <{name}> is required");
            return v;
        }

        static string OneOf(string value, string[] valid, string what, string where)
        {
            if (System.Array.IndexOf(valid, value) < 0)
                throw new System.FormatException($"{where}: unknown {what} '{value}'. Valid: {string.Join(", ", valid)}");
            return value;
        }

        static string Stat(string s, string where) => s == "" ? s : OneOf(s, Stats, "attribute", where);
        static string Def (string s, string where) => s == "" ? s : OneOf(s, Defenses, "defense", where);

        static bool ReadStrictBool(XElement xml, string name, string where)
        {
            var v = xml.Element(name)?.Value;
            if (v == null) return false;
            if (bool.TryParse(v, out bool b)) return b;
            throw new System.FormatException($"{where}: <{name}> must be true or false, not '{v}'");
        }
    }
}
