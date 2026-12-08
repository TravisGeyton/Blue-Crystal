using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// ICombatLog that writes the same structured lines CombatUI writes to its log file,
    /// and nothing else: no UI, no GameObjects. Card, grid and status calls are no-ops.
    ///
    /// Differences from CombatUI's file, by design:
    ///   - one file for the whole run (CombatUI opens a new file at round 1 and closes it
    ///     at the result, so it drops the encounter header and initiative lines);
    ///   - those pre-round lines are therefore kept here.
    /// </summary>
    public sealed class FileCombatLog : ICombatLog, IDisposable
    {
        private StreamWriter _writer;
        private int    _currentRound = 0;
        private string _currentActor = "—";

        public string Path { get; }

        public FileCombatLog(string path)
        {
            Path = path;
            var dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            _writer = new StreamWriter(path, false, Encoding.UTF8);   // with BOM, like CombatUI's log
            _writer.WriteLine("THE BLUE CRYSTAL — Combat Log (headless)");
            _writer.WriteLine($"Session: {DateTime.Now:yyyy-MM-dd_HH-mm-ss}");
            _writer.WriteLine(new string('=', 60));
        }

        private void Write(string text) => _writer?.WriteLine(text);

        public void Dispose()
        {
            _writer?.Flush();
            _writer?.Dispose();
            _writer = null;
        }

        // ── Status / round state ──────────────────────────────────────────────
        public void SetStatus(string text, Color? colour = null) { }
        public void SetCurrentActorName(string name) => _currentActor = name;

        public void SetRound(int r)
        {
            _currentRound = r;
            Write("\n" + CombatLogFormat.RoundRule);
            Write($"ROUND {r}");
            Write(CombatLogFormat.RoundRule);
        }

        // ── Cards / grid: nothing to draw ─────────────────────────────────────
        public void RegisterCombatant(Combatant c) { }
        public void UpdateCombatant(Combatant c) { }
        public void MarkDead(Combatant c) { }
        public void InitialiseGrid(CombatGrid grid, List<Combatant> all) { }

        // ── Log lines ─────────────────────────────────────────────────────────
        public void AddLogLine(string text, Color? colour = null)
            => Write(CombatLogFormat.FileLine(_currentRound, _currentActor, text));

        public void LogRound(int r)     => AddLogLine(CombatLogFormat.Round(r));
        public void LogStatus(string t) => AddLogLine(t);
        public void LogRecharge(string n, string a, int r) => AddLogLine(CombatLogFormat.Recharge(n, a, r));
        public void LogRally(string n, int h)  => AddLogLine(CombatLogFormat.Rally(n, h));
        public void LogDowned(string n)        => AddLogLine(CombatLogFormat.Downed(n));
        public void LogDeath(string n, bool m) => AddLogLine(CombatLogFormat.Death(n, m));
        public void LogCondition(string n, string c) => AddLogLine(CombatLogFormat.Condition(n, c));
        public void LogResist(string n, int r, string dt, int b, int a) => AddLogLine(CombatLogFormat.Resist(n, r, dt, b, a));

        public void LogHit(string atk, string tgt, string ab, int d20, int stat, int bonus, int total, int def, string defName, bool crit)
            => AddLogLine(CombatLogFormat.Hit(atk, tgt, ab, d20, stat, bonus, total, def, defName, crit));

        public void LogMiss(string atk, string tgt, string ab, int d20, int stat, int bonus, int total, int def, string defName)
            => AddLogLine(CombatLogFormat.Miss(atk, tgt, ab, d20, stat, bonus, total, def, defName));

        public void LogDamage(string tgt, int dmg, string dt, string extra)
            => AddLogLine(CombatLogFormat.Damage(tgt, dmg, dt, extra));

        public void LogDeathSave(string n, int r, bool ok)
            => AddLogLine(CombatLogFormat.DeathSave(n, r, ok));

        public void LogResult(bool won)
        {
            AddLogLine("");
            AddLogLine(CombatLogFormat.ResultBanner(won));
            Write("");
            Write(CombatLogFormat.ResultFileLine(won));
            _writer?.Flush();
        }
    }
}
