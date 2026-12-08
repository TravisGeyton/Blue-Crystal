using System.Collections.Generic;
using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// Everything the combat simulation reports while it runs.
    /// CombatUI implements it for the on-screen simulator; FileCombatLog implements it
    /// for headless runs (text file only, no GameObjects).
    /// </summary>
    public interface ICombatLog
    {
        // ── Status / round state ──────────────────────────────────────────────
        void SetStatus(string text, Color? colour = null);
        void SetRound(int round);
        void SetCurrentActorName(string name);

        // ── Combatant cards / grid (no-ops when there is no UI) ───────────────
        void RegisterCombatant(Combatant c);
        void UpdateCombatant(Combatant c);
        void MarkDead(Combatant c);
        void InitialiseGrid(CombatGrid grid, List<Combatant> all);

        // ── Log lines ─────────────────────────────────────────────────────────
        void AddLogLine(string text, Color? colour = null);
        void LogRound(int round);
        void LogStatus(string text);
        void LogRecharge(string name, string ability, int roll);
        void LogRally(string name, int healed);
        void LogDowned(string name);
        void LogDeath(string name, bool minion);
        void LogCondition(string name, string condition);
        void LogResist(string name, int resist, string damageType, int before, int after);
        void LogHit(string attacker, string target, string ability, int d20, int stat, int bonus,
                    int total, int def, string defName, bool crit);
        void LogMiss(string attacker, string target, string ability, int d20, int stat, int bonus,
                     int total, int def, string defName);
        void LogDamage(string target, int damage, string damageType, string extra);
        void LogDeathSave(string name, int roll, bool ok);
        void LogResult(bool won);
    }

    /// <summary>
    /// The text of every combat log line, shared by CombatUI and FileCombatLog so the
    /// two can't drift apart.
    /// </summary>
    public static class CombatLogFormat
    {
        /// <summary>Prefix written to the log file for every log line.</summary>
        public static string FileLine(int round, string actor, string text)
            => $"[R{round} {actor,-22}] {text.TrimStart()}";

        /// <summary>Rule line in the file's round header. (Pads '=' to width 60; it is not 60 '=' characters.)</summary>
        public static string RoundRule => $"{'=',60}";

        public static string Round(int r) => $"== ROUND {r} " + new string('=', 40);
        public static string Recharge(string n, string a, int r) => $"  [RECHARGE] {n}: {a} recharged (rolled {r})";
        public static string Rally(string n, int h) => $"    + {n} Rallies for +{h} PD";
        public static string Downed(string n) => $"    ! {n} is DOWNED!";
        public static string Death(string n, bool m) => $"    X {n} is dead{(m ? " (Minion)" : "")}";
        public static string Condition(string n, string c) => $"    > {n} gains condition: {c}";
        public static string Resist(string n, int r, string dt, int b, int a) => $"    ~ {n} Resist {r} {dt}: {b} -> {a}";

        public static string Hit(string atk, string tgt, string ab, int d20, int stat, int bonus, int total, int def, string defName, bool crit)
            => $"  {atk} > {ab} vs {tgt}:  d20({d20}) + {stat} + {bonus} = {total}  vs  {defName}({def})  >>  HIT{(crit ? " CRIT!" : "")}";

        public static string Miss(string atk, string tgt, string ab, int d20, int stat, int bonus, int total, int def, string defName)
            => $"  {atk} > {ab} vs {tgt}:  d20({d20}) + {stat} + {bonus} = {total}  vs  {defName}({def})  >>  miss";

        public static string Damage(string tgt, int dmg, string dt, string extra) => $"    - {tgt} takes {dmg} {dt} dmg  {extra}";

        public static string DeathSave(string n, int r, bool ok)
            => $"  ~ {n} Death Save: {r}  ->  {(ok ? "Stabilised" : "FAIL - loses 1 LP")}";

        public static string ResultBanner(bool won) => won ? "  ** PARTY VICTORIOUS **" : "  XX PARTY DEFEATED";
        public static string ResultFileLine(bool won) => won ? "RESULT: PARTY VICTORIOUS" : "RESULT: PARTY DEFEATED";
    }
}
