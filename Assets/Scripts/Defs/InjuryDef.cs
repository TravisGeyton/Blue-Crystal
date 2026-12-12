using System.Xml.Linq;

namespace BlueCrystal.Defs
{
    /// <summary>
    /// One row of the Injury Table (docs/VOL_INJURY_TABLE.md, RULED 2026-12-12): rolled d89, equal
    /// weights, once per Life Point a player character loses. The effect fields are what the sim acts
    /// on; <c>description</c> is the rule text as ruled. A row the sim can't (fully) represent keeps
    /// its text and says so: <c>simImplemented</c> false, and/or <c>notInSim</c> names the missing part.
    /// Modifiers are signed: −2 is a penalty.
    /// </summary>
    public class InjuryDef : BaseDef
    {
        public static readonly string[] Tiers =
        {
            "Permanent", "Severe", "Major", "Trauma", "RestDays", "Injury", "Minor", "NextEncounter",
            "UntilConscious", "Flavour", "Special", "Boon",
            "BetweenEncounters",   // the table's "Mental trauma — until Between Encounters" (rows 50–58)
        };
        public static readonly string[] SaveTriggers = { "", "TurnStart", "AfterStandard", "AfterAttack", "ImmediateAction" };
        public static readonly string[] SaveTypes    = { "", "Metal", "Moxie", "Reflex" };
        public static readonly string[] OnFails      =
            { "", "OneAction", "Prone", "LosePD", "LoseImmediate", "SpeedZero", "FearedOfEnemies", "FleeEnemies", "AttackNearest" };
        public static readonly string[] Conditions   = { "", "Poisoned", "Fatigued", "Deafened" };
        public static readonly string[] DeathSaveScopes = { "", "ThisDowned", "Next" };
        public static readonly string[] Specials     =
        {
            "", "KillingBlow", "EasyPrey", "FinishIt", "InternalBleeding", "Phobia", "Catatonic", "WipeOnTurn",
            "LeftForDead", "BoonVsDowner", "BoonDownerPenalty", "BoonNextAttackAgainst", "BoonNextAttack",
            "BoonNextSave", "ExaggeratedWound", "UnexpectedKO", "UnexpectedKOPlus", "AdrenalineRush",
        };

        /// <summary>Position on the d89 (1–89).</summary>
        public int    row;
        /// <summary>Position on Travis's original d100 sheet (for cross-reference only).</summary>
        public string sheetRow;
        public string tier;
        /// <summary>The table section ("Severe injury", "Boons" ...).</summary>
        public string group;
        /// <summary>One line for the combat log; {pc} is replaced by the character's name.</summary>
        public string logText;
        public bool   simImplemented;
        /// <summary>The part of the row the sim does not represent (skill checks, town, items ...).</summary>
        public string notInSim;

        // ── Effects the sim acts on ───────────────────────────────────────────
        public int    attackMod, rangedAttackMod, weaponAttackMod, powAttackMod, agiAttackMod;
        public bool   speedHalved, cannotMove;
        public int    speedMod;
        /// <summary>Moving more than this many spaces in a turn = a save or Prone (0 = no such effect).</summary>
        public int    proneOnMoveOver;
        /// <summary>A condition the injury imposes for as long as it lasts.</summary>
        public string condition;
        public int    deathSaveMod;
        /// <summary>"" = for as long as the injury lasts; ThisDowned = until conscious; Next = the next death save only.</summary>
        public string deathSaveScope;
        /// <summary>"Suffer one failed death save now": each costs a Life Point and another roll (recursion, RULED).</summary>
        public int    failedDeathSaves;
        public string saveTrigger, saveType, onFail;
        public bool   endsOnSave, nextTurnOnly, endsOnRally;
        public int    moxieSaveMod, proneSaveMod;
        /// <summary>"1d6 Slashing": damage at the start of each of your turns while conscious.</summary>
        public string ongoing;
        public string special;

        public override void LoadFromXml(XElement xml)
        {
            base.LoadFromXml(xml);
            row             = ReadInt   (xml, "row");
            sheetRow        = ReadString(xml, "sheetRow").Trim();
            tier            = ReadString(xml, "tier").Trim();
            group           = ReadString(xml, "group").Trim();
            logText         = ReadString(xml, "logText").Trim();
            notInSim        = ReadString(xml, "notInSim").Trim();
            attackMod       = ReadInt   (xml, "attackMod");
            rangedAttackMod = ReadInt   (xml, "rangedAttackMod");
            weaponAttackMod = ReadInt   (xml, "weaponAttackMod");
            powAttackMod    = ReadInt   (xml, "powAttackMod");
            agiAttackMod    = ReadInt   (xml, "agiAttackMod");
            speedHalved     = ReadBool  (xml, "speedHalved");
            cannotMove      = ReadBool  (xml, "cannotMove");
            speedMod        = ReadInt   (xml, "speedMod");
            proneOnMoveOver = ReadInt   (xml, "proneOnMoveOver");
            condition       = ReadString(xml, "condition").Trim();
            deathSaveMod    = ReadInt   (xml, "deathSaveMod");
            deathSaveScope  = ReadString(xml, "deathSaveScope").Trim();
            failedDeathSaves= ReadInt   (xml, "failedDeathSaves");
            saveTrigger     = ReadString(xml, "saveTrigger").Trim();
            saveType        = ReadString(xml, "saveType").Trim();
            onFail          = ReadString(xml, "onFail").Trim();
            endsOnSave      = ReadBool  (xml, "endsOnSave");
            nextTurnOnly    = ReadBool  (xml, "nextTurnOnly");
            endsOnRally     = ReadBool  (xml, "endsOnRally") || tier == "Minor";   // Minor: 10 rounds or a Rally
            moxieSaveMod    = ReadInt   (xml, "moxieSaveMod");
            proneSaveMod    = ReadInt   (xml, "proneSaveMod");
            ongoing         = ReadString(xml, "ongoing").Trim();
            special         = ReadString(xml, "special").Trim();

            var sim = xml.Element("simImplemented")?.Value.Trim();
            if (sim != "true" && sim != "false")
                throw new System.FormatException($"InjuryDef '{defName}': <simImplemented> must be true or false");
            simImplemented = sim == "true";
            Validate();
        }

        void Validate()
        {
            string where = $"InjuryDef '{defName}'";
            void OneOf(string what, string value, string[] valid)
            {
                if (System.Array.IndexOf(valid, value) < 0)
                    throw new System.FormatException($"{where}: unknown {what} '{value}'. Valid: {string.Join(", ", valid)}");
            }
            if (row < 1 || row > 89) throw new System.FormatException($"{where}: <row> must be 1–89 (d89)");
            if (string.IsNullOrEmpty(logText)) throw new System.FormatException($"{where} has no <logText>");
            OneOf("tier", tier, Tiers);
            OneOf("saveTrigger", saveTrigger, SaveTriggers);
            OneOf("saveType", saveType, SaveTypes);
            OneOf("onFail", onFail, OnFails);
            OneOf("condition", condition, Conditions);
            OneOf("deathSaveScope", deathSaveScope, DeathSaveScopes);
            OneOf("special", special, Specials);
            if ((saveTrigger != "") != (onFail != "") || (saveTrigger != "" && saveType == ""))
                throw new System.FormatException($"{where}: <saveTrigger>, <saveType> and <onFail> go together");
            if (proneOnMoveOver > 0 && saveType == "")
                throw new System.FormatException($"{where}: <proneOnMoveOver> needs a <saveType>");
            if (ongoing != "")
            {
                var parts = ongoing.Split(' ');
                if (parts.Length != 2 || !Dice.TryParse(parts[0], out _, out _))
                    throw new System.FormatException($"{where}: <ongoing> must be 'NdM Type', got '{ongoing}'");
                DamageTypes.Require(parts[1], $"{where} ongoing");
            }
            if (!simImplemented && string.IsNullOrEmpty(notInSim))
                throw new System.FormatException($"{where}: simImplemented=false needs a <notInSim> saying why");
        }
    }
}
