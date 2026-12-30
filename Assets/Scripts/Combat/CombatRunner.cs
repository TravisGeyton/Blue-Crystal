using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BlueCrystal.Database;
using BlueCrystal.Defs;
using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// The combat simulation, as a plain class. Reports through an ICombatLog.
    ///
    ///   animate = true  : Run() is a Unity coroutine; delays are WaitForSeconds and nested
    ///                     steps go through host.StartCoroutine, exactly as CombatSimulator did.
    ///   animate = false : RunSync() executes the whole run in one call; every delay is skipped.
    ///
    /// Both paths execute the same statements in the same order, so the same seed gives the
    /// same dice. Per-encounter stats are collected in Results for the headless summary.
    /// </summary>
    public class CombatRunner
    {
        // Settings (CombatSimulator copies its inspector fields in here every frame)
        public float ActionDelay     = 0.5f;
        public float RoundDelay      = 1.0f;
        public int   GridWidth       = 16;
        public int   GridHeight      = 10;
        public int   SimulationCount = 1;
        /// <summary>Call DefLoader.LoadAll() at the start of the run. Headless loads defs itself and turns this off.</summary>
        public bool  LoadDefs        = true;
        /// <summary>
        /// Off (default): a carry-over run — PD, Rallies, cooldowns, injuries and Heroic Opportunities carry between encounters,
        /// and the run ends when the party is dead. On: the party is rebuilt from its PcDefs before every encounter (full PD,
        /// Rallies and Life Points, cooldowns clear, no injuries, Heroic Opportunities restored, the dead back) — a fresh
        /// fight each time. Sim tool, not a rule.
        /// </summary>
        public bool  ResetBetweenEncounters = false;
        /// <summary>
        /// The battlemap (terrain pass 1). MapName set: that map file (a path, or Core/Maps/&lt;name&gt;) every encounter.
        /// Else BiomeSpec set ("Forest", "Forest+Marsh", "Forest+Marsh:20"): a generated 24x16 map per encounter, map seed =
        /// MapSeedBase × 1000 + encounter. Neither: the old open GridWidth × GridHeight field with the fixed placement.
        /// </summary>
        public string MapName   = "";
        public string BiomeSpec = "";
        public int    MapSeedBase;
        /// <summary>When set, each generated map is written here as map_encNN.xml (replay it with MapName).</summary>
        public string MapOutDir;
        BattleMap _fixedMap;
        /// <summary>A human plays the PCs (player control pass 1): their turns wait for HumanPlayer commands. Null = the AI
        /// plays both sides (headless, and the on-screen "watch" mode).</summary>
        public HumanPlayer Human;
        /// <summary>A human's choices for the next ResolveAttack (read and cleared at its start).</summary>
        List<GridPosition> _playerArea;
        bool _playerCentre;

        public List<EncounterResult> Results { get; } = new List<EncounterResult>();
        public List<Combatant>       Party   { get; private set; } = new List<Combatant>();
        /// <summary>Every Injury Table roll this run, in order (VoL §8).</summary>
        public List<InjuryRecord>    Injuries { get; } = new List<InjuryRecord>();
        /// <summary>Every PC death this run, with its cause.</summary>
        public List<PcDeathRecord>   PcDeaths { get; } = new List<PcDeathRecord>();

        private readonly ICombatLog    _log;
        private readonly bool          _animate;
        private readonly MonoBehaviour _host;
        private CombatGrid      _grid;
        private EncounterResult _cur;
        /// <summary>Whose turn it is (null between turns).</summary>
        private Combatant       _actor;
        /// <summary>Everyone in the current encounter.</summary>
        private List<Combatant> _all = new List<Combatant>();
        /// <summary>The current round (Immediate Actions: one per creature per round).</summary>
        private int             _round;
        /// <summary>Initiative scores this encounter; Alert Pheromone raises them and turn order re-sorts at the next round.</summary>
        private readonly Dictionary<Combatant, int> _initScore = new Dictionary<Combatant, int>();
        private bool            _initDirty;
        /// <summary>Creatures that have made their one Opportunity Attack during the current turn.</summary>
        private readonly HashSet<Combatant> _oaUsedThisTurn = new HashSet<Combatant>();
        /// <summary>Set by Engage for the attack that ends a Charge (GDD §8.7): +2 to hit, Predator's Charge on a hit.</summary>
        private bool _charging;
        /// <summary>Whether the last ResolveAttack hit (read by an attacksWith ability: Crush).</summary>
        private bool _lastHit;
        /// <summary>Set while an onHitRepeat repeat (or an attacksWith sub-attack) resolves: it does not repeat again.</summary>
        private bool _noRepeat;
        /// <summary>Buffs started during the current actor's turn: that turn doesn't count toward their length.</summary>
        private readonly HashSet<CombatAbility> _buffStartedThisTurn = new HashSet<CombatAbility>();
        /// <summary>Sustained zones in play (AbilityDef zone; Black Hole).</summary>
        private readonly List<Zone> _zones = new List<Zone>();
        /// <summary>The acting creature's budget this turn (null on a Downed turn).</summary>
        private TurnBudget      _turn;
        /// <summary>Spaces the acting PC has moved this turn, and whether its Lose-a-leg/Broken-leg save was rolled.</summary>
        private int             _movedThisTurn;
        private bool            _proneMoveChecked;

        public CombatRunner(ICombatLog log, bool animate, MonoBehaviour host = null)
        {
            _log     = log ?? throw new System.ArgumentNullException(nameof(log));
            _animate = animate;
            _host    = host;
            if (animate && host == null)
                throw new System.ArgumentException("An animated CombatRunner needs a MonoBehaviour host to run coroutines.", nameof(host));
        }

        // ── Entry points ──────────────────────────────────────────────────────

        /// <summary>Coroutine for the animated path: host.StartCoroutine(runner.Run()).</summary>
        public IEnumerator Run() => RunSimulation();

        /// <summary>Run every encounter to completion in this call. Requires animate = false.</summary>
        public void RunSync()
        {
            if (_animate) throw new System.InvalidOperationException("RunSync needs animate = false.");
            Drain(RunSimulation());
        }

        // ── Timing helpers ────────────────────────────────────────────────────

        /// <summary>A delay when animating; nothing when not.</summary>
        object Wait(float seconds) => _animate ? new WaitForSeconds(seconds) : null;

        /// <summary>Run a nested step: a coroutine on the host when animating, to completion right now when not.</summary>
        object Run(IEnumerator routine)
        {
            if (_animate) return _host.StartCoroutine(routine);
            Drain(routine);
            return null;
        }

        static void Drain(IEnumerator routine)
        {
            while (routine.MoveNext())
                if (routine.Current is IEnumerator nested) Drain(nested);
        }

        /// <summary>The on-screen grid, or null when there is none (headless, or not built yet).</summary>
        GridVisual Visual
        {
            get
            {
                if (!_animate) return null;
                var gv = GridVisual.Instance;
                return gv != null ? gv : null;   // Unity null check: also treats a destroyed visual as absent
            }
        }

        // ── Simulation ────────────────────────────────────────────────────────

        IEnumerator RunSimulation()
        {
            _log.SetStatus("Loading data...");
            yield return null;
            if (LoadDefs) DefLoader.LoadAll();

            // Build party once — HP carries over between encounters
            var party = BuildParty();
            Party = party;

            // Register party cards once
            foreach (var c in party) _log.RegisterCombatant(c);

            for (int encounter = 1; encounter <= SimulationCount; encounter++)
            {
                // Fresh-fight mode: a new party from the PcDefs every encounter after the first
                if (ResetBetweenEncounters && encounter > 1)
                {
                    party = BuildParty(selfChecks: false);
                    Party = party;
                    foreach (var c in party) _log.RegisterCombatant(c);
                    _log.AddLogLine("  -- Reset between encounters: the party is rebuilt fresh --", Color.gray);
                }

                // Check if party is still alive from last encounter
                if (!party.Any(c => c.IsAlive))
                {
                    _log.AddLogLine($"== ALL PARTY MEMBERS DEAD — simulation ended at encounter {encounter-1} ==", Color.red);
                    yield break;
                }

                _log.AddLogLine("\n" + new string('#', 60), Color.yellow);
                _log.AddLogLine($"  ENCOUNTER {encounter} of {SimulationCount}", Color.yellow);
                _log.AddLogLine(new string('#', 60), Color.yellow);

                // Log party status coming in
                foreach (var c in party.Where(p => p.IsAlive))
                    _log.AddLogLine($"  {c.Name,-26} PD:{c.CurrentPD}/{c.MaxPD}  Rallies:{c.Rallies}", Color.gray);

                _log.SetStatus($"Encounter {encounter}/{SimulationCount} — Building...");
                yield return null;

                // Fresh map, grid and enemies each encounter
                var map = MapFor(encounter);
                _grid = new CombatGrid(map) { DoorOpener = OpenDoor };
                var enemies = BuildEncounter();
                var all = new List<Combatant>();
                all.AddRange(party.Where(c => c.IsAlive));
                all.AddRange(enemies);

                _cur = new EncounterResult { Index = encounter, Map = map };
                Results.Add(_cur);

                // Register new enemies — unregister dead party members
                foreach (var e in enemies) _log.RegisterCombatant(e);

                // Place on grid
                PlaceCombatants(party.Where(c => c.IsAlive).ToList(), enemies);
                LogMap(map, party.Where(c => c.IsAlive).ToList(), enemies);

                // Re-init grid visual
                yield return null;
                _log.InitialiseGrid(_grid, all);

                yield return Wait(0.5f);
                yield return Run(RunCombat(party.Where(c=>c.IsAlive).ToList(),
                                           enemies, all));

                _cur.Combatants = all.Select(CombatantResult.From).ToList();
                foreach (var z in _zones.ToList()) EndZone(z, "the encounter ends");

                // Between encounters the party keeps current PD, Rallies and cooldowns
                // (attrition is the point; a CD 10 outlasts an encounter — VoL §6).
                foreach (var c in party.Where(p => p.IsAlive))
                {
                    c.Conditions.Clear();   // every condition ends with the encounter
                    c.Buffs.Clear();        // and every timed buff (Avalanche)
                    InjuryEndOfEncounter(c);   // Minor and Between-Encounters rows end; boons after the next encounter
                }

                if (encounter < SimulationCount)
                {
                    _log.AddLogLine($"  -- Party rests briefly between encounters --", Color.gray);
                    if (Human != null && party.Any(p => p.IsAlive) && !ResetBetweenEncounters) yield return Run(HumanRest(party));
                    yield return Wait(RoundDelay * 2);
                }
            }

            _log.AddLogLine($"\n== SIMULATION COMPLETE ({SimulationCount} encounters) ==", Color.yellow);
            // Final party status
            foreach (var c in party)
                _log.AddLogLine($"  {c.Name,-26} {(c.IsAlive ? $"PD:{c.CurrentPD}/{c.MaxPD}  Rallies:{c.Rallies}" : "DEAD")}",
                    c.IsAlive ? Color.green : Color.red);
        }

        // ── Grid Placement ────────────────────────────────────────────────────

        /// <summary>This encounter's battlemap: the named file, a generated one, or the open field (see MapName).</summary>
        BattleMap MapFor(int encounter)
        {
            if (!string.IsNullOrEmpty(MapName))
                return (_fixedMap ??= BattleMap.Load(BattleMap.Resolve(MapName))).Clone();   // a copy: doors opened here stay shut next time
            if (!string.IsNullOrEmpty(BiomeSpec))
            {
                var m = MapGenerator.Generate(unchecked(MapSeedBase * 1000 + encounter), BiomeSpec);
                if (!string.IsNullOrEmpty(MapOutDir)) m.Save(System.IO.Path.Combine(MapOutDir, $"map_enc{encounter:00}.xml"));
                return m;
            }
            return BattleMap.OpenField(GridWidth, GridHeight);
        }

        /// <summary>The map as ASCII at the start of the encounter: terrain codes, PCs as 1–4, enemies as A, B, C … (legend below).</summary>
        void LogMap(BattleMap map, List<Combatant> party, List<Combatant> enemies)
        {
            var marks = new Dictionary<GridPosition, char>();
            var legend = new List<string>();
            for (int i = 0; i < party.Count; i++)
                if (_grid.TryGetPosition(party[i], out var p)) { marks[p] = (char)('1' + i); legend.Add($"{(char)('1' + i)} {party[i].Name}"); }
            for (int i = 0; i < enemies.Count; i++)
                if (_grid.TryGetPosition(enemies[i], out var p)) { char ch = (char)('A' + i % 26); marks[p] = ch; legend.Add($"{ch} {enemies[i].Name}"); }
            _log.AddLogLine($"  MAP: {map.Describe()}", Color.gray);
            // The log trims leading spaces: every line starts with a non-space so the columns line up
            _log.AddLogLine("y\\x " + string.Concat(Enumerable.Range(0, map.Width).Select(x => (x % 10).ToString())), Color.gray);
            var rows = map.Rows((x, y) => marks.TryGetValue(new GridPosition(x, y), out var ch) ? ch : (char?)null);
            for (int y = 0; y < rows.Count; y++) _log.AddLogLine($"{y:00}  {rows[y]}", Color.gray);
            _log.AddLogLine("  " + TerrainRules.Legend, Color.gray);
            _log.AddLogLine("  " + string.Join(" · ", legend), Color.gray);
        }

        void PlaceCombatants(List<Combatant> party, List<Combatant> enemies)
        {
            if (_grid.Map.SpawnZones.Count > 0) { PlaceInZones(party, enemies); return; }
            // Party — left side
            var partyPositions = new List<GridPosition>
            {
                new GridPosition(2, 4), new GridPosition(2, 5),
                new GridPosition(1, 4), new GridPosition(1, 5),
            };
            for (int i = 0; i < party.Count && i < partyPositions.Count; i++)
                _grid.Place(party[i], partyPositions[i]);

            // Enemies — right side, spread out
            var enemyPositions = new List<GridPosition>
            {
                new GridPosition(12, 5), new GridPosition(11, 4),
                new GridPosition(13, 4), new GridPosition(10, 6),
                new GridPosition(12, 3), new GridPosition(14, 5),
                new GridPosition(11, 6),
            };
            for (int i = 0; i < enemies.Count && i < enemyPositions.Count; i++)
                _grid.Place(enemies[i], enemyPositions[i]);
        }

        /// <summary>
        /// A map with spawn zones: each creature goes to the free spawn cell nearest the spot the open-field layout gives it,
        /// shifted to this map (the party's offsets from the left edge and the middle row, the enemies' from the right edge
        /// and the middle row). A zone that is not a full-height strip (a dungeon room) gets the layout centred on it instead.
        /// Ties: lower y, then lower x. Only cells connected to the other side's zone are used.
        /// </summary>
        void PlaceInZones(List<Combatant> party, List<Combatant> enemies)
        {
            var m = _grid.Map;
            int dy = m.Height / 2 - 5;
            var partyAt = new[] { (2, 4), (2, 5), (1, 4), (1, 5) };
            var enemyAt = new[] { (12, 5), (11, 4), (13, 4), (10, 6), (12, 3), (14, 5), (11, 6) };
            void Put(List<Combatant> who, string side, (int x, int y)[] at, int dx)
            {
                var cells = m.SpawnCells(side);
                var zone = m.SpawnZones.First(z => z.Side == side);
                bool strip = zone.Y0 == 0 && zone.Y1 == m.Height - 1;
                double cx = at.Average(a => a.x), cy = at.Average(a => a.y);
                for (int i = 0; i < who.Count; i++)
                {
                    var (ax, ay) = at[i % at.Length];
                    var want = strip ? new GridPosition(ax + dx, ay + dy)
                                     : new GridPosition((int)System.Math.Round((zone.X0 + zone.X1) / 2.0 + ax - cx), (int)System.Math.Round((zone.Y0 + zone.Y1) / 2.0 + ay - cy));
                    var best = cells.Where(c => !_grid.IsOccupied(c))
                                    .OrderBy(c => c.DistanceTo(want)).ThenBy(c => System.Math.Abs(c.X - want.X) + System.Math.Abs(c.Y - want.Y))
                                    .ThenBy(c => c.Y).ThenBy(c => c.X).Select(c => (GridPosition?)c).FirstOrDefault();
                    if (best == null) throw new System.InvalidOperationException($"Map {m.Name}: no free {side} spawn cell for {who[i].Name}");
                    _grid.Place(who[i], best.Value);
                }
            }
            Put(party, "Party", partyAt, 0);
            Put(enemies, "Enemy", enemyAt, m.Width - 16);
        }

        // ── Combat Loop ───────────────────────────────────────────────────────

        IEnumerator RunCombat(List<Combatant> party, List<Combatant> enemies,
                               List<Combatant> all)
        {
            _all = all;
            // Deafened: −4 Initiative (VoL_Conditions)
            var initiative = all
                .Select(c => (c, Random.Range(1,21) + c.Initiative - (c.HasCondition("Deafened") ? 4 : 0)))
                .OrderByDescending(x => x.Item2).ToList();
            _initScore.Clear(); _initDirty = false;
            foreach (var (c, roll) in initiative) _initScore[c] = roll;

            _log.AddLogLine("== INITIATIVE ===========================================", Color.white);
            foreach (var (c, roll) in initiative)
                _log.AddLogLine($"  {c.Name,-26} +{roll}", Color.gray);
            _round = 0;
            PhobiaChecks(party, enemies);   // New phobia: a Moxie save at the start of the encounter

            yield return Wait(RoundDelay);

            int round = 1;
            while (round <= 30)
            {
                if (!party.Any(c=>c.IsAlive) || !enemies.Any(c=>c.IsAlive)) break;

                _cur.Rounds = round;
                _round = round;
                _log.SetRound(round);
                _log.LogRound(round);
                // Alert Pheromone: raised Initiative re-sorts turn order from the next round (VOL_RULES §12)
                if (_initDirty)
                {
                    _initDirty = false;
                    initiative = initiative.Select(x => (x.c, _initScore[x.c])).OrderByDescending(x => x.Item2).ToList();
                    _log.AddLogLine("  [INITIATIVE] re-sorted: " + string.Join(", ", initiative.Select(x => $"{x.c.Name} {x.Item2}")), Color.gray);
                }
                yield return Wait(ActionDelay);

                foreach (var (combatant, _) in initiative)
                {
                    if (!combatant.IsAlive) continue;
                    if (!party.Any(c=>c.IsAlive) || !enemies.Any(c=>c.IsAlive)) goto End;

                    Visual?.SetCurrentActor(combatant);
                    _actor = combatant;
                    _turn = null;
                    _oaUsedThisTurn.Clear();
                    _log.SetCurrentActorName(combatant.Name);
                    StartOfTurn(combatant, all);
                    if (!combatant.IsAlive)   // killed by ongoing damage (or an injury's bleeding)
                    {
                        if (combatant.IsPlayerCharacter) { _grid.Remove(combatant); Visual?.UpdateToken(combatant); }
                        _actor = null;
                        if (!party.Any(c=>c.IsAlive) || !enemies.Any(c=>c.IsAlive)) goto End;
                        continue;
                    }

                    if (combatant.IsDowned)
                    {
                        yield return Run(ResolveDeathSave(combatant));
                        _log.UpdateCombatant(combatant);
                        if (!combatant.IsAlive) { _grid.Remove(combatant); Visual?.UpdateToken(combatant); }
                        else EndOfTurn(combatant, all);
                        _actor = null;
                        yield return Wait(ActionDelay);
                        continue;
                    }

                    _log.SetCurrentActorName(combatant.Name);
                    _log.SetStatus($"{combatant.Name}'s turn...",
                        combatant.IsPlayerCharacter ? Color.cyan : new Color(1f,0.4f,0.2f));

                    if (combatant.IsPlayerCharacter)
                        yield return Run(Human != null ? HumanTurn(combatant, enemies, party) : PlayerTurn(combatant, enemies, party));
                    else
                        yield return Run(EnemyTurn(combatant, party, enemies));

                    // Heroic Opportunity: an extra Standard Action at the end of the turn (VoL §9); a human spends theirs
                    // during the turn instead (CommandKind.HeroicOpportunity)
                    if (combatant.IsPlayerCharacter) { if (Human == null) yield return Run(HeroicOpportunity(combatant, enemies, party)); }
                    else                             yield return Run(HeroicOpportunity(combatant, party, enemies));
                    // Busted kidney: a save after each Standard Action taken this turn
                    if (combatant.IsPlayerCharacter && _turn != null) InjuryAfterStandards(combatant, _turn.StandardsUsed);

                    if (combatant.IsAlive) EndOfTurn(combatant, all);
                    _actor = null;

                    foreach (var c in all) { _log.UpdateCombatant(c); Visual?.UpdateToken(c); }
                    Visual?.ClearHighlights();
                    yield return Wait(ActionDelay);
                }

                // Conditions do not tick at end of round: they end by save, by a stated turn
                // boundary, by standing (Prone) or with the encounter (VoL §3, §7).
                // Cooldowns tick once per round for everyone, players and monsters (VoL §6)
                foreach (var c in all) if (c.IsAlive)
                {
                    foreach (var ab in c.CooldownAbilities) ab.TickCooldown();
                    c.Defiance.TickCooldown();
                }
                round++;
                yield return Wait(RoundDelay);
            }

            End:
            bool won = enemies.All(e=>!e.IsAlive);
            _cur.Winner = won ? "Party" : party.Any(c => c.IsAlive) ? "None (round limit)" : "Enemies";
            _log.SetStatus(won?"PARTY VICTORIOUS!":"PARTY DEFEATED", won?Color.green:Color.red);
            _log.LogResult(won);
            Visual?.ClearHighlights();
        }

        // ── Start of Turn ─────────────────────────────────────────────────────

        void StartOfTurn(Combatant c, List<Combatant> all)
        {
            InjuryStartOfTurn(c);   // Adrenaline rush, Internal bleeding, Open wound, Minor expiry (Injury Table)
            if (!c.IsAlive) return;

            // "Until the start of c's next turn" ends now, on whoever carries it
            foreach (var x in all)
                for (int i = x.Conditions.Count - 1; i >= 0; i--)
                {
                    var cond = x.Conditions[i];
                    if (cond.Ends == ConditionEnd.StartOfTurn && cond.TimedBy == c)
                    {
                        x.Conditions.RemoveAt(i);
                        _log.LogStatus($"    {x.Name}: {cond} ends (start of {c.Name}'s turn)");
                    }
                }

            ZoneStartOfTurn(c);
            if (!c.IsAlive) return;
            BuffStartOfTurn(c);
            if (!c.IsAlive) return;

            // Ongoing N [type]: N damage of that type at the start of the turn; resistance applies to
            // each tick; save ends. One per type (highest wins), different types stack (VoL §7).
            if (!c.IsDowned)
                foreach (var ong in c.Conditions.Where(x => x.Name.StartsWith("Ongoing ")).ToList())
                {
                    string type = ong.Name.Substring("Ongoing ".Length);
                    _log.LogStatus($"    [ONGOING] {c.Name} takes ongoing {ong.Value} {type}");
                    ApplyDamage(c, ong.Value, type == Untyped ? "" : type, false, ong.Source, ong.Name, true);
                    if (c.IsDowned) break;
                }

            // Regeneration N: regain N PD at the start of the turn; not while Downed (VoL §7).
            // Sources: a "Regeneration" condition, or a power whose Regen lasts while it is on cooldown.
            if (!c.IsDowned && c.IsAlive)
            {
                int regen = c.GetCondition("Regeneration")?.Value ?? 0;
                foreach (var b in c.Buffs.Where(b => !string.IsNullOrEmpty(b.Ability.BuffRegenStat)))
                    regen = Mathf.Max(regen, GetStat(c, b.Ability.BuffRegenStat));
                foreach (var ab in c.CooldownAbilities.Where(a => a.IsOnCooldown && (!string.IsNullOrEmpty(a.RegenStat) || a.RegenFlat > 0)))
                    regen = Mathf.Max(regen, ab.RegenFlat > 0 ? ab.RegenFlat : GetStat(c, ab.RegenStat));
                int healed = Mathf.Min(regen, c.MaxPD - c.CurrentPD);
                if (healed > 0)
                {
                    c.CurrentPD += healed;
                    _log.LogStatus($"    [REGEN] {c.Name} regains {healed} PD (Regeneration {regen})");
                    _log.UpdateCombatant(c);
                }
            }

            if (c.IsPrime)   // RULES_GAP G3.5: VoL gives start-of-turn saves to UNBOUND creatures, not Primes
                for (int i=c.Conditions.Count-1; i>=0; i--)
                    if (c.Conditions[i].Ends == ConditionEnd.SaveEnds && Combatant.RollSave(out _, c.SaveBonus))
                    {
                        _log.LogStatus($"  [PRIME SAVE] {c.Name} saves vs {c.Conditions[i].Name}");
                        if (c.Conditions[i].Cascade != null && c.Conditions[i].Cascade.Count > 0) Cascade(c, i); else c.Conditions.RemoveAt(i);
                    }
            // No recharge rolls: every cooldown is a countdown, ticked at the end of the round (VoL §6).
        }

        /// <summary>
        /// End of c's turn: "until the end of c's next turn" conditions end (on anyone), then c rolls
        /// a saving throw (d20 11+) against each of its own save-ends conditions (VoL §3).
        /// </summary>
        void EndOfTurn(Combatant c, List<Combatant> all)
        {
            c.SpeedZero = false;
            BuffEndOfTurn(c);
            _buffStartedThisTurn.Clear();
            AuraDamage(c, all);
            if (!c.IsAlive) return;

            foreach (var x in all)
                for (int i = x.Conditions.Count - 1; i >= 0; i--)
                {
                    var cond = x.Conditions[i];
                    if (cond.Ends != ConditionEnd.EndOfTurn || cond.TimedBy != c) continue;
                    if (cond.SkipNextBoundary) { cond.SkipNextBoundary = false; continue; }
                    x.Conditions.RemoveAt(i);
                    _log.LogStatus($"    {x.Name}: {cond} ends (end of {c.Name}'s turn)");
                }

            // Prime Action Recovery (VoL §2): ending its turn ends any Dazed, Stunned or Dominated on it (before saves)
            foreach (var name in MonsterMath.ActionRecovery(c))
            {
                Count($"Action Recovery: {c.Name}");
                _log.LogStatus($"    [ACTION RECOVERY] {c.Name} ends its turn: {name} ends");
            }

            for (int i = c.Conditions.Count - 1; i >= 0; i--)
            {
                var cond = c.Conditions[i];
                if (cond.Ends != ConditionEnd.SaveEnds) continue;
                var boon = new List<string>();
                int bonus = c.SaveBonus + SaveBoon(c, boon);   // Ready for round two: +2 on the next save
                foreach (var sb2 in c.SaveBonuses.Where(x => x.Against.Contains(cond.Name)))
                { bonus += sb2.Bonus; boon.Add($"passive {sb2.Bonus:+0;-0}"); }
                bool ok = SaveRoll(c, bonus, $"vs {cond.Name}", out int roll);
                string sb = bonus != 0 ? $" {bonus:+0;-0}" + (boon.Count > 0 ? $" ({string.Join(", ", boon)})" : "") : "";
                bool cascades = ok && cond.Cascade != null && cond.Cascade.Count > 0;
                _log.LogStatus($"    [SAVE] {c.Name} vs {cond}: d20({roll}){sb} -> {(cascades ? $"saved: {cond.Cascade[0]} instead" : ok ? "saved, ends" : "fails")}");
                if (cascades) Cascade(c, i);
                else if (ok) c.Conditions.RemoveAt(i);
            }

            _log.UpdateCombatant(c);
        }

        static string EndText(ActiveCondition c) => c.Ends switch
        {
            ConditionEnd.SaveEnds       => " (save ends)",
            ConditionEnd.EndOfTurn      => $" (until end of {c.TimedBy?.Name}'s next turn)",
            ConditionEnd.StartOfTurn    => $" (until start of {c.TimedBy?.Name}'s next turn)",
            ConditionEnd.UntilStand     => " (until it stands)",
            _                           => " (until end of encounter)",
        };

        /// <summary>
        /// Apply a condition from `source`. Prone always lasts until the creature stands.
        /// A turn-bounded duration is timed by the source's turns.
        /// </summary>
        ActiveCondition ApplyCondition(Combatant target, string name, ConditionEnd ends, Combatant source, int value = 0)
        {
            if (name == "Prone") ends = ConditionEnd.UntilStand;
            bool timed = ends == ConditionEnd.EndOfTurn || ends == ConditionEnd.StartOfTurn;
            return target.AddCondition(new ActiveCondition
            {
                Name             = name,
                Value            = value,
                Ends             = ends,
                Source           = source,
                TimedBy          = timed ? source : null,
                SkipNextBoundary = ends == ConditionEnd.EndOfTurn && source == _actor,
            });
        }

        // ── Turn structure ────────────────────────────────────────────────────

        /// <summary>
        /// What a creature has left to spend this turn (VoL §5): one Standard, one Move and one Simple.
        /// Dazed: only one action in total. Stunned: none.
        /// </summary>
        class TurnBudget
        {
            public bool Standard = true, Move = true, Simple = true;
            public int  Actions  = 2;
            /// <summary>Standard Actions taken this turn (Busted kidney); a Heroic Opportunity adds one.</summary>
            public int  StandardsUsed;
            /// <summary>Paranoia / Berserk failed: this turn it attacks the nearest creature, ally or not.</summary>
            public bool AttackNearest;
            /// <summary>Set when Feared moved it this turn: it may not move closer to this creature.</summary>
            public Combatant FearedOf;

            public bool CanUseMove     => Move && Actions > 0;
            public bool CanUseStandard => Standard && Actions > 0;
            public bool CanUseSimple   => Simple && Actions > 0;
            /// <summary>Actions counts the Standard and the Move; a creature held to one action (Dazed) spends its
            /// one action on a Simple, so the AI only takes one with Actions ≥ 2 (PlayerTurn).</summary>
            public void SpendSimple()   { Simple = false; }
            public void SpendMove()     { Move = false; Actions--; }
            public void SpendStandard() { Standard = false; Actions--; StandardsUsed++; }
        }

        TurnBudget NewTurn(Combatant actor) => _turn = new TurnBudget
        {
            Actions = actor.HasCondition("Stunned") ? 0 : actor.HasCondition("Dazed") ? 1 : 2,
        };

        /// <summary>Within reach and, beyond adjacent, in line of sight (terrain pass 1: Walls and Obstacles block it).</summary>
        bool InReach(Combatant a, Combatant t, int reach) =>
            _grid.IsInMeleeRange(a, t, reach) &&
            (_grid.GetPosition(a).DistanceTo(_grid.GetPosition(t)) <= 1 || _grid.HasLineOfSight(_grid.GetPosition(a), _grid.GetPosition(t)));

        void ShowMove(Combatant actor, List<GridPosition> path)
        {
            if (path == null || path.Count == 0) return;
            Visual?.HighlightPath(path);
            Visual?.UpdateToken(actor);
            InjuryAfterMove(actor, path.Count);   // Lose a leg / Broken leg
        }

        /// <summary>
        /// The start of every acting turn: Stunned does nothing; Feared spends the Move fleeing its
        /// source at full Speed by the most direct route (a Prone creature must stand first, which
        /// uses that Move). Returns false when the turn is over.
        /// </summary>
        bool TurnPrelude(Combatant actor, TurnBudget turn)
        {
            if (actor.HasCondition("Stunned"))
            {
                _log.LogStatus($"  {actor.Name} is Stunned — no actions.");
                return false;
            }
            if (actor.HasCondition("Dazed"))
                _log.LogStatus($"  {actor.Name} is Dazed — one action this turn.");

            var fear = actor.GetCondition("Feared");
            if (fear != null && fear.Source != null && fear.Source.IsAlive && _grid.IsOnGrid(fear.Source))
            {
                turn.FearedOf = fear.Source;
                if (actor.HasCondition("Prone"))
                    StandUp(actor, turn);
                else if (turn.CanUseMove && actor.CanMove)
                {
                    turn.SpendMove();
                    var path = _grid.MoveAwayFrom(actor, _grid.GetPosition(fear.Source),
                                                  actor.EffectiveSpeed, int.MaxValue, OAHook(actor));
                    _log.LogStatus(path.Count > 0
                        ? $"    {actor.Name} flees {path.Count} space(s) from {fear.Source.Name} (Feared)"
                        : $"    {actor.Name} is Feared but has nowhere farther to go — stays put");
                    ShowMove(actor, path);
                }
            }
            return turn.Actions > 0;
        }

        /// <summary>Standing from Prone costs the whole Move Action (VoL §5, §7).</summary>
        bool StandUp(Combatant actor, TurnBudget turn)
        {
            if (!turn.CanUseMove) return false;
            turn.SpendMove();
            actor.Conditions.RemoveAll(c => c.Name == "Prone");
            _log.LogStatus($"    {actor.Name} stands up (Move Action).");
            return true;
        }

        /// <summary>
        /// Move (if needed and allowed) so `ability` reaches `target`, then attack with the Standard
        /// Action. If the target still can't be reached, attack another foe already in reach
        /// (`pickInReach`), else report it.
        /// </summary>
        IEnumerator Engage(Combatant actor, CombatAbility ability, Combatant target,
                           List<Combatant> allies, List<Combatant> foes, TurnBudget turn,
                           System.Func<List<Combatant>, Combatant> pickInReach)
        {
            int reach = ReachOf(actor, ability);

            // Prone: stand first — unless Dazed with its one action better spent attacking from the ground
            if (actor.HasCondition("Prone") && (turn.Actions >= 2 || !InReach(actor, target, reach)))
                StandUp(actor, turn);

            bool mayMove = turn.FearedOf == null && actor.CanMove && !actor.HasCondition("Prone");

            // Charge (GDD §8.7): Move + Standard, a straight unobstructed line to the target, then a melee attack at +2.
            // The PC AI charges only with a charge passive (Predator's Charge) — sim tactics; nobody else charges yet.
            if (mayMove && actor.IsPlayerCharacter && (!string.IsNullOrEmpty(actor.ChargeBonusDice) || !string.IsNullOrEmpty(actor.ChargeCondition)) &&
                ability.IsMeleeStrike && reach == 1 && turn.CanUseMove && turn.CanUseStandard && turn.Actions >= 2 &&
                !actor.HasCondition("Fatigued") && !actor.HasCondition("Exhausted") && !InReach(actor, target, reach))
            {
                var from0 = _grid.GetPosition(actor);
                var to    = _grid.GetPosition(target);
                var line  = _grid.LineCells(from0, to, from0.DistanceTo(to));
                int stop  = line.FindIndex(p => p.DistanceTo(to) <= 1);
                var path  = stop < 0 ? null : line.Take(stop + 1).ToList();
                // unobstructed: every square enterable (no creature, Wall, Obstacle, DeepWater) and the squares' cost within Speed
                bool clear = path != null && path.Count > 0 &&
                             path.Select((p, i) => _grid.CanStep(i == 0 ? from0 : path[i - 1], p) && _grid.TerrainAt(p) != Terrain.Door).All(ok => ok) &&
                             path.Sum(_grid.MoveCost) <= actor.EffectiveSpeed;
                if (clear)
                {
                    turn.SpendMove(); turn.SpendStandard();
                    Count($"Charge: {actor.Name}");
                    _log.LogStatus($"    [CHARGE] {actor.Name} charges {target.Name}: {path.Count} space(s) in a straight line");
                    var at = from0; int moved = 0;
                    foreach (var p in path)
                    {
                        if (!ProvokeOpportunityAttacks(actor, at, "leaves an adjacent space", moving: true)) break;
                        if (!_grid.Place(actor, p)) break;
                        at = p; moved++;
                    }
                    ShowMove(actor, path.Take(moved).ToList());
                    if (actor.IsAlive && !actor.IsDowned && target.IsAlive && InReach(actor, target, reach))
                    {
                        Visual?.HighlightAttack(target);
                        _charging = true;
                        yield return Run(ResolveAttack(actor, target, ability, allies, _grid.HasFlankingBonus(actor, target, allies)));
                        _charging = false;
                    }
                    yield break;
                }
            }

            bool holding = false;
            if (mayMove && turn.CanUseMove)
            {
                List<GridPosition> path = null;
                var spot = actor.Role == "Artillery" && ability.IsRanged && reach > 1 ? FiringPosition(actor, target, reach, foes) : null;
                if (spot != null)
                {
                    // Artillery (terrain pass 1): to a square with line of sight and, where it can, Cover — then fire
                    if (spot.Value.cell != _grid.GetPosition(actor))
                    {
                        turn.SpendMove();
                        path = _grid.MoveToward(actor, spot.Value.cell, actor.EffectiveSpeed, 0, OAHook(actor));
                        if (path.Count > 0)
                        {
                            Count("Artillery: moves to a firing position");
                            _log.LogStatus($"    {actor.Name} moves {path.Count} space(s) to a firing position {spot.Value.cell}" +
                                           (spot.Value.cover > 0 ? $" ({(spot.Value.cover >= 5 ? "Superior Cover" : "Cover")} from {target.Name})" : " (no Cover)"));
                        }
                    }
                }
                else if (!ability.IsRanged && !InReach(actor, target, reach) && HoldSpot(actor, allies, foes) is GridPosition hold)
                {
                    // Outnumbered: hold a doorway / passage instead of walking into the open (terrain pass 2)
                    if (hold != _grid.GetPosition(actor))
                    {
                        turn.SpendMove();
                        path = _grid.MoveToward(actor, hold, actor.EffectiveSpeed, 0, OAHook(actor));
                    }
                    if (_grid.GetPosition(actor) == hold)
                    {
                        holding = true;
                        Count($"Chokepoint: holds ({(actor.IsPlayerCharacter ? "by PCs" : "by monsters")})");
                        _log.LogStatus($"    [HOLD] {actor.Name} holds the chokepoint at {hold} (outnumbered)" +
                                       (path != null && path.Count > 0 ? $", {path.Count} space(s) to get there" : ""));
                    }
                }
                else if (actor.Role == "Artillery" && ability.IsRanged && InReach(actor, target, 1))
                {
                    path = _grid.MoveAwayFrom(actor, _grid.GetPosition(target), actor.EffectiveSpeed, reach, OAHook(actor));
                    if (path.Count > 0)
                    {
                        turn.SpendMove();
                        _log.LogStatus($"    {actor.Name} backs away {path.Count} space(s) from {target.Name}");
                    }
                }
                else if (!InReach(actor, target, reach))
                {
                    turn.SpendMove();
                    path = _grid.MoveToward(actor, _grid.GetPosition(target), actor.EffectiveSpeed, reach, OAHook(actor));
                    if (path.Count > 0)
                        _log.LogStatus($"    {actor.Name} moves {path.Count} space(s) toward {target.Name}" +
                                       (actor.HasCondition("Slowed") ? " (Slowed)" : ""));
                }
                if (path != null && path.Count > 0)
                {
                    ShowMove(actor, path);
                    yield return Wait(ActionDelay * 0.5f);
                }
            }

            if (!turn.CanUseStandard || actor.IsDowned || !actor.IsAlive) yield break;

            if (!InReach(actor, target, reach))
            {
                var alt = pickInReach(foes.Where(f => f.IsAlive && InReach(actor, f, reach)).ToList());   // Downed foes too (X.8)
                if (alt != null) target = alt;
                else if (holding)
                {
                    // Holding the chokepoint: no second move into the open; Defend if it would
                    _log.LogStatus($"    {actor.Name} waits at the chokepoint");
                    if (WouldDefend(actor)) { turn.SpendStandard(); UseDefend(actor); }
                    yield break;
                }
                else if (mayMove && actor.CanMove)
                {
                    // Standard Action spent as a second Move (VoL §5): close in, no attack this turn
                    turn.SpendStandard();
                    var path2 = _grid.MoveToward(actor, _grid.GetPosition(target), actor.EffectiveSpeed, reach, OAHook(actor));
                    string why = path2.Count > 0 ? null : _grid.BlockedReason(actor, target);
                    if (why != null) Count($"Blocked: {why} ({(actor.IsPlayerCharacter ? "by PCs" : "by monsters")})");
                    _log.LogStatus(path2.Count > 0
                        ? $"    {actor.Name} spends its Standard Action to move {path2.Count} more space(s) toward {target.Name}"
                        : $"    {actor.Name} couldn't reach {target.Name} (blocked: {why})");
                    ShowMove(actor, path2);
                    // Blocked: the Standard did nothing — a Wounded PC Defends instead of passing
                    if (path2.Count == 0 && WouldDefend(actor)) UseDefend(actor);
                    yield break;
                }
                else
                {
                    _log.LogStatus($"    {actor.Name} couldn't reach {target.Name}" +
                                   (!actor.CanMove ? " (can't move)" : ""));
                    if (WouldDefend(actor)) { turn.SpendStandard(); UseDefend(actor); }
                    yield break;
                }
            }

            turn.SpendStandard();
            // A ranged attack made while adjacent to an enemy provokes (VoL §5)
            if (ability.ProvokesWhenAdjacent &&
                !ProvokeOpportunityAttacks(actor, _grid.GetPosition(actor), "attacks at range while adjacent"))
                yield break;
            bool flanking = _grid.HasFlankingBonus(actor, target, allies);
            if (!ability.IsRanged && _grid.Map.HasTerrain && _grid.IsChokepoint(_grid.GetPosition(actor)) && Outnumbered(actor, allies, foes))
                Count($"Chokepoint: fights from it ({(actor.IsPlayerCharacter ? "by PCs" : "by monsters")})");
            Visual?.HighlightAttack(target);
            yield return Run(ResolveAttack(actor, target, ability, allies, flanking));
        }

        /// <summary>
        /// Artillery's firing position (terrain pass 1, sim tactics): a square it can reach this move from which `target` is
        /// within `reach` and in line of sight, not adjacent to a standing foe. Best: the highest Cover from the target shooting
        /// back (the target's corner lines to the square, blocked by terrain and the Artillery's allies) minus the Cover the
        /// target has against this shot — so it never trades an equal penalty on its own roll for protection; then the more
        /// Cover; then staying put; then the cheapest move. Null when no square qualifies
        /// (approach or back away as before).
        /// </summary>
        (GridPosition cell, int cover)? FiringPosition(Combatant actor, Combatant target, int reach, List<Combatant> foes)
        {
            if (!_grid.TryGetPosition(actor, out var here) || !_grid.TryGetPosition(target, out var tPos)) return null;
            var threats = foes.Where(f => f.IsAlive && !f.IsDowned && _grid.IsOnGrid(f)).Select(f => _grid.GetPosition(f)).ToList();
            (GridPosition cell, int cover, int exposed, int cost)? best = null;
            foreach (var kv in _grid.ReachableWithin(actor, actor.EffectiveSpeed))
            {
                var cell = kv.Key;
                int d = cell.DistanceTo(tPos);
                if (d > reach || d <= 1 || threats.Any(t => t.DistanceTo(cell) <= 1) || !_grid.HasLineOfSight(cell, tPos)) continue;
                int cover   = _grid.CoverPenalty(tPos, cell, c => c.IsAlive && c != actor && c != target && c.IsPlayerCharacter == actor.IsPlayerCharacter);
                int exposed = _grid.CoverPenalty(cell, tPos, c => c.IsAlive && c != actor && c != target && c.IsPlayerCharacter != actor.IsPlayerCharacter);
                int cost    = cell == here ? -1 : kv.Value;   // staying put wins a tie
                int net = cover - exposed, bestNet = best == null ? 0 : best.Value.cover - best.Value.exposed;
                if (best == null || net > bestNet ||
                    (net == bestNet && (cover > best.Value.cover || (cover == best.Value.cover && cost < best.Value.cost))))
                    best = (cell, cover, exposed, cost);
            }
            return best == null ? null : (best.Value.cell, best.Value.cover);
        }

        // ── Heroic Opportunities (VoL §9) ─────────────────────────────────────

        /// <summary>
        /// Spend a Heroic Opportunity for an extra Standard Action — only when an attack the actor can
        /// make from where it stands would, at average damage on a hit, Down a standing PC or kill a
        /// monster. Not while Downed, Stunned or Dazed (one action). No movement.
        /// </summary>
        IEnumerator HeroicOpportunity(Combatant actor, List<Combatant> foes, List<Combatant> allies)
        {
            if (actor.HeroicOpportunities <= 0 || !actor.IsAlive || actor.IsDowned ||
                actor.HasCondition("Stunned") || actor.HasCondition("Dazed") || !_grid.IsOnGrid(actor)) yield break;

            var usable = actor.AtWills.Concat(actor.CooldownAbilities.Where(a => !a.IsOnCooldown))
                              .Where(a => !a.IsSelfUtility && a.HasDamageLine && a.Action == "Standard").ToList();
            CombatAbility bestAb = null; Combatant bestT = null; int bestDmg = 0;
            foreach (var ab in usable)
                foreach (var f in foes.Where(f => f.IsAlive && !f.IsDowned && _grid.IsOnGrid(f) && InReach(actor, f, ReachOf(actor, ab))))
                {
                    int dmg = AverageDamage(actor, ab, f);
                    if (dmg >= f.CurrentPD + f.Shielding && dmg > bestDmg) { bestAb = ab; bestT = f; bestDmg = dmg; }
                }
            if (bestAb == null) yield break;

            actor.HeroicOpportunities--;
            if (_turn != null) _turn.StandardsUsed++;   // an extra Standard Action
            Count($"Heroic Opportunity: {actor.Name}");
            _log.LogStatus($"  [HEROIC OPPORTUNITY] {actor.Name} takes an extra Standard Action: {bestAb.Name} vs {bestT.Name} " +
                           $"(avg {bestDmg} vs {bestT.CurrentPD + bestT.Shielding} PD; {actor.HeroicOpportunities} left)");
            if (bestAb.ProvokesWhenAdjacent &&
                !ProvokeOpportunityAttacks(actor, _grid.GetPosition(actor), "attacks at range while adjacent"))
                yield break;
            var mates = allies.Where(a => a.IsAlive && a != actor).ToList();
            bool flanking = _grid.HasFlankingBonus(actor, bestT, mates);
            Visual?.HighlightAttack(bestT);
            yield return Run(ResolveAttack(actor, bestT, bestAb, mates, flanking));
        }

        /// <summary>Average damage of a hit (no crit) after Weakened, Vulnerable and resistance — no dice rolled.</summary>
        int AverageDamage(Combatant a, CombatAbility ab, Combatant t)
        {
            float avg;
            if (a.IsMinion && ab.FixedDamage > 0) avg = ab.FixedDamage;
            else
            {
                avg = ab.FlatDamageBonus;
                if (ab.WeaponDieCount > 0 && Dice.TryParse(ab.DieFor(a), out int n1, out int s1)) avg += ab.WeaponDieCount * n1 * (s1 + 1) / 2f;
                if (!string.IsNullOrEmpty(ab.BonusDice) && Dice.TryParse(ab.BonusDice, out int n2, out int s2)) avg += n2 * (s2 + 1) / 2f;
                if (!string.IsNullOrEmpty(ab.DamageStat))  avg += GetStat(a, ab.DamageStat);
                if (!string.IsNullOrEmpty(ab.DamageStat2)) avg += GetStat(a, ab.DamageStat2);
                avg += EnemiesWithinBonus(a, ab);
                avg = Mathf.Max(1, avg);
            }
            int dmg = Mathf.FloorToInt(avg);
            if (a.HasCondition("Weakened")) dmg /= 2;
            return DamageMath.Modified(t, dmg, ab.DamageTypeFor(a));
        }

        /// <summary>AI: a Wounded PC with no target it can reach Defends rather than pass (VoL §5).</summary>
        static bool WouldDefend(Combatant c) => c.IsPlayerCharacter && c.IsBloodied && c.IsAlive && !c.IsDowned;

        /// <summary>DEFEND — universal Standard Action: +4 to all four defenses until the start of your next
        /// turn; ends immediately if you attack (VoL §5).</summary>
        void UseDefend(Combatant c)
        {
            ApplyCondition(c, "Defending", ConditionEnd.StartOfTurn, c, 4);
            Count($"Defend: {c.Name}");
            _log.LogStatus($"    [DEFEND] {c.Name} defends: +4 all defenses until the start of their next turn");
            _log.UpdateCombatant(c);
        }

        /// <summary>Defiance: spend a Rally, recover PD = Rally value, +2 all defenses until the start of the user's next turn.</summary>
        void UseDefiance(Combatant c)
        {
            SpendRally(c);
            int healed = Mathf.Min(c.RallyValue, c.MaxPD - c.CurrentPD);
            c.CurrentPD += healed;
            ApplyCondition(c, "Defiance", ConditionEnd.StartOfTurn, c, 2);
            c.Defiance.Use();
            _log.LogStatus($"    [DEFIANCE] {c.Name} spends a Rally: +{healed} PD, +2 all defenses until the start of their next turn ({c.Rallies} Rallies left)");
            _log.UpdateCombatant(c);
        }

        /// <summary>
        /// Auras (VoL §2): a creature that ends its turn inside an enemy's damage aura takes its damage.
        /// Same-named auras from different creatures stack; one creature's aura never stacks with itself;
        /// binary-state auras apply once (AuraMath). Not while Downed (as ongoing damage). Binary auras
        /// have no mechanical effect yet — no def carries one.
        /// </summary>
        void AuraDamage(Combatant c, List<Combatant> all)
        {
            if (c.IsDowned || !_grid.TryGetPosition(c, out var at)) return;
            var touching = all.Where(o => o.IsAlive && !o.IsDowned && o.IsPlayerCharacter != c.IsPlayerCharacter)
                              .SelectMany(o => o.Auras)
                              .Where(a => _grid.TryGetPosition(a.Owner, out var op) && op.DistanceTo(at) <= a.Radius);
            foreach (var a in AuraMath.Applicable(touching))
            {
                if (a.Binary || a.Damage <= 0) continue;
                Count($"Aura: {a.Name}");
                _log.LogStatus($"    [AURA] {c.Name} ends its turn in {a.Owner.Name}'s {a.Name}: {a.Damage} {a.DamageType}");
                ApplyDamage(c, a.Damage, a.DamageType, false, a.Owner, a.Name);
                if (c.IsDowned || !c.IsAlive) break;
            }
        }

        /// <summary>Monster Defiance (VoL §2): no Rally, once per encounter, +0.50 × max PD, +2 all defenses until the start of its next turn.</summary>
        void UseMonsterDefiance(Combatant c)
        {
            c.MonsterDefianceUsed = true;
            int healed = Mathf.Min(MonsterMath.MonsterDefianceHeal(c.MaxPD), c.MaxPD - c.CurrentPD);
            c.CurrentPD += healed;
            ApplyCondition(c, "Defiance", ConditionEnd.StartOfTurn, c, 2);
            Count($"Defiance: {c.Name}");
            _log.LogStatus($"    [DEFIANCE] {c.Name}: +{healed} PD, +2 all defenses until the start of its next turn (once per encounter)");
            _log.UpdateCombatant(c);
        }

        // ── Opportunity Attacks (VoL §5) ──────────────────────────────────────

        /// <summary>A movement hook: leaving a square adjacent to an enemy provokes it.</summary>
        System.Func<GridPosition, bool> OAHook(Combatant mover)
            => from => ProvokeOpportunityAttacks(mover, from, "leaves an adjacent space", moving: true);

        /// <summary>
        /// Every enemy adjacent to `from` that can (not Dazed, Stunned or Downed; has a melee attack;
        /// hasn't made an OA this turn) makes one melee basic attack at full bonus against `mover`.
        /// Only voluntary movement and ranged attacks call this: forced movement, teleports and
        /// Combat Maneuvers never provoke. Returns false if the mover went down (stop moving/acting).
        /// </summary>
        /// <remarks>Moving away from the creature that Engages it: that creature may make its Engaged-trigger
        /// ability (Prey, if off cooldown) as the Opportunity Attack instead of its basic attack (VoL §7).</remarks>
        bool ProvokeOpportunityAttacks(Combatant mover, GridPosition from, string why, bool moving = false)
        {
            var opponents = _all
                .Where(o => o.IsPlayerCharacter != mover.IsPlayerCharacter && o.CanTakeOpportunityActions &&
                            !_oaUsedThisTurn.Contains(o) && _grid.TryGetPosition(o, out var op) && op.DistanceTo(from) <= 1)
                .ToList();
            foreach (var opp in opponents)
            {
                var basic = opp.AtWills.FirstOrDefault(a => a.IsMeleeAttack);
                CombatAbility engagedTrigger = moving && mover.GetCondition("Engaged")?.Source == opp
                    ? opp.CooldownAbilities.Concat(opp.AtWills).FirstOrDefault(a => a.OpportunityWhenEngagedMoves && !a.IsOnCooldown)
                    : null;
                if (engagedTrigger != null) basic = engagedTrigger;
                if (basic == null) continue;   // e.g. Spitters: no melee attack, no OA
                if (opp.IsPlayerCharacter && Human != null && !Human.TakeOpportunityAttacks)
                {
                    _log.LogStatus($"    [OA] {mover.Name} {why} — {opp.Name} lets it go (the player declines opportunity attacks)");
                    continue;
                }
                _oaUsedThisTurn.Add(opp);
                _log.LogStatus($"    [OA] {mover.Name} {why} — {opp.Name} makes an opportunity attack ({basic.Name})" +
                               (engagedTrigger != null ? " — its Engaged target moves away" : ""));
                var oppAllies = _all.Where(a => a.IsPlayerCharacter == opp.IsPlayerCharacter && a != opp && a.IsAlive).ToList();
                bool flank = _grid.HasFlankingBonus(opp, mover, oppAllies);
                Drain(ResolveAttack(opp, mover, basic, oppAllies, flank));
                if (!mover.IsAlive || mover.IsDowned) return false;
            }
            return true;
        }

        // ── Player Turn ───────────────────────────────────────────────────────

        IEnumerator PlayerTurn(Combatant actor, List<Combatant> enemies,
                                List<Combatant> party)
        {
            var turn = NewTurn(actor);
            if (!InjuryTurnStart(actor, turn)) yield break;   // Injury Table start-of-turn saves, Catatonic
            if (!TurnPrelude(actor, turn)) { foreach (var z in _zones.Where(z => z.Owner == actor).ToList()) EndZone(z, $"{actor.Name} can't take a Move Action"); yield break; }
            SustainZones(actor, turn);

            // Move-action teleport (AbilityDef action Move + teleport: Fold Space) when adjacent to a standing enemy (sim tactics)
            if (turn.CanUseMove && turn.FearedOf == null && !actor.HasCondition("Prone") &&
                _grid.GetAdjacentTo(actor).Any(o => o.IsPlayerCharacter != actor.IsPlayerCharacter && o.IsAlive && !o.IsDowned))
            {
                var tp = actor.CooldownAbilities.Concat(actor.AtWills).FirstOrDefault(a => a.IsMoveAction && a.Teleport > 0 && !a.IsOnCooldown);
                if (tp != null)
                {
                    turn.SpendMove();
                    _log.LogStatus($"    [MOVE ACTION] {actor.Name}: {tp.Name}");
                    yield return Run(ApplySelfUtility(actor, tp));
                }
            }

            // Paranoia / Berserk failed: attack the nearest creature, ally or not (Injury Table rows 56, 58)
            if (turn.AttackNearest && LashOut(actor, party, turn) is IEnumerator lash)
            {
                yield return Run(lash);
                yield break;
            }

            // Simple Action (VoL §5, once per round): the first off-cooldown Simple ability, if it isn't the
            // only action left (Dazed). The AI uses it whenever it can (pass 8b).
            if (turn.CanUseSimple && turn.Actions >= 2)
            {
                var near0 = _grid.GetNearest(actor, enemies.Where(e => e.IsAlive && !e.IsDowned).ToList());
                var simple = actor.CooldownAbilities.Concat(actor.AtWills).FirstOrDefault(a => a.IsSimple && !a.IsOnCooldown && SimpleWorthUsing(actor, a) &&
                                                                                           (a.IsSelfUtility || (near0 != null && InReach(actor, near0, ReachOf(actor, a)))));
                if (simple != null)
                {
                    turn.SpendSimple();
                    _log.LogStatus($"    [SIMPLE] {actor.Name}: {simple.Name} (Simple Action)");
                    yield return Run(ResolveAttack(actor, near0, simple, party, false));
                }
            }

            // Defiance when Wounded (at or below half PD): Standard Action, CD 5, spend a Rally (VoL §8)
            if (actor.IsBloodied && actor.CanUseDefiance && turn.CanUseStandard)
            {
                turn.SpendStandard();
                UseDefiance(actor);
                yield break;
            }

            // "Self or one creature within N spaces" abilities (allyTarget): the first off-cooldown one with someone who
            // needs it (AllyUtilityTarget); moves toward that ally if it is out of range (sim tactics, pass 8b)
            if (turn.CanUseStandard)
                foreach (var au in actor.CooldownAbilities.Concat(actor.AtWills).Where(a => a.AllyTarget && !a.IsOnCooldown && a.Action == "Standard"))
                {
                    var who = AllyUtilityTarget(actor, au, party, turn);
                    if (who == null) continue;
                    if (who != actor && !InReach(actor, who, au.Reach) && turn.CanUseMove && actor.CanMove && turn.FearedOf == null)
                    {
                        if (actor.HasCondition("Prone")) StandUp(actor, turn);
                        else
                        {
                            turn.SpendMove();
                            var p = _grid.MoveToward(actor, _grid.GetPosition(who), actor.EffectiveSpeed, au.Reach, OAHook(actor));
                            if (p.Count > 0) _log.LogStatus($"    {actor.Name} moves {p.Count} space(s) toward {who.Name}");
                            ShowMove(actor, p);
                            if (!actor.IsAlive || actor.IsDowned) yield break;
                        }
                    }
                    if (who != actor && !InReach(actor, who, au.Reach)) continue;
                    turn.SpendStandard();
                    UseAllyUtility(actor, au, who);
                    yield break;
                }

            // A healer (PcDef <healsAllies>; no PcDef sets it since pass 8b — Healing Spores does this now) heals a wounded ally: the target spends a Rally
            if (actor.HealsAllies && turn.CanUseStandard)
            {
                var wounded = party.Where(p=>p.IsAlive&&!p.IsDowned&&p.CurrentPD<p.MaxPD*0.6f&&p.Rallies>0)
                                   .OrderBy(p=>p.CurrentPD).FirstOrDefault();
                if (wounded != null)
                {
                    turn.SpendStandard();
                    SpendRally(wounded);
                    int h = wounded.RallyValue;
                    wounded.CurrentPD = Mathf.Min(wounded.CurrentPD+h, wounded.MaxPD);
                    _log.LogRally(wounded.Name, h);
                    _log.UpdateCombatant(wounded);
                    yield break;
                }
            }

            // Pick an ability — for coverage, not tactics (sim AI): among the usable Standard abilities (ready cooldowns and
            // at-wills) the one this PC has used least so far this run; a ready cooldown wins a tie with an at-will; remaining
            // ties at random (the seeded dice). A strict "ready cooldown first" starved every at-will but the first
            // (docs/reports/2026-12-29_coverage.md). allyTarget abilities are not attacks: only the step above uses them.
            var readyCds = actor.CooldownAbilities.Where(a => !a.IsOnCooldown && a.Action == "Standard" && !a.AllyTarget && AIWouldUse(actor, a, party)).ToList();
            var usable = readyCds.Concat(actor.AtWills.Where(a => a.Action == "Standard" && !a.AllyTarget && AIWouldUse(actor, a, party))).ToList();
            var fewest = FewestUses(actor, usable);
            var ability = LeastUsed(actor, fewest.Any(readyCds.Contains) ? fewest.Where(readyCds.Contains).ToList() : fewest);
            if (ability == null) yield break;

            // Always refresh live enemies at the moment of acting
            var liveEnemies = enemies.Where(e=>e.IsAlive&&!e.IsDowned).ToList();
            var nearest = _grid.GetNearestReachable(actor, liveEnemies);   // one it can walk up to (terrain pass 2)
            if (nearest == null) yield break;

            // Self-utility powers need no target: use it (Standard), then close in with the Move
            if (ability.IsSelfUtility)
            {
                if (!turn.CanUseStandard) yield break;
                turn.SpendStandard();
                yield return Run(ResolveAttack(actor, nearest, ability, party, false));
                if (actor.HasCondition("Prone")) StandUp(actor, turn);
                if (turn.CanUseMove && actor.CanMove && turn.FearedOf == null && _grid.IsOnGrid(nearest) && !InReach(actor, nearest, 1))
                {
                    turn.SpendMove();
                    var path = _grid.MoveToward(actor, _grid.GetPosition(nearest), actor.EffectiveSpeed, 1, OAHook(actor));
                    if (path.Count > 0) _log.LogStatus($"  {actor.Name} moves {path.Count} space(s) toward {nearest.Name}");
                    ShowMove(actor, path);
                }
                yield break;
            }

            // Move toward the nearest, then hit whoever in reach has the lowest PD
            yield return Run(Engage(actor, ability, nearest, party, enemies, turn,
                inReach => inReach.OrderBy(e => e.CurrentPD).FirstOrDefault()));
        }

        /// <summary>Paranoia / Berserk failed (Injury Table rows 56, 58): the turn's attack goes at the nearest creature, ally
        /// or not — the injury's choice, not the player's. Null when there is nobody or nothing to attack with.</summary>
        IEnumerator LashOut(Combatant actor, List<Combatant> party, TurnBudget turn)
        {
            var others = _all.Where(o => o != actor && o.IsAlive && _grid.IsOnGrid(o)).ToList();
            var nearestAny = others.OrderBy(o => o.IsDowned)
                                   .ThenBy(o => _grid.GetPosition(actor).DistanceTo(_grid.GetPosition(o))).FirstOrDefault();
            var atk = actor.CooldownAbilities.FirstOrDefault(a => !a.IsOnCooldown && !a.IsSelfUtility && !a.AllyTarget && a.Action == "Standard")
                   ?? actor.AtWills.FirstOrDefault(a => !a.IsSelfUtility && !a.AllyTarget && a.Action == "Standard");
            if (nearestAny == null || atk == null) return null;
            Count("Injury: attacks the nearest creature");
            _log.LogStatus($"    {actor.Name} lashes out at the nearest creature: {nearestAny.Name}");
            var mates = party.Where(p => p != nearestAny).ToList();
            return Engage(actor, atk, nearestAny, mates, others, turn,
                inReach => inReach.OrderBy(o => _grid.GetPosition(actor).DistanceTo(_grid.GetPosition(o))).FirstOrDefault());
        }

        // ── Human turn (player control pass 1): input and display only — every rule is the code above ──

        /// <summary>
        /// A PC's turn played by a human: the same start as PlayerTurn (injury saves, Stunned, Feared, zones to sustain),
        /// then the runner waits for HumanPlayer commands and carries each out until End Turn, the PC goes down or the
        /// encounter is decided.
        /// </summary>
        IEnumerator HumanTurn(Combatant actor, List<Combatant> enemies, List<Combatant> party)
        {
            var turn = NewTurn(actor);
            if (!InjuryTurnStart(actor, turn)) yield break;
            if (!TurnPrelude(actor, turn)) { foreach (var z in _zones.Where(z => z.Owner == actor).ToList()) EndZone(z, $"{actor.Name} can't take a Move Action"); yield break; }
            SustainZones(actor, turn);
            if (turn.AttackNearest && LashOut(actor, party, turn) is IEnumerator lash)
            {
                _log.LogStatus($"    ({actor.Name}'s injury takes the turn)");
                yield return Run(lash);
                yield break;
            }

            Human.BeginTurn(actor);
            int guard = 0;
            while (actor.IsAlive && !actor.IsDowned && party.Any(c => c.IsAlive) && enemies.Any(c => c.IsAlive) && guard++ < 200)
            {
                Human.Waiting = true;
                Human.NotifyChanged();
                PlayerCommand cmd;
                while ((cmd = Human.Next(this, actor)) == null) yield return null;   // the player is thinking
                Human.Waiting = false;
                if (cmd.Kind == CommandKind.EndTurn) break;
                yield return Run(HumanCommand(actor, cmd, enemies, party, turn));
                foreach (var c in _all) { _log.UpdateCombatant(c); Visual?.UpdateToken(c); }
            }
            Human.EndTurn(actor);
        }

        /// <summary>Carry out one command. Anything not allowed right now is logged and spends nothing.</summary>
        IEnumerator HumanCommand(Combatant actor, PlayerCommand cmd, List<Combatant> enemies, List<Combatant> party, TurnBudget turn)
        {
            var here = _grid.GetPosition(actor);
            switch (cmd.Kind)
            {
                case CommandKind.Stand:
                    if (!actor.HasCondition("Prone") || !StandUp(actor, turn)) _log.LogStatus($"    ({actor.Name} can't stand now)");
                    break;

                case CommandKind.Move:
                {
                    if (!MoveOptions(actor).ContainsKey(cmd.Cell)) { _log.LogStatus($"    ({actor.Name} can't move to {cmd.Cell})"); break; }
                    turn.SpendMove();
                    var path = _grid.MoveToward(actor, cmd.Cell, actor.EffectiveSpeed, 0, OAHook(actor), doors: SimpleLeft);
                    _log.LogStatus(path.Count > 0 ? $"    {actor.Name} moves {path.Count} space(s) to {_grid.GetPosition(actor)}" +
                                                    (actor.HasCondition("Slowed") ? " (Slowed)" : "")
                                                  : $"    {actor.Name} doesn't get anywhere");
                    ShowMove(actor, path);
                    yield return Wait(ActionDelay * 0.5f);
                    break;
                }

                case CommandKind.Maneuver:
                {
                    if (!ManeuverOptions(actor).Contains(cmd.Cell)) { _log.LogStatus($"    ({actor.Name} can't make a Combat Maneuver to {cmd.Cell})"); break; }
                    turn.SpendMove();
                    _grid.Place(actor, cmd.Cell);   // a Combat Maneuver does not provoke (VoL §5)
                    _log.LogStatus($"    {actor.Name} makes a Combat Maneuver: 1 space to {cmd.Cell} (no opportunity attacks)");
                    ShowMove(actor, new List<GridPosition> { cmd.Cell });
                    break;
                }

                case CommandKind.Ability:
                {
                    var ab = cmd.Ability;
                    string why = ab == null ? "no ability" : WhyNot(actor, ab);
                    var target = cmd.Target;
                    bool areaShape = ab != null && (ab.BlastSize > 0 || ab.LineLength > 0);
                    if (why == null && areaShape)
                    {
                        // the player's squares: the roll is against the chosen target if the area holds it, else its first enemy
                        var inArea = (cmd.Area ?? new List<GridPosition>()).Select(_grid.GetOccupant)
                                     .Where(c => c != null && c.IsAlive && c.IsPlayerCharacter != actor.IsPlayerCharacter && _grid.HasLineOfSight(here, _grid.GetPosition(c))).ToList();
                        if (inArea.Count == 0) why = "no enemy in that area";
                        else if (target == null || !inArea.Contains(target)) target = inArea[0];
                    }
                    else if (why == null && !ab.IsSelfUtility && (target == null || !ValidTargets(actor, ab).Contains(target))) why = "not a valid target";
                    if (why != null) { _log.LogStatus($"    ({actor.Name} can't use {ab?.Name}: {why})"); break; }

                    if (ab.Action == "Standard") turn.SpendStandard();
                    else if (ab.Action == "Move") turn.SpendMove();
                    else { turn.SpendSimple(); if (actor.HasCondition("Dazed") && turn.Actions > 0) turn.Actions--; }   // Dazed: the Simple is its one action
                    _log.LogStatus($"    [{ab.Action.ToUpperInvariant()}] {actor.Name}: {ab.Name}{(target != null && target != actor ? $" -> {target.Name}" : "")}");

                    if (ab.AllyTarget) { UseAllyUtility(actor, ab, target); break; }
                    if (ab.IsSelfUtility) { yield return Run(ResolveAttack(actor, target ?? actor, ab, party, false)); break; }
                    // as Engage's attack: a ranged attack made while adjacent to an enemy provokes (VoL §5)
                    if (ab.ProvokesWhenAdjacent && !ProvokeOpportunityAttacks(actor, here, "attacks at range while adjacent")) break;
                    bool flanking = _grid.HasFlankingBonus(actor, target, party);
                    if (!ab.IsRanged && _grid.Map.HasTerrain && _grid.IsChokepoint(here) && Outnumbered(actor, party, enemies))
                        Count("Chokepoint: fights from it (by PCs)");
                    if (areaShape) _playerArea = cmd.Area;
                    if (ab.AreaBurst > 0) _playerCentre = true;
                    Visual?.HighlightAttack(target);
                    yield return Run(ResolveAttack(actor, target, ab, party, flanking));
                    yield return Wait(ActionDelay * 0.5f);
                    break;
                }

                case CommandKind.Defend:
                    if (!StandardLeft) { _log.LogStatus($"    ({actor.Name} has no Standard Action left to Defend)"); break; }
                    turn.SpendStandard();
                    UseDefend(actor);
                    break;

                case CommandKind.Defiance:
                    if (!StandardLeft || !actor.CanUseDefiance) { _log.LogStatus($"    ({actor.Name} can't use Defiance now{(actor.Rallies <= 0 ? ": no Rallies" : actor.Defiance.IsOnCooldown ? $": CD {actor.Defiance.CurrentCooldown}" : "")})"); break; }
                    turn.SpendStandard();
                    UseDefiance(actor);
                    break;

                case CommandKind.HeroicOpportunity:
                    if (!CanHeroic(actor)) { _log.LogStatus($"    ({actor.Name} can't spend a Heroic Opportunity now)"); break; }
                    actor.HeroicOpportunities--;
                    turn.Standard = true; turn.Actions++;   // an extra Standard Action this turn (VoL §9)
                    Count($"Heroic Opportunity: {actor.Name}");
                    _log.LogStatus($"  [HEROIC OPPORTUNITY] {actor.Name} takes an extra Standard Action ({actor.HeroicOpportunities} left)");
                    break;

                default:
                    _log.LogStatus($"    ({actor.Name}: '{cmd.Kind}' isn't available yet)");
                    break;
            }
            yield break;
        }

        /// <summary>Between encounters (VOL_RULES §5): each character may spend any number of Rallies at base value, no
        /// action — never automatic, so a human chooses; the AI's carry-over runs never spend them.</summary>
        IEnumerator HumanRest(List<Combatant> party)
        {
            Resting = party.Where(p => p.IsAlive).ToList();
            Human.BeginRest(Resting);
            for (int guard = 0; guard < 200; guard++)
            {
                Human.Waiting = true;
                Human.NotifyChanged();
                PlayerCommand cmd;
                while ((cmd = Human.Next(this, null)) == null) yield return null;
                Human.Waiting = false;
                if (cmd.Kind == CommandKind.EndRest) break;
                var c = cmd.Target;
                if (cmd.Kind != CommandKind.Rally || c == null || !Resting.Contains(c) || c.Rallies <= 0 || c.CurrentPD >= c.MaxPD)
                { _log.LogStatus($"    ({c?.Name ?? "nobody"} can't spend a Rally now)"); continue; }
                bool wasDowned = c.IsDowned;
                SpendRally(c);
                int healed = Mathf.Min(c.RallyValue, c.MaxPD - c.CurrentPD);
                c.CurrentPD += healed;
                _log.LogRally(c.Name, healed);
                _log.LogStatus($"    ({c.Name}: {c.Rallies} Rallies left; between encounters, no action)");
                if (wasDowned && !c.IsDowned) ClearUntilConscious(c);
                _log.UpdateCombatant(c);
            }
            Resting = null;
            Human.EndRest();
        }

        // ── What the player-control UI may ask (read-only) ──

        /// <summary>The party while it may spend Rallies between encounters (null otherwise).</summary>
        public List<Combatant> Resting { get; private set; }

        /// <summary>A Heroic Opportunity (VoL §9) buys an extra Standard Action: once the turn's Standard is spent, and not
        /// while Stunned or Dazed (as the AI's use).</summary>
        public bool CanHeroic(Combatant a) => _turn != null && a.HeroicOpportunities > 0 && !_turn.Standard &&
                                              !a.HasCondition("Stunned") && !a.HasCondition("Dazed") && a.IsAlive && !a.IsDowned;

        /// <summary>Closed doors the actor can open by stepping in (terrain pass 2: entering it with the Simple Action, here
        /// with the Move Action too): orthogonally adjacent, not Prone, both actions left.</summary>
        public List<GridPosition> DoorOptions(Combatant actor)
        {
            var none = new List<GridPosition>();
            if (_grid == null || !MoveLeft || !SimpleLeft || !actor.CanMove || actor.EffectiveSpeed < 1 || actor.HasCondition("Prone") ||
                !_grid.TryGetPosition(actor, out var here) || _turn.FearedOf != null) return none;
            return here.Neighbours().Where(n => _grid.IsInBounds(n) && _grid.TerrainAt(n) == Terrain.Door && _grid.Map.CanStep(here, n)).ToList();
        }

        /// <summary>Squares the actor can walk to with its Move Action, with the cost (VoL §5: difficult terrain 2; through
        /// allies, never ending on one; a closed door only with the Simple Action to open it). Feared: none closer to the
        /// creature it fears. Prone: none (stand first).</summary>
        public Dictionary<GridPosition, int> MoveOptions(Combatant actor)
        {
            var none = new Dictionary<GridPosition, int>();
            if (_grid == null || _turn == null || !_turn.CanUseMove || !actor.CanMove || actor.HasCondition("Prone") || !_grid.TryGetPosition(actor, out var here))
                return none;
            var opts = _grid.ReachableWithin(actor, actor.EffectiveSpeed, doors: SimpleLeft);
            opts.Remove(here);
            if (_turn.FearedOf != null && _grid.TryGetPosition(_turn.FearedOf, out var fp))
                foreach (var c in opts.Keys.ToList()) if (c.DistanceTo(fp) < here.DistanceTo(fp)) opts.Remove(c);
            return opts;
        }

        /// <summary>Squares for a 1-space Combat Maneuver (VoL §5, a Move Action, no Opportunity Attacks): an adjacent empty
        /// square the actor could step into this move (not a door or pit; difficult terrain needs Speed 2).</summary>
        public List<GridPosition> ManeuverOptions(Combatant actor)
        {
            var none = new List<GridPosition>();
            if (_grid == null || _turn == null || !_turn.CanUseMove || !actor.CanMove || actor.HasCondition("Prone") || !_grid.TryGetPosition(actor, out var here))
                return none;
            var fp = _turn.FearedOf != null && _grid.TryGetPosition(_turn.FearedOf, out var f) ? f : (GridPosition?)null;
            return here.Neighbours().Where(n => _grid.CanStep(here, n) && _grid.TerrainAt(n) != Terrain.Door &&
                                                _grid.MoveCost(n) <= actor.EffectiveSpeed &&
                                                (fp == null || n.DistanceTo(fp.Value) >= here.DistanceTo(fp.Value))).ToList();
        }

        /// <summary>The attack roll a human would make (hover preview): the stat and defense the roll would use, and every
        /// modifier ResolveAttack applies — Combat Superiority, conditions, injuries (not used up by looking), Engaged, a To-Hit
        /// Bonus, Concealment, Cover. Before any re-roll. Keep in step with ResolveAttack.</summary>
        public AttackPreview PreviewAttack(Combatant attacker, Combatant target, CombatAbility ability, List<GridPosition> areaCells = null)
        {
            var p = new AttackPreview();
            if (_grid == null || !_grid.IsOnGrid(attacker) || !_grid.IsOnGrid(target)) return p;
            var allies = _all.Where(c => c.IsAlive && c.IsPlayerCharacter == attacker.IsPlayerCharacter).ToList();
            var area = areaCells?.Select(_grid.GetOccupant).Where(c => c != null).ToList();
            p.Stat = ability.AttackStat;
            if (!string.IsNullOrEmpty(ability.AttackStat2))
                p.Stat = GetStat(attacker, ability.AttackStat) >= GetStat(attacker, ability.AttackStat2) ? ability.AttackStat : ability.AttackStat2;
            p.DefName = ability.TargetDefense;
            if (!string.IsNullOrEmpty(ability.TargetDefense2))
                p.DefName = GetDefense(target, ability.TargetDefense, attacker) <= GetDefense(target, ability.TargetDefense2, attacker) ? ability.TargetDefense : ability.TargetDefense2;
            p.Attack  = attacker.IsPlayerCharacter ? GetStat(attacker, p.Stat)
                                                   : MonsterMath.AttackBonus(attacker.Level, attacker.Role, p.DefName, ability.IsRanged, ability.MultiTarget);
            p.Defense = GetDefense(target, p.DefName, attacker);
            void Mod(string label, int v) { if (v != 0) p.Mods.Add((label, v)); }
            string cs = _grid.HasFlankingBonus(attacker, target, allies) ? "flanking" : target.CombatSuperiorityReason;
            if (cs != null) Mod($"CS: {cs}", 2);
            Mod("conditions", attacker.AttackPenalty);
            var why = new List<string>();
            Mod("injury", InjuryAttackMod(attacker, target, ability, p.Stat, why, consume: false));
            var engagedBy = EngagedBy(attacker);
            if (engagedBy != null && !AttackIncludes(attacker, target, ability, area, engagedBy)) Mod($"Engaged by {engagedBy.Name}", -2);
            var focus = attacker.GetCondition("To-Hit Bonus");
            if (focus != null && focus.Source == target) Mod("To-Hit Bonus", focus.Value);
            bool areaAtk = ability.BurstRadius > 0 || ability.BlastSize > 0 || ability.LineLength > 0 || ability.AreaBurst > 0 || ability.Kind == AttackKind.Close;
            var aPos = _grid.GetPosition(attacker); var tPos = _grid.GetPosition(target);
            int conceal = areaAtk ? 0 : -Mathf.Max(target.GetCondition("Concealment")?.Value ?? 0, _grid.TerrainConcealment(aPos, tPos));
            Mod("Concealment", conceal);
            int cover = ability.AreaBurst > 0 ? 0
                : -_grid.CoverPenalty(aPos, tPos, c => c.IsAlive && c != target && c != attacker && c.IsPlayerCharacter != attacker.IsPlayerCharacter);
            Mod(cover <= -5 ? "Superior Cover" : "Cover", cover);
            p.Bonus = p.Mods.Sum(m => m.value);
            p.Need  = p.Defense - p.Attack - p.Bonus;                 // the d20 must show this or more
            p.ChancePct = Mathf.Clamp((21 - p.Need) * 5, 0, 100);   // a natural 20 is not special (VoL §3)
            return p;
        }

        /// <summary>The route a Move to `cell` would walk (path preview).</summary>
        public List<GridPosition> RouteFor(Combatant actor, GridPosition cell) => _grid?.PlanRoute(actor, cell, SimpleLeft) ?? new List<GridPosition>();

        /// <summary>The grid of the encounter being fought (null between encounters).</summary>
        public CombatGrid Grid => _grid;
        /// <summary>Everyone in the current encounter.</summary>
        public IReadOnlyList<Combatant> Everyone => _all;
        /// <summary>The PC whose turn the human is playing, or null.</summary>
        public Combatant HumanActor => Human != null && Human.Waiting && _actor != null && _actor.IsPlayerCharacter ? _actor : null;
        public int Round => _round;

        /// <summary>What is left of the acting creature's turn (VoL §5). Simple: once per round; a Dazed creature's one action
        /// may be the Simple (as OpenDoor reads it).</summary>
        public bool StandardLeft => _turn != null && _turn.CanUseStandard;
        public bool MoveLeft     => _turn != null && _turn.CanUseMove;
        public bool SimpleLeft   => _turn != null && _actor != null && _turn.Simple && !(_turn.Actions <= 0 && _actor.HasCondition("Dazed"));
        public int  ActionsLeft  => _turn?.Actions ?? 0;

        /// <summary>The PC's abilities in sheet order (at-wills, then cooldown powers).</summary>
        public List<CombatAbility> AbilitiesOf(Combatant c) => c.AtWills.Concat(c.CooldownAbilities).Distinct().ToList();

        /// <summary>Why `ab` can't be used now (null = it can): cooldown, the action it needs is spent, nobody to use it on.</summary>
        public string WhyNot(Combatant actor, CombatAbility ab)
        {
            if (ab.Sustaining) return "sustaining";
            if (ab.IsOnCooldown) return $"CD {ab.CurrentCooldown}";
            switch (ab.Action)
            {
                case "Standard": if (!StandardLeft) return "Standard spent"; break;
                case "Move":     if (!MoveLeft) return "Move spent"; break;
                case "Simple":   if (!SimpleLeft) return "Simple spent"; break;
                default:         return "automatic";
            }
            if (!ab.IsSelfUtility && ValidTargets(actor, ab).Count == 0) return "no target in reach";
            return null;
        }

        /// <summary>Who `ab` may be used on from where the actor stands: in reach and line of sight (InReach) for attacks,
        /// Downed foes included; allies within reach for an ally ability; the user for a self utility. Blast / Line: foes
        /// close enough for some placement to hold them (the squares are chosen in the UI).</summary>
        public List<Combatant> ValidTargets(Combatant actor, CombatAbility ab)
        {
            var none = new List<Combatant>();
            if (_grid == null || !_grid.TryGetPosition(actor, out var at)) return none;
            if (ab.IsSelfUtility) return new List<Combatant> { actor };
            var live = _all.Where(c => c.IsAlive && _grid.IsOnGrid(c)).ToList();
            if (ab.AllyTarget)
                return live.Where(p => p.IsPlayerCharacter == actor.IsPlayerCharacter && (p == actor || InReach(actor, p, ab.Reach))).ToList();
            var foes = live.Where(c => c.IsPlayerCharacter != actor.IsPlayerCharacter).ToList();
            if (ab.BurstRadius > 0) return _grid.GetCloseBurst(actor, ab.BurstRadius).Where(foes.Contains).ToList();
            if (ab.BlastSize > 0 || ab.LineLength > 0)
            {
                int n = ab.BlastSize > 0 ? ab.BlastSize : ab.LineLength;
                return foes.Where(f => _grid.GetPosition(f).DistanceTo(at) <= n && _grid.HasLineOfSight(at, _grid.GetPosition(f))).ToList();
            }
            int reach = ReachOf(actor, ab);
            return foes.Where(f => InReach(actor, f, reach)).ToList();
        }

        // ── Enemy Turn ────────────────────────────────────────────────────────

        IEnumerator EnemyTurn(Combatant actor, List<Combatant> party,
                               List<Combatant> enemies)
        {
            var turn = NewTurn(actor);
            if (!TurnPrelude(actor, turn)) yield break;

            // AI behaviour: the EnemyDef's, stored on the Combatant when it was built (BuildEnemy)
            string behaviourKey = actor.AIBehaviour ?? "Aggressive";
            var ai = AIBehaviourRegistry.Get(behaviourKey);

            // Downed PCs are legal targets (RULES_GAP X.8), but the AI leaves them alone while a standing
            // PC is within reach this turn (MonsterTargets — the sim's tactics, not a rule)
            // Left for Dead / Exaggerated wound: those Downed PCs are ignored (Injury Table)
            var liveParty = party.Where(p=>p.IsAlive && !Ignores(actor, p)).ToList();
            if (!liveParty.Any())
            {
                if (party.Any(p => p.IsAlive)) { Count("Injury: Downed PC ignored"); _log.LogStatus($"  {actor.Name}: nothing it will attack (Left for Dead / Exaggerated wound)"); }
                yield break;
            }
            var targets = MonsterTargets(actor, liveParty);

            var decision = ai.Decide(actor, _grid, targets,
                enemies.Where(e=>e.IsAlive&&e!=actor).ToList());

            // Easy Prey / Finish It: it spends this action attacking that PC (Injury Table rows 10–11)
            bool forced = false;
            if (actor.ForcedTarget != null)
            {
                var ft = actor.ForcedTarget;
                actor.ForcedTarget = null;
                var fab = AIUtil.BestAbility(actor);
                if (ft.IsAlive && ft.IsDowned && _grid.IsOnGrid(ft) && !Ignores(actor, ft) && fab != null)
                {
                    forced = true;
                    Count("Injury: forced attack (Easy Prey / Finish It)");
                    decision = AIDecision.MakeAttack(ft, fab, $"Easy Prey / Finish It — spends its action attacking {ft.Name}");
                }
            }

            // Feared: it already fled; it may still attack from where it stands, never moving closer
            if (turn.FearedOf != null && decision.Action != AIDecision.ActionType.Attack)
                decision = AIDecision.MakeAttack(_grid.GetNearest(actor, targets),
                    AIUtil.BestAbility(actor), "Feared — attacks from where it stands if it can");

            _log.LogStatus($"  [{behaviourKey}] {actor.Name}: {decision.Reasoning}");

            var allies = enemies.Where(e=>e.IsAlive&&e!=actor).ToList();

            // Monster Defiance when Wounded: its Standard Action this turn; extra tier attacks still follow
            if (!forced && actor.IsBloodied && actor.CanUseMonsterDefiance && turn.CanUseStandard)
            {
                turn.SpendStandard();
                UseMonsterDefiance(actor);
                decision = AIDecision.MakeWait("used Defiance");
            }

            switch (decision.Action)
            {
                case AIDecision.ActionType.Attack:
                    if (decision.Target != null && decision.Ability != null)
                        yield return Run(Engage(actor, decision.Ability, decision.Target, allies, party, turn,
                            inReach => inReach.Where(p => !Ignores(actor, p))
                                              .OrderBy(p => p.IsDowned)   // standing first (sim tactics)
                                              .ThenBy(p => _grid.GetPosition(actor).DistanceTo(_grid.GetPosition(p)))
                                              .FirstOrDefault()));
                    break;

                case AIDecision.ActionType.Move:
                case AIDecision.ActionType.Retreat:
                    if (actor.HasCondition("Prone")) StandUp(actor, turn);
                    if (!turn.CanUseMove || !actor.CanMove || turn.FearedOf != null) break;
                    turn.SpendMove();
                    var movePath = _grid.MoveToward(actor, decision.MoveDestination,
                                                     actor.EffectiveSpeed, decision.StopAtRange, OAHook(actor));
                    if (movePath.Count > 0)
                    {
                        ShowMove(actor, movePath);
                        _log.LogStatus($"    {actor.Name} moves {movePath.Count} spaces");
                    }
                    break;

                case AIDecision.ActionType.Wait:
                    _log.LogStatus($"    {actor.Name} waits.");
                    break;
            }

            // Elite 2 / Prime 3 attacks per round (VoL §2): the extra attacks come after its action,
            // from where it stands, against the nearest foe in reach. Not while Dazed (one action).
            int attacks = MonsterMath.AttacksPerRound(actor.Tier);
            for (int i = 1; i < attacks; i++)
            {
                if (!actor.IsAlive || actor.IsDowned || actor.HasCondition("Stunned") || actor.HasCondition("Dazed")) break;
                var ability = AIUtil.BestAbility(actor);
                if (ability == null) break;
                var foe = party.Where(p => p.IsAlive && !Ignores(actor, p) && InReach(actor, p, ability.Reach))
                               .OrderBy(p => p.IsDowned)   // a standing PC in reach before a Downed one (sim tactics)
                               .ThenBy(p => _grid.GetPosition(actor).DistanceTo(_grid.GetPosition(p))).FirstOrDefault();
                if (foe == null) { _log.LogStatus($"    [{actor.Tier}] {actor.Name}: no target in reach for attack {i + 1}"); break; }
                _log.LogStatus($"    [{actor.Tier}] {actor.Name} attack {i + 1} of {attacks}: {ability.Name}");
                if (ability.ProvokesWhenAdjacent &&
                    !ProvokeOpportunityAttacks(actor, _grid.GetPosition(actor), "attacks at range while adjacent"))
                    break;
                bool flanking = _grid.HasFlankingBonus(actor, foe, allies);
                Visual?.HighlightAttack(foe);
                yield return Run(ResolveAttack(actor, foe, ability, allies, flanking));
            }
        }

        /// <summary>
        /// THE SIM'S CHOICE, NOT A RULE: who a monster considers attacking this turn. Hitting a Downed PC is
        /// legal (and always crits), but a monster spends no attack on one while a standing PC is within
        /// reach this turn (grid distance ≤ Speed + reach of its chosen ability). It attacks the Downed only
        /// when no standing PC is reachable, or when none is left standing — killing them ends the fight.
        /// </summary>
        List<Combatant> MonsterTargets(Combatant actor, List<Combatant> liveParty)
        {
            var standing = liveParty.Where(p => !p.IsDowned && _grid.IsOnGrid(p)).ToList();
            if (standing.Count == 0 || !_grid.TryGetPosition(actor, out var at)) return liveParty;
            int reach = (AIUtil.BestAbility(actor)?.Reach ?? 1) + actor.EffectiveSpeed;
            return standing.Any(p => at.DistanceTo(_grid.GetPosition(p)) <= reach) ? standing : liveParty;
        }

        // ── Attack Resolution ─────────────────────────────────────────────────

        IEnumerator ResolveAttack(Combatant attacker, Combatant target,
                                   CombatAbility ability, List<Combatant> allies,
                                   bool hasFlanking = false)
        {
            _lastHit = false;
            bool charging = _charging; _charging = false;   // only this attack, not an OA or trigger it sets off
            var chosenArea = _playerArea; _playerArea = null;           // a human chose the Blast / Line squares
            bool chosenCentre = _playerCentre; _playerCentre = false;   // a human chose the Area Burst's centre (the target)
            if (!ability.IsSelfUtility && !_noRepeat) RecordUse(attacker, ability);
            // Self-utility abilities (Unstoppable, Fold Space, etc.) — no attack roll
            if (ability.IsSelfUtility)
            {
                yield return Run(ApplySelfUtility(attacker, ability));
                yield break;
            }

            // N free attacks with another ability against one target (Crush: 2 Claws); all hit → the bonus damage
            if (ability.AttacksWith != null)
            {
                int hits = 0, made = 0;
                bool outer = _noRepeat;
                for (int i = 0; i < ability.AttackCount && target.IsAlive && !target.IsDowned; i++)
                {
                    _log.LogStatus($"    [{ability.Name}] free attack {i + 1} of {ability.AttackCount}: {ability.AttacksWith.Name}");
                    _noRepeat = true;   // the sub-attacks don't make their own repeat (RULES_GAP: RULING NEEDED)
                    yield return Run(ResolveAttack(attacker, target, ability.AttacksWith, allies, hasFlanking));
                    _noRepeat = outer;
                    made++;
                    if (_lastHit) hits++;
                }
                if (hits == ability.AttackCount && target.IsAlive)
                {
                    int extra = RollDie(ability.BonusIfAllHitDice) + (string.IsNullOrEmpty(ability.BonusIfAllHitStat) ? 0 : GetStat(attacker, ability.BonusIfAllHitStat));
                    if (attacker.HasCondition("Weakened")) extra /= 2;
                    _log.LogStatus($"    [{ability.Name}] all {hits} hit: +{extra} dmg");
                    ApplyDamage(target, extra, ability.AttacksWith.DamageTypeFor(attacker), false, attacker, ability.Name, true);
                }
                else _log.LogStatus($"    [{ability.Name}] {hits} of {made} hit: no bonus damage");
                ability.Use();
                yield break;
            }

            // Close Blast / Line (pass 8a): the AI places it where it catches the most enemies (ties: the
            // chosen target's). One attack roll, against the target if the area holds it, else against the
            // first enemy in it; on a hit every enemy in the area takes the hit (as a burst does).
            List<Combatant> area = null;
            if (ability.BlastSize > 0 || ability.LineLength > 0)
            {
                bool Foe(Combatant c) => c.IsAlive && c != attacker && (ability.HitsAllies || c.IsPlayerCharacter != attacker.IsPlayerCharacter) && !Ignores(attacker, c);
                var cells = chosenArea ?? (ability.BlastSize > 0 ? _grid.BestBlast(attacker, ability.BlastSize, Foe, target)
                                                                 : _grid.BestLine (attacker, ability.LineLength, Foe, target));
                var o0 = _grid.GetPosition(attacker);
                area = cells.Select(_grid.GetOccupant).Where(c => c != null && Foe(c) && _grid.HasLineOfSight(o0, _grid.GetPosition(c))).ToList();
                if (area.Count > 0 && !area.Contains(target)) target = area[0];
                area.Remove(target); area.Insert(0, target);
                string shape = ability.BlastSize > 0 ? $"BLAST {ability.BlastSize}" : $"LINE {ability.LineLength}";
                _log.LogStatus(cells.Count > 0
                    ? $"    [{shape}] {cells[0]}..{cells[cells.Count - 1]}: {string.Join(", ", area.Select(c => c.Name))}"
                    : $"    [{shape}] no room for it");
            }

            // Area Burst N within range (Black Hole): the AI centres it on an enemy within reach, the one whose burst holds the
            // most enemies (ties: the chosen target). The attack roll is against the creature in the centre.
            GridPosition? centre = null;
            if (ability.AreaBurst > 0)
            {
                bool Foe(Combatant c) => c.IsAlive && c.IsPlayerCharacter != attacker.IsPlayerCharacter && !Ignores(attacker, c);
                int reach = ReachOf(attacker, ability);
                var best = chosenCentre ? target
                         : _all.Where(c => Foe(c) && _grid.IsOnGrid(c) && InReach(attacker, c, reach))
                               .OrderByDescending(c => _grid.GetBurst(_grid.GetPosition(c), ability.AreaBurst).Count(Foe))
                               .ThenBy(c => c == target ? 0 : 1).FirstOrDefault() ?? target;
                target = best;
                centre = _grid.GetPosition(target);
                area = _grid.GetBurst(centre.Value, ability.AreaBurst).Where(Foe).ToList();
                area.Remove(target); area.Insert(0, target);
                _log.LogStatus($"    [AREA BURST {ability.AreaBurst}] centred on {target.Name} {centre.Value}: {string.Join(", ", area.Select(c => c.Name))}");
            }

            // Attacking ends DEFEND at once (VoL §5)
            if (attacker.HasCondition("Defending"))
            {
                attacker.Conditions.RemoveAll(c => c.Name == "Defending");
                _log.LogStatus($"    {attacker.Name} attacks: Defend ends");
            }

            // Immediate Interrupts triggered by this attack resolve first and can invalidate it (VoL §5)
            if (!RunInterrupts(target, attacker)) { ability.Use(); yield break; }

            // Pick best attack stat (synergy abilities have two options)
            string atkStat = ability.AttackStat;
            if (!string.IsNullOrEmpty(ability.AttackStat2))
                atkStat = GetStat(attacker, ability.AttackStat) >= GetStat(attacker, ability.AttackStat2)
                    ? ability.AttackStat : ability.AttackStat2;

            // Pick weakest target defense
            string defName = ability.TargetDefense;
            if (!string.IsNullOrEmpty(ability.TargetDefense2))
                defName = GetDefense(target, ability.TargetDefense, attacker) <= GetDefense(target, ability.TargetDefense2, attacker)
                    ? ability.TargetDefense : ability.TargetDefense2;

            int d20     = Random.Range(1, 21);
            // PCs: the attribute. Monsters: the §2 attack row for the defense targeted (MonsterMath).
            int atkVal  = attacker.IsPlayerCharacter
                ? GetStat(attacker, atkStat)
                : MonsterMath.AttackBonus(attacker.Level, attacker.Role, defName, ability.IsRanged, ability.MultiTarget);
            int def     = GetDefense(target, defName, attacker);
            // Combat Superiority = +2 to hit, from flanking or a condition on the target; never both (VoL §3)
            string cs   = hasFlanking ? "flanking" : target.CombatSuperiorityReason;
            int penalty = attacker.AttackPenalty;
            var injWhy  = new List<string>();
            int injMod  = InjuryAttackMod(attacker, target, ability, atkStat, injWhy);   // Injury Table rows and boons
            // Engaged (VoL §7): −2 to hit on an attack that does not include the creature that Engages you
            var engagedBy = EngagedBy(attacker);
            int engPen  = engagedBy != null && !AttackIncludes(attacker, target, ability, area, engagedBy) ? -2 : 0;
            // "+N to hit against the same target until the end of your next turn" (Punch); stacks with CS
            var focus   = attacker.GetCondition("To-Hit Bonus");
            int focusB  = focus != null && focus.Source == target ? focus.Value : 0;
            // Concealment (VoL_Conditions, RULED 2026-09-03): −N to melee and ranged attacks against the creature; areas ignore it
            bool areaAtk = ability.BurstRadius > 0 || ability.BlastSize > 0 || ability.LineLength > 0 || ability.AreaBurst > 0 || ability.Kind == AttackKind.Close;
            // Terrain (pass 1): the target's square — Lightly Obscured −2, Heavily −2 adjacent / −5 at range. Partial/Total don't
            // add: the worse of the condition (Stalk) and the square applies.
            var aPos = _grid.GetPosition(attacker); var tPos = _grid.GetPosition(target);
            int condConceal = target.GetCondition("Concealment")?.Value ?? 0;
            int terConceal  = _grid.IsOnGrid(attacker) && _grid.IsOnGrid(target) ? _grid.TerrainConcealment(aPos, tPos) : 0;
            int conceal = areaAtk ? 0 : -Mathf.Max(condConceal, terConceal);
            // Cover (VoL_Conditions, RULED 2026-09-03): corner lines from the attacker's square, blocked by Walls, Obstacles,
            // the attacker's enemies, and low cover next to the target. Not for an area burst: its origin is the target's square.
            int cover = ability.AreaBurst > 0 || !_grid.IsOnGrid(attacker) || !_grid.IsOnGrid(target) ? 0
                : -_grid.CoverPenalty(aPos, tPos, c => c.IsAlive && c != target && c != attacker && c.IsPlayerCharacter != attacker.IsPlayerCharacter);
            string bySide = attacker.IsPlayerCharacter ? "by PCs" : "by monsters";
            Count($"Attack rolls ({bySide})");
            if (cover != 0) Count($"Cover {cover} ({bySide})");
            if (conceal != 0) Count($"Concealment {conceal} {(terConceal >= condConceal ? _grid.TerrainAt(tPos).ToString() : "condition")} ({bySide})");
            int chargeB = charging ? 2 : 0;   // Charging: +2 to the attack roll (GDD §8.7)
            int bonus   = (cs != null ? 2 : 0) + penalty + injMod + engPen + focusB + conceal + cover + chargeB;   // no PC +1: no rule covers it (RULES_GAP X.1)
            int total   = d20 + atkVal + bonus;
            bool hit    = total >= def;

            if (cs != null) _log.LogStatus($"    [CS: {cs}] +2 to hit");
            if (penalty != 0) _log.LogStatus($"    [{string.Join(", ", attacker.Conditions.Where(c => c.Name is "Restrained" or "Prone" or "Blinded").Select(c => c.Name))}] {penalty} to hit");
            if (injMod != 0) _log.LogStatus($"    [INJURY] {injMod:+0;-0} to hit ({string.Join(", ", injWhy)})");
            if (engPen != 0) _log.LogStatus($"    [Engaged by {engagedBy.Name}] {engPen} to hit (the attack doesn't include {engagedBy.Name})");
            if (focusB != 0) _log.LogStatus($"    [To-Hit Bonus vs {target.Name}] +{focusB} to hit");
            // A missed attack roll: a free re-roll ability (Memory of the Extyn) re-rolls the d20 with its bonus die
            if (!hit && TryReroll(attacker, "Attack", def - (total - d20), out var rr))
            {
                _log.LogStatus($"    [{rr.ab.Name}] missed ({total} vs {def}): re-roll d20({rr.roll}) + {rr.ab.RerollBonusDice}({rr.die})");
                d20 = rr.roll; bonus += rr.die; total = d20 + atkVal + bonus; hit = total >= def;
            }
            if (conceal != 0) _log.LogStatus($"    [Concealment{(terConceal >= condConceal ? $": {_grid.TerrainAt(tPos)}" + (_grid.TerrainAt(tPos) == Terrain.HeavyObscured ? (aPos.DistanceTo(tPos) <= 1 ? ", adjacent" : ", at range") : "") : "")}] {conceal} to hit");
            if (cover != 0) _log.LogStatus($"    [{(cover <= -5 ? "Superior Cover" : "Cover")}] {cover} to hit (from {aPos} on {tPos})");
            if (chargeB != 0) _log.LogStatus($"    [CHARGE] +2 to hit");
            _lastHit = hit;
            if (_cur != null)
            {
                var st = StatsOf(attacker);
                st.Attacks++; if (hit) st.Hits++;
                if (!target.IsDowned) { st.AttacksVsStanding++; if (hit) st.HitsVsStanding++; }
            }

            // Minion fixed damage path
            if (attacker.IsMinion && ability.FixedDamage > 0)
            {
                if (hit)
                {
                    _log.LogHit(attacker.Name, target.Name, ability.Name,
                               d20, atkVal, bonus, total, def, defName, false);
                    if (target.IsMinion) { target.CurrentPD=0; target.Dead=true; _log.LogDeath(target.Name,true); _grid.Remove(target); }
                    else ApplyDamage(target, ability.FixedDamage, ability.DamageTypeFor(attacker), false, attacker, ability.Name, true);
                    FireTriggers(attacker, "OnHit", target);
                    FireTriggers(target, "OnHitBy", attacker);
                    if (ability.IsMeleeStrike) FireTriggers(target, "OnMeleeHit", attacker);
                }
                else
                    _log.LogMiss(attacker.Name, target.Name, ability.Name,
                                d20, atkVal, bonus, total, def, defName);
                yield break;
            }

            // Crit (VoL §3): resolve the hit first, then — on a hit only — roll the crit chance,
            // 5 % + floor((CUN × 2) ÷ 7). Every hit on a Helpless target crits. A natural 20 is not special.
            int critPct = CritChancePercent(attacker, ability);
            bool isCrit = hit && (target.IsHelpless || Random.Range(0, 100) < critPct);

            if (hit)
            {
                _log.LogHit(attacker.Name, target.Name, ability.Name,
                           d20, atkVal, bonus, total, def, defName, isCrit);

                // Area effect — hit all enemies in burst
                var targets = new List<Combatant> { target };
                if (ability.BurstRadius > 0)
                {
                    var burstTargets = _grid.GetCloseBurst(attacker, ability.BurstRadius)
                        .Where(c => c != target && c != attacker && c.IsAlive && !Ignores(attacker, c) &&
                               (ability.HitsAllies || c.IsPlayerCharacter != attacker.IsPlayerCharacter))
                        .ToList();
                    targets.AddRange(burstTargets);
                    if (burstTargets.Count > 0)
                        _log.LogStatus($"    [BURST {ability.BurstRadius}] Also hitting {burstTargets.Count} additional target(s)!" +
                                       (burstTargets.Any(c => c.IsPlayerCharacter == attacker.IsPlayerCharacter) ? " (allies too: all creatures in the burst)" : ""));
                }

                // Close Blast / Line / Area Burst: everyone the area holds (chosen before the roll)
                if (area != null && area.Count > 1)
                {
                    targets = area.ToList();
                    _log.LogStatus($"    [{(ability.BlastSize > 0 ? "BLAST" : ability.LineLength > 0 ? "LINE" : "AREA BURST")}] Also hitting {area.Count - 1} additional target(s)!");
                }

                // "One or two creatures" (MaxTargets): more enemies within the ability's reach
                if (ability.MaxTargets > 1)
                {
                    var more = _grid.GetWithin(attacker, ReachOf(attacker, ability))
                        .Where(c => c != target && c.IsAlive && c.IsPlayerCharacter != attacker.IsPlayerCharacter && !Ignores(attacker, c))
                        .Take(ability.MaxTargets - 1).ToList();
                    foreach (var m in more)
                    {
                        targets.Add(m);
                        _log.LogStatus($"    [{ability.MaxTargets} TARGETS] Also hitting {m.Name}!");
                    }
                }

                // Apply damage + effects to all targets
                foreach (var t in targets)
                {
                    if (!t.IsAlive) continue;
                    // Alternate Dimensional Knowledge: the passive Vulnerable lands before this attack's damage (VOL_RULES §12)
                    if (attacker.VulnerableOnHit > 0) PassiveVulnerable(attacker, t);

                    // "You gain PD; the target loses the amount you gained" (Entropic Leach, VOL_RULES §12): Rally value + dice + stat
                    if (ability.DamageEqualsGain && t == target)
                    {
                        int gain = 0;
                        if (ability.GrantsRally && attacker.Rallies > 0) { SpendRally(attacker); gain += attacker.RallyValue; }
                        gain += RollDie(ability.SelfGainDice) + (string.IsNullOrEmpty(ability.SelfGainStat) ? 0 : GetStat(attacker, ability.SelfGainStat));
                        attacker.CurrentPD = Mathf.Min(attacker.CurrentPD + gain, attacker.MaxPD);
                        _log.LogStatus($"    {attacker.Name} gains {gain} PD ({ability.Name}; {attacker.Rallies} Rallies left); {t.Name} loses as much");
                        _log.UpdateCombatant(attacker);
                        int ld = attacker.HasCondition("Weakened") ? gain / 2 : gain;
                        ApplyDamage(t, ld, ability.DamageType, false, attacker, ability.Name, true);
                    }
                    if (ability.HasDamageLine && (!ability.DamageCentreOnly || t == target))
                    {
                    // A crit deals the maximum possible damage: every die at max, plus modifiers
                    int dmg = RollDamage(attacker, ability, max: isCrit && t == target);
                    if (charging && t == target && !string.IsNullOrEmpty(attacker.ChargeBonusDice))
                    {
                        int cb = isCrit ? Dice.Max(attacker.ChargeBonusDice) : RollDie(attacker.ChargeBonusDice);
                        _log.LogStatus($"    [CHARGE] +{attacker.ChargeBonusDice} = {cb} dmg (passive)");
                        dmg += cb;
                    }
                    if (attacker.HasCondition("Weakened"))      // Weakened deals half damage (VoL §7)
                    {
                        _log.LogStatus($"    [Weakened] {attacker.Name} deals half: {dmg} -> {dmg / 2}");
                        dmg /= 2;
                    }
                    ApplyDamage(t, dmg, ability.DamageTypeFor(attacker), isCrit && t == target, attacker, ability.Name, true);
                    }   // no damage line: zero damage, effects only (VoL §12)

                    if (charging && t == target && !string.IsNullOrEmpty(attacker.ChargeCondition) && t.IsAlive)
                    {
                        var cc = ApplyCondition(t, attacker.ChargeCondition, ConditionEnd.SaveEnds, attacker);
                        _log.LogCondition(t.Name, cc + EndText(cc) + " — charge passive");
                    }

                    if (!string.IsNullOrEmpty(ability.ConditionApplied) && t.IsAlive && ability.ConditionNeedsCS && cs == null)
                        _log.LogStatus($"    no Combat Superiority against {t.Name}: no {ability.ConditionApplied}");
                    else if (!string.IsNullOrEmpty(ability.ConditionApplied) && t.IsAlive)
                    {
                        // Magnitude: ceil(stat ÷ divisor) (Darkness of the Void: ceil(INT ÷ 3), VOL_RULES §12)
                        int condValue = string.IsNullOrEmpty(ability.ConditionValueStat) ? 0
                            : (GetStat(attacker, ability.ConditionValueStat) + ability.ConditionValueDivisor - 1) / ability.ConditionValueDivisor;
                        var applied = string.IsNullOrEmpty(ability.ConditionEndsDef)
                            ? ApplyCondition(t, ability.ConditionApplied, ability.ConditionEnds, attacker, condValue)
                            : ApplyConditionDef(t, ability.ConditionApplied, ability.ConditionEndsDef, attacker, condValue);
                        if (ability.ConditionCascade != null && applied.Ends == ConditionEnd.SaveEnds)
                            applied.Cascade = ability.ConditionCascade.ToList();
                        _log.LogCondition(t.Name, applied + EndText(applied) +
                                          (applied.Cascade != null ? $"; on a save: {string.Join(" → ", applied.Cascade)} → ends" : ""));
                    }

                    if ((!string.IsNullOrEmpty(ability.OngoingDamageStat) || ability.OngoingDamageFlat > 0) && t.IsAlive)
                    {
                        int ongoingAmt = !string.IsNullOrEmpty(ability.OngoingDamageStat)
                            ? GetStat(attacker, ability.OngoingDamageStat) : ability.OngoingDamageFlat;
                        // No type stated (Physician's Strike: "ongoing [CUN] dmg"): untyped — never resisted (VoL §4)
                        string ot = ability.OngoingWeaponType ? ability.DamageTypeFor(attacker)   // the weapon's type (VOL_RULES §12)
                                  : string.IsNullOrEmpty(ability.OngoingDamageType) ? Untyped : ability.OngoingDamageType;
                        _log.LogStatus($"    {t.Name} gains ongoing {ongoingAmt} {ot} dmg (save ends).");
                        ApplyCondition(t, $"Ongoing {ot}", ConditionEnd.SaveEnds, attacker, ongoingAmt);
                    }

                    if (ability.VulnerabilityAmount > 0 && t.IsAlive)
                    {
                        // Vulnerable N [type] on hit; one per type, highest wins (VoL §4); save ends (§3)
                        string vt = string.IsNullOrEmpty(ability.VulnerabilityType) ? DamageMath.All : ability.VulnerabilityType;
                        var applied = ApplyCondition(t, $"Vulnerable {vt}", ConditionEnd.SaveEnds, attacker, ability.VulnerabilityAmount);
                        _log.LogCondition(t.Name, $"Vulnerable {applied.Value} {vt}{EndText(applied)}");
                    }

                    if (!string.IsNullOrEmpty(ability.ForcedMovement) && t.IsAlive)
                        ForcedMovement(attacker, t, ability.ForcedMovement, ability.Name, centre);
                    else if (t.IsAlive && !t.IsDowned)
                    {
                        // "While on cooldown, you may push any target hit by an attack N" (Expertise): the AI always pushes
                        var pusher = attacker.CooldownAbilities.FirstOrDefault(a => a.PushOnHitWhileOnCooldown > 0 && a.IsOnCooldown && a != ability);
                        if (pusher != null)
                        {
                            _log.LogStatus($"    [{pusher.Name}] {attacker.Name} pushes {t.Name} (on cooldown)");
                            ForcedMovement(attacker, t, $"Push{pusher.PushOnHitWhileOnCooldown}", pusher.Name);
                        }
                    }
                }

                // Triggers on the hit resolve after it (VoL §5): the attacker's own (Rally the Swarm),
                // then each creature struck by a melee attack (Corrosive Shell)
                FireTriggers(attacker, "OnHit", target);
                foreach (var t in targets) FireTriggers(t, "OnHitBy", attacker);   // "When hit" (Alert Pheromone)
                if (ability.IsMeleeStrike)
                    foreach (var t in targets) FireTriggers(t, "OnMeleeHit", attacker);

                // Self effects on hit
                if (!string.IsNullOrEmpty(ability.SelfHealStat))
                {
                    int healAmt = GetStat(attacker, ability.SelfHealStat);
                    attacker.CurrentPD = Mathf.Min(attacker.CurrentPD + healAmt, attacker.MaxPD);
                    _log.LogStatus($"    {attacker.Name} heals {healAmt} PD from {ability.Name}.");
                    _log.UpdateCombatant(attacker);
                }

                if (!string.IsNullOrEmpty(ability.ShieldingStat))
                {
                    int shieldAmt = GetStat(attacker, ability.ShieldingStat) + RollDie("2d6");
                    // Shielding doesn't stack — highest wins (VoL §4)
                    if (attacker.GainShielding(shieldAmt))
                    {
                        _log.LogStatus($"    {attacker.Name} gains {shieldAmt} Shielding.");
                        _log.UpdateCombatant(attacker);
                    }
                }

                if (ability.GrantsRally && !ability.DamageEqualsGain && attacker.Rallies > 0)
                {
                    SpendRally(attacker);
                    int h = attacker.RallyValue;
                    attacker.CurrentPD = Mathf.Min(attacker.CurrentPD + h, attacker.MaxPD);
                    _log.LogRally(attacker.Name, h);
                    _log.UpdateCombatant(attacker);
                }

            }
            else
            {
                _log.LogMiss(attacker.Name, target.Name, ability.Name,
                            d20, atkVal, bonus, total, def, defName);

                // "Whenever you attack an enemy" (VulnerableOnMissToo): the passive Vulnerable lands on a miss too, on everyone attacked
                if (attacker.VulnerableOnHit > 0 && attacker.VulnerableOnMissToo)
                    foreach (var t in (area ?? new List<Combatant> { target }).Concat(ability.BurstRadius > 0
                                 ? _grid.GetCloseBurst(attacker, ability.BurstRadius).Where(c => c != target && c.IsPlayerCharacter != attacker.IsPlayerCharacter)
                                 : Enumerable.Empty<Combatant>()).Distinct().ToList())
                        if (t.IsAlive) PassiveVulnerable(attacker, t);

                // Miss damage: MissDamage + the attacker's MissDamageStat (Unavoidable Blow: Miss: [POW] dmg), plus each
                // "when you miss with a [type] weapon you still deal [stat] dmg" passive (Crushing) — they stack (VOL_RULES §12)
                int missDmg = ability.MissDamage + (string.IsNullOrEmpty(ability.MissDamageStat) ? 0 : GetStat(attacker, ability.MissDamageStat));
                string missWhy = "";
                foreach (var wp in attacker.WeaponPassivesFor(ability).Where(p => !string.IsNullOrEmpty(p.MissStat)))
                {
                    missDmg += GetStat(attacker, wp.MissStat);
                    missWhy += $" (+{wp.WeaponType} weapon passive)";
                }
                if (missDmg > 0)
                {
                    ApplyDamage(target, missDmg, ability.DamageTypeFor(attacker), false, attacker, ability.Name, false);
                    _log.LogStatus($"    [MISS DAMAGE] Miss still deals {missDmg} dmg{missWhy}.");
                }
            }

            // Engage (VoL §7): using the ability Engages the target, hit or miss (Prey)
            if (ability.Engages && target.IsAlive && !target.IsDowned) EngageTarget(attacker, target);

            // On a hit: +N to hit this target until the end of your next turn (Punch) — the bonus follows the latest target
            if (hit && ability.HitBonusVsTarget > 0 && target.IsAlive)
            {
                var fc = ApplyConditionDef(attacker, "To-Hit Bonus", "EndOfYourNextTurn", attacker, ability.HitBonusVsTarget);
                fc.Source = target;
                _log.LogCondition(attacker.Name, $"To-Hit Bonus +{fc.Value} vs {target.Name}{EndText(fc)}");
            }

            // A timed buff on use, hit or miss (Avalanche: the Special starts on use, VOL_RULES §12). The turn it starts in
            // does not count; it lasts through the end of the user's BuffTurns-th turn after this one.
            if (ability.BuffTurns > 0 && attacker.IsAlive)
            {
                attacker.Buffs.RemoveAll(b => b.Ability == ability);
                attacker.Buffs.Add((ability, ability.BuffTurns));
                if (attacker == _actor) _buffStartedThisTurn.Add(ability);
                Count($"Buff: {ability.Name}");
                _log.LogStatus($"    [{ability.Name}] for {ability.BuffTurns} of {attacker.Name}'s turns:" +
                               (string.IsNullOrEmpty(ability.BuffRegenStat) ? "" : $" Regeneration {GetStat(attacker, ability.BuffRegenStat)},") +
                               (ability.BuffAdBonus != 0 ? $" AD {ability.BuffAdBonus:+0},": "") + (ability.BuffSaveBonus != 0 ? $" saves {ability.BuffSaveBonus:+0}," : "") +
                               (ability.BuffAdjacentStartDamage ? " enemies starting their turn adjacent take its damage" : ""));
            }

            // The user's own condition on use (hit or miss)
            if (!string.IsNullOrEmpty(ability.SelfCondition)) GainSelfCondition(attacker, ability);

            // Tick cooldown after use — a zone's cooldown starts only when the user stops sustaining it (Combat GDD §8.8).
            // The zone is the Special, so it starts on a hit or a miss.
            if (ability.Zone && centre != null && attacker.IsAlive && !attacker.IsDowned)
            {
                var z = new Zone { Owner = attacker, Ability = ability, Centre = centre.Value, Radius = ability.AreaBurst };
                _zones.Add(z);
                ability.Sustaining = true;
                Count($"Zone: {ability.Name}");
                _log.LogStatus($"    [ZONE] {ability.Name}: burst {z.Radius} at {z.Centre} while {attacker.Name} sustains it (Move Action each turn; cooldown starts when it ends)");
            }
            else ability.Use();
            // Regen while on cooldown (hit or miss) — applied at the start of each of the attacker's turns (StartOfTurn)
            if (!string.IsNullOrEmpty(ability.RegenStat) || ability.RegenFlat > 0)
                _log.LogStatus($"    {attacker.Name} has Regeneration {(ability.RegenFlat > 0 ? ability.RegenFlat : GetStat(attacker, ability.RegenStat))} while {ability.Name} is on cooldown.");
            if (ability.PushOnHitWhileOnCooldown > 0)
                _log.LogStatus($"    While {ability.Name} is on cooldown, {attacker.Name} may push any target it hits {ability.PushOnHitWhileOnCooldown}.");
            InjuryAfterAttack(attacker);   // Bleeding gut, Bruised kidney

            // On a hit: the same attack once more against the same target, as a free action (Claw); the repeat doesn't repeat
            if (hit && ability.OnHitRepeat && !_noRepeat && target.IsAlive && !target.IsDowned && attacker.IsAlive && !attacker.IsDowned)
            {
                _log.LogStatus($"    [{ability.Name}] hit: a second {ability.Name} as a free action");
                _noRepeat = true;
                yield return Run(ResolveAttack(attacker, target, ability, allies, hasFlanking));
                _noRepeat = false;
                _lastHit = hit;
            }

            yield return null;
        }

        /// <summary>
        /// Forced movement from `attacker` on `t`: "Push1", "Pull2", "Slide1", "Push 2" — type, then spaces (default 1).
        /// Restrained creatures can't be moved; Carapace Brace shortens it; a blocked move is a collision (VoL §5).
        /// </summary>
        void ForcedMovement(Combatant attacker, Combatant t, string what, string source, GridPosition? from = null)
        {
            var fm = System.Text.RegularExpressions.Regex.Match(what.Trim(), @"^(Push|Pull|Slide)\s*(\d*)$");
            if (!fm.Success) throw new System.FormatException($"Bad forced movement '{what}' on {source}");
            string mt  = fm.Groups[1].Value;
            int spaces = fm.Groups[2].Value.Length > 0 ? int.Parse(fm.Groups[2].Value) : 1;
            var src = from ?? _grid.GetPosition(attacker);
            if (!t.HasCondition("Restrained")) spaces = Mathf.Max(0, spaces - ForcedMoveReduction(t, attacker));
            int moved = 0, prevented = 0; Combatant blocker = null; Terrain? wall = null;
            if (spaces > 0) moved = _grid.ForcedMove(t, src, mt, spaces, out prevented, out blocker, out wall);
            if (moved > 0) _log.LogStatus($"    {t.Name} {(mt == "Slide" ? "slid" : mt.ToLower() + "ed")} {moved} space(s)" + (from != null ? $" toward {src}." : "."));
            else if (t.HasCondition("Restrained")) _log.LogStatus($"    {t.Name} is Restrained: can't be force-moved.");
            if (prevented > 0) Collision(t, blocker, prevented, attacker, wall);
            if (wall == Terrain.Pit) PitFall(t, attacker);
        }

        // ── Doors and pits (terrain pass 2) ───────────────────────────────────

        /// <summary>
        /// A walker steps into a closed Door: it opens it with its Simple Action (one per turn), if it is the creature whose
        /// turn it is and still has one (a Dazed creature needs an action left too). Otherwise it stops in front of the door.
        /// </summary>
        bool OpenDoor(Combatant mover, GridPosition cell)
        {
            if (mover != _actor || _turn == null || !_turn.Simple || (_turn.Actions <= 0 && mover.HasCondition("Dazed"))) return false;
            _turn.SpendSimple();
            Count($"Door opened ({(mover.IsPlayerCharacter ? "by PCs" : "by monsters")})");
            _log.LogStatus($"    [DOOR] {mover.Name} opens the door at {cell} (Simple Action)");
            _grid.Map.Cells[cell.X, cell.Y] = Terrain.Open;   // CombatGrid does this too; done here so the visual sees it now
            Visual?.RefreshTerrain();
            return true;
        }

        /// <summary>Forced into a Pit: falls 1d6 Crushing, save for half (VOL_RULES §5 Falling), lands Prone in it; it can't
        /// climb out this pass.</summary>
        void PitFall(Combatant t, Combatant source)
        {
            int dmg = Dice.Roll("1d6");
            Count("Pit fall");
            bool saved = SaveRoll(t, t.SaveBonus, "vs falling", out int roll);
            int taken = saved ? dmg / 2 : dmg;
            _log.LogStatus($"    [PIT] {t.Name} falls into the pit at {_grid.GetPosition(t)}: 1d6 = {dmg}; save d20({roll}) -> " +
                           $"{(saved ? $"half, {taken}" : "fails")}; lands Prone and can't climb out");
            if (t.IsAlive && taken > 0) ApplyDamage(t, taken, CollisionType, false, source, "Fall", true);
            if (t.IsAlive) ApplyCondition(t, "Prone", ConditionEnd.UntilStand, source);
            Visual?.UpdateToken(t);
        }

        /// <summary>
        /// Hold the chokepoint (terrain pass 2, sim tactics): a melee creature whose side is outnumbered (more standing foes
        /// than standing allies, itself included) and that can't reach its target picks a doorway, 1-wide passage square or
        /// passage mouth it can reach this move, no farther from the foes (by walking) than one square more than where it
        /// stands, and not right next to one; the cheapest, then the nearest the foes. Null: no such square (advance as usual).
        /// </summary>
        GridPosition? HoldSpot(Combatant actor, List<Combatant> allies, List<Combatant> foes)
        {
            if (!_grid.Map.HasTerrain || !_grid.TryGetPosition(actor, out var here)) return null;
            int mine   = allies.Where(a => a.IsAlive && !a.IsDowned).Append(actor).Distinct().Count();
            var theirs = foes.Where(f => f.IsAlive && !f.IsDowned && _grid.IsOnGrid(f)).ToList();
            if (theirs.Count <= mine) return null;
            var dist = theirs.Select(f => _grid.WalkDistances(_grid.GetPosition(f))).ToList();
            int D(GridPosition p) => dist.Min(d => d[p.X, p.Y]);
            int dHere = D(here);
            GridPosition? best = null; int bestCost = 0, bestD = 0;
            foreach (var kv in _grid.ReachableWithin(actor, actor.EffectiveSpeed))
            {
                var c = kv.Key; int d = D(c);
                if (!_grid.IsChokepoint(c) || d == int.MaxValue || d > dHere + 1 || d < 2) continue;
                if (best == null || kv.Value < bestCost || (kv.Value == bestCost && d < bestD)) { best = c; bestCost = kv.Value; bestD = d; }
            }
            return best;
        }

        bool Outnumbered(Combatant actor, List<Combatant> allies, List<Combatant> foes) =>
            foes.Count(f => f.IsAlive && !f.IsDowned && _grid.IsOnGrid(f)) > allies.Where(a => a.IsAlive && !a.IsDowned).Append(actor).Distinct().Count();

        /// <summary>
        /// PC AI (sim tactics): who an allyTarget ability should go to — the user or an ally within Range (+ Speed if the
        /// Move is free), the lowest PD fraction among those it would help: a Rally (grantsRally) or the Rally value
        /// (healRallyValue) for one below 60 % PD or Downed; a Defiance reset for a Wounded, standing creature whose
        /// Defiance is on cooldown and who has a Rally. Null = nobody.
        /// </summary>
        Combatant AllyUtilityTarget(Combatant actor, CombatAbility a, List<Combatant> party, TurnBudget turn)
        {
            if (!_grid.TryGetPosition(actor, out var at)) return null;
            int reach = a.Reach + (turn.CanUseMove && actor.CanMove ? actor.EffectiveSpeed : 0);
            bool Needs(Combatant p)
            {
                bool hurt = p.IsDowned || p.CurrentPD < p.MaxPD * 0.6f;
                return (a.GrantsRally && hurt && p.Rallies > 0) || (a.HealsRallyValue && hurt) ||
                       (a.ResetsDefiance && !p.IsDowned && p.IsBloodied && p.Defiance.IsOnCooldown && p.Rallies > 0);
            }
            return party.Where(p => p.IsAlive && _grid.TryGetPosition(p, out var pp) && (p == actor || pp.DistanceTo(at) <= reach) && Needs(p))
                        .OrderBy(p => (float)p.CurrentPD / p.MaxPD).FirstOrDefault();
        }

        /// <summary>An allyTarget ability's effects on `who` (VoL §8: a Downed creature that regains PD is no longer Downed).</summary>
        void UseAllyUtility(Combatant actor, CombatAbility a, Combatant who)
        {
            _log.LogStatus($"  {actor.Name} uses {a.Name} on {(who == actor ? "self" : who.Name)}.");
            RecordUse(actor, a);
            bool wasDowned = who.IsDowned;
            if (a.GrantsRally && who.Rallies > 0)
            {
                SpendRally(who);
                who.CurrentPD = Mathf.Min(who.CurrentPD + who.RallyValue, who.MaxPD);
                _log.LogRally(who.Name, who.RallyValue);
            }
            if (a.HealsRallyValue)
            {
                int h = actor.RallyValue;   // "your Rally value"
                who.CurrentPD = Mathf.Min(who.CurrentPD + h, who.MaxPD);
                _log.LogStatus($"    {who.Name} regains {h} PD ({actor.Name}'s Rally value; no Rally spent)");
            }
            if (a.ResetsDefiance && who.Defiance.IsOnCooldown)
            {
                who.Defiance.CurrentCooldown = 0;
                _log.LogStatus($"    {who.Name}'s Defiance cooldown resets (usable again)");
            }
            if (wasDowned && !who.IsDowned)
            {
                Count($"Healed while Downed: {who.Name}");
                _log.LogStatus($"    {who.Name} is no longer Downed ({who.CurrentPD} PD)");
                ClearUntilConscious(who);
            }
            _log.UpdateCombatant(who);
            Visual?.UpdateToken(who);
            a.Use();
        }

        /// <summary>
        /// PC AI (sim tactics, not a rule): an area that takes allies (HitsAllies) is used only when no living ally
        /// stands within it now (bursts: within the radius of the user; blasts and lines: within their size). Checked
        /// before the user moves.
        /// </summary>
        bool AIWouldUse(Combatant actor, CombatAbility a, List<Combatant> allies)
        {
            // Self-move (Stalk): only when the nearest standing enemy is out of reach of an ordinary Move + a melee attack
            if (a.SelfMove > 0)
            {
                var near = _grid.GetNearest(actor, _all.Where(o => o.IsAlive && !o.IsDowned && o.IsPlayerCharacter != actor.IsPlayerCharacter && _grid.IsOnGrid(o)).ToList());
                if (near == null || _grid.GetPosition(actor).DistanceTo(_grid.GetPosition(near)) <= actor.EffectiveSpeed + 1) return false;
            }
            // Ally attacks (Bloodthirsty Pack): only when an ally could attack
            if (a.AlliesAttack > 0 && !PackAllies(actor, a).Any()) return false;
            if (!a.HitsAllies || !_grid.TryGetPosition(actor, out var at)) return true;
            int r = Mathf.Max(a.BurstRadius, Mathf.Max(a.BlastSize, a.LineLength));
            return !allies.Any(o => o != actor && o.IsAlive && _grid.TryGetPosition(o, out var op) && op.DistanceTo(at) <= r);
        }

        /// <summary>Allies an alliesAttack ability can send (sim tactics): standing, not Stunned, within its range, with a melee
        /// at-will, and a foe in that attack's reach now or after the shift. List order.</summary>
        IEnumerable<Combatant> PackAllies(Combatant actor, CombatAbility a)
        {
            if (!_grid.TryGetPosition(actor, out var at)) yield break;
            foreach (var ally in _all)
            {
                if (ally == actor || ally.IsPlayerCharacter != actor.IsPlayerCharacter || !ally.IsAlive || ally.IsDowned ||
                    ally.HasCondition("Stunned") || !_grid.TryGetPosition(ally, out var ap) || ap.DistanceTo(at) > a.Range) continue;
                var basic = ally.AtWills.FirstOrDefault(x => x.IsMeleeAttack);
                if (basic == null) continue;
                int r = ReachOf(ally, basic) + a.AllyShift;
                if (_all.Any(f => f.IsAlive && !f.IsDowned && f.IsPlayerCharacter != ally.IsPlayerCharacter && _grid.TryGetPosition(f, out var fp) && fp.DistanceTo(ap) <= r))
                    yield return ally;
            }
        }

        /// <summary>
        /// AI: whether a Simple ability is worth its Simple Action now. Shielding: only if it could raise the
        /// current Shielding (highest wins, VoL §4). Anything else: always.
        /// </summary>
        bool SimpleWorthUsing(Combatant actor, CombatAbility a)
            => string.IsNullOrEmpty(a.ShieldingStat) || actor.Shielding < GetStat(actor, a.ShieldingStat) + 12;

        /// <summary>
        /// A saving throw (d20 + bonus, 11+; VoL §3). A failure may be re-rolled by a free re-roll ability (Memory of the Extyn);
        /// `roll` is the d20 that counts (the re-roll's d20 plus its bonus die, if one was used).
        /// </summary>
        bool SaveRoll(Combatant c, int bonus, string what, out int roll)
        {
            bonus += c.Buffs.Sum(b => b.Ability.BuffSaveBonus);   // Avalanche: +1 to all saves
            bool ok = Combatant.RollSave(out roll, bonus);
            if (!ok && TryReroll(c, "Save", 11 - bonus, out var rr))
            {
                _log.LogStatus($"    [{rr.ab.Name}] {c.Name} fails a save ({what}: d20({roll})): re-roll d20({rr.roll}) + {rr.ab.RerollBonusDice}({rr.die})");
                roll = rr.roll + rr.die;
                ok = roll + bonus >= 11;
            }
            return ok;
        }

        /// <summary>
        /// A free re-roll of a failed roll of `kind` ("Save" / "Attack"), on any turn including the user's own (VOL_RULES §12): the
        /// first off-cooldown ability that offers one, used on the first miss or failed save after it comes off cooldown (sim
        /// tactics; `need` is kept for the log only). Rolls the new d20 and the die; starts its cooldown.
        /// </summary>
        bool TryReroll(Combatant c, string kind, int need, out (CombatAbility ab, int roll, int die) result)
        {
            result = default;
            if (!c.IsAlive) return false;
            var ab = c.CooldownAbilities.FirstOrDefault(a => a.RerollOn != null && a.RerollOn.Contains(kind) && !a.IsOnCooldown);
            if (ab == null) return false;
            result = (ab, Random.Range(1, 21), RollDie(ab.RerollBonusDice));
            ab.Use();
            RecordUse(c, ab);
            Count($"Re-roll: {ab.Name}");
            return true;
        }

        /// <summary>A successful save against a cascading condition (Fragrance): it becomes the next stage, still save ends.
        /// If the creature already has that stage, the stronger of the two remains (AddCondition keeps one per name).</summary>
        void Cascade(Combatant c, int i)
        {
            var cond = c.Conditions[i];
            c.Conditions.RemoveAt(i);
            var next = c.AddCondition(new ActiveCondition { Name = cond.Cascade[0], Ends = ConditionEnd.SaveEnds, Source = cond.Source,
                                                            Cascade = cond.Cascade.Count > 1 ? cond.Cascade.Skip(1).ToList() : null });
            Count($"Cascade: {cond.Name} -> {next.Name}");
            _log.LogCondition(c.Name, $"{next.Name} (save ends)" + (next.Cascade != null ? $"; on a save: {string.Join(" → ", next.Cascade)} → ends" : ""));
        }

        /// <summary>
        /// Timed buffs (Avalanche) at the start of `c`'s turn: any enemy of a buffed creature that starts its turn adjacent to it
        /// takes the ability's hit damage and gains its condition until the end of the owner's next turn.
        /// </summary>
        void BuffStartOfTurn(Combatant c)
        {
            if (c.IsDowned || !_grid.TryGetPosition(c, out var at)) return;
            foreach (var owner in _all.Where(o => o.IsAlive && !o.IsDowned && o.IsPlayerCharacter != c.IsPlayerCharacter && o.Buffs.Count > 0).ToList())
                foreach (var b in owner.Buffs.Where(b => b.Ability.BuffAdjacentStartDamage).ToList())
                {
                    if (!_grid.TryGetPosition(owner, out var op) || op.DistanceTo(at) > 1) continue;
                    var ab = b.Ability;
                    int dmg = RollDamage(owner, ab);
                    if (owner.HasCondition("Weakened")) dmg /= 2;
                    Count($"Buff tick: {ab.Name}");
                    _log.LogStatus($"    [{ab.Name}] {c.Name} starts its turn adjacent to {owner.Name}: {dmg} dmg");
                    ApplyDamage(c, dmg, ab.DamageTypeFor(owner), false, owner, ab.Name, true);
                    if (!c.IsAlive || c.IsDowned) return;
                    if (!string.IsNullOrEmpty(ab.BuffAdjacentStartCondition))
                    {
                        var cond = ApplyConditionDef(c, ab.BuffAdjacentStartCondition, "EndOfYourNextTurn", owner);
                        _log.LogCondition(c.Name, cond + EndText(cond));
                    }
                }
        }

        /// <summary>End of the owner's turn: each timed buff loses a turn (not the turn it started in); at 0 it ends.</summary>
        void BuffEndOfTurn(Combatant c)
        {
            for (int i = c.Buffs.Count - 1; i >= 0; i--)
            {
                var (ab, left) = c.Buffs[i];
                if (_buffStartedThisTurn.Remove(ab)) continue;
                if (--left <= 0) { c.Buffs.RemoveAt(i); _log.LogStatus($"    [{ab.Name}] ends ({c.Name}'s turns are up)"); }
                else c.Buffs[i] = (ab, left);
            }
        }

        /// <summary>A typed save's penalty from a "&lt;type&gt; Save Penalty" condition (Darkness of the Void: Moxie saves).</summary>
        static int SavePenalty(Combatant c, string saveType)
            => string.IsNullOrEmpty(saveType) ? 0 : c.GetCondition($"{saveType} Save Penalty")?.Value ?? 0;

        /// <summary>Melee and ranged reach plus the user's passive range bonus (Wormhole); close areas and utilities keep theirs.</summary>
        int ReachOf(Combatant user, CombatAbility ab)
            => ab.Reach + (user.RangeBonus > 0 && !ab.IsSelfUtility && !ab.AllyTarget && ab.BurstRadius == 0 && ab.BlastSize == 0 &&
                           ab.LineLength == 0 && ab.Kind != AttackKind.Close ? user.RangeBonus : 0);

        /// <summary>Apply a condition whose duration is an AbilityDef Ends value ("Your" = the source's turns, "Targets" = the target's).</summary>
        ActiveCondition ApplyConditionDef(Combatant target, string name, string ends, Combatant source, int value = 0)
        {
            if (ends == "EndOfTargetsNextTurn")
            {
                if (name == "Prone") return ApplyCondition(target, name, ConditionEnd.UntilStand, source, value);
                var c = target.AddCondition(new ActiveCondition { Name = name, Value = value, Ends = ConditionEnd.EndOfTurn, Source = source,
                                                                  TimedBy = target, SkipNextBoundary = target == _actor });
                return c;
            }
            var e = ends switch
            {
                "EndOfYourNextTurn"   => ConditionEnd.EndOfTurn,
                "StartOfYourNextTurn" => ConditionEnd.StartOfTurn,
                "EndOfEncounter"      => ConditionEnd.EndOfEncounter,
                _                     => ConditionEnd.SaveEnds,
            };
            return ApplyCondition(target, name, e, source, value);
        }

        /// <summary>The user's own condition from an ability (Fold Space: AD Bonus 2 until the end of your next turn).</summary>
        void GainSelfCondition(Combatant user, CombatAbility ab)
        {
            var c = ApplyConditionDef(user, ab.SelfCondition, ab.SelfConditionEnds ?? "EndOfYourNextTurn", user, ab.SelfConditionValue);
            _log.LogCondition(user.Name, c + EndText(c));
            _log.UpdateCombatant(user);
        }

        /// <summary>The attacker's passive Vulnerable on `t` (Alternate Dimensional Knowledge: 5 Void until the end of your next turn,
        /// VOL_RULES §12), after this attack's damage; highest wins (§4).</summary>
        void PassiveVulnerable(Combatant attacker, Combatant t)
        {
            string vt = string.IsNullOrEmpty(attacker.VulnerableOnHitType) ? DamageMath.All : attacker.VulnerableOnHitType;
            var applied = ApplyConditionDef(t, $"Vulnerable {vt}", attacker.VulnerableEnds, attacker, attacker.VulnerableOnHit);
            Count($"Vulnerable on attack: {attacker.Name}");
            _log.LogCondition(t.Name, $"Vulnerable {applied.Value} {vt}{EndText(applied)} — passive");
        }

        // ── Zones and Concentration (Combat GDD §8.8; Black Hole, VOL_RULES §12) ──────────

        class Zone
        {
            public Combatant     Owner;
            public CombatAbility Ability;
            public GridPosition  Centre;
            public int           Radius;
        }

        /// <summary>At the start of `c`'s turn: each enemy zone it is inside pulls it toward the centre and applies its condition
        /// until the end of this turn. A zone whose owner is Downed, Stunned or dead ends (it can't concentrate).</summary>
        void ZoneStartOfTurn(Combatant c)
        {
            foreach (var z in _zones.ToList())
            {
                if (!z.Owner.IsAlive || z.Owner.IsDowned || z.Owner.HasCondition("Stunned"))
                { EndZone(z, $"{z.Owner.Name} can't concentrate"); continue; }
                if (c.IsPlayerCharacter == z.Owner.IsPlayerCharacter || c.IsDowned || !_grid.TryGetPosition(c, out var at) ||
                    at.DistanceTo(z.Centre) > z.Radius) continue;
                Count($"Zone tick: {z.Ability.Name}");
                _log.LogStatus($"    [ZONE] {c.Name} starts its turn in {z.Owner.Name}'s {z.Ability.Name}");
                if (z.Ability.ZonePull > 0) ForcedMovement(z.Owner, c, $"Pull{z.Ability.ZonePull}", z.Ability.Name, z.Centre);
                if (!c.IsAlive) return;
                if (!string.IsNullOrEmpty(z.Ability.ZoneCondition))
                {
                    var cond = c.AddCondition(new ActiveCondition { Name = z.Ability.ZoneCondition, Ends = ConditionEnd.EndOfTurn, TimedBy = c, Source = z.Owner });
                    _log.LogCondition(c.Name, cond + " (until the end of its turn, no save)");
                }
            }
        }

        /// <summary>The owner sustains each of its zones with its Move Action (or its Standard as a Move) while an enemy is inside;
        /// otherwise it stops concentrating and the cooldown starts. Moving the centre with a Standard is not used by the AI.</summary>
        void SustainZones(Combatant actor, TurnBudget turn)
        {
            foreach (var z in _zones.Where(z => z.Owner == actor).ToList())
            {
                bool worth = _all.Any(o => o.IsAlive && !o.IsDowned && o.IsPlayerCharacter != actor.IsPlayerCharacter &&
                                           _grid.TryGetPosition(o, out var p) && p.DistanceTo(z.Centre) <= z.Radius);
                if (!worth) { EndZone(z, "no enemy is inside"); continue; }
                if (turn.CanUseMove)          { turn.SpendMove();     _log.LogStatus($"    [SUSTAIN] {actor.Name} sustains {z.Ability.Name} (Move Action)"); }
                else if (turn.CanUseStandard) { turn.SpendStandard(); _log.LogStatus($"    [SUSTAIN] {actor.Name} sustains {z.Ability.Name} (Standard Action as a Move)"); }
                else EndZone(z, $"{actor.Name} has no Move Action");
            }
        }

        void EndZone(Zone z, string why)
        {
            if (!_zones.Remove(z)) return;
            z.Ability.Sustaining = false;
            z.Ability.Use();
            _log.LogStatus($"    [ZONE] {z.Ability.Name} ends ({why}); its cooldown starts ({z.Ability.CurrentCooldown})");
        }

        /// <summary>The type of an ongoing damage that states none ("ongoing [CUN] dmg"): untyped, never resisted.</summary>
        const string Untyped = "untyped";

        // ── Engaged (VoL §7, RULED 2026-12-28) ────────────────────────────────

        /// <summary>
        /// `t` becomes Engaged with `engager`. A creature Engages one target at a time: any other creature it
        /// Engaged stops being Engaged. No duration is stated (Prey): it lasts until the engager Engages
        /// another target, or the encounter ends; it has no effect while the engager is Downed or dead.
        /// </summary>
        void EngageTarget(Combatant engager, Combatant t)
        {
            foreach (var o in _all.Where(o => o != t))
                o.Conditions.RemoveAll(c => c.Name == "Engaged" && c.Source == engager);
            var prev = t.GetCondition("Engaged");
            if (prev != null && prev.Source == engager) return;   // already Engaged with it
            t.AddCondition(new ActiveCondition { Name = "Engaged", Ends = ConditionEnd.EndOfEncounter, Source = engager });
            Count($"Engage: {engager.Name}");
            _log.LogCondition(t.Name, $"Engaged by {engager.Name} (until {engager.Name} engages another target)");
        }

        /// <summary>The standing, living creature that Engages `c`, if any.</summary>
        Combatant EngagedBy(Combatant c)
        {
            var e = c.GetCondition("Engaged")?.Source;
            return e != null && e.IsAlive && !e.IsDowned ? e : null;
        }

        /// <summary>Whether an attack includes `who`: its target, a creature in its blast or line, or one inside its burst.</summary>
        bool AttackIncludes(Combatant attacker, Combatant target, CombatAbility ability, List<Combatant> area, Combatant who)
            => target == who || (area != null && area.Contains(who)) ||
               (ability.BurstRadius > 0 && _grid.TryGetPosition(attacker, out var ap) && _grid.TryGetPosition(who, out var wp) &&
                ap.DistanceTo(wp) <= ability.BurstRadius);

        IEnumerator ApplySelfUtility(Combatant actor, CombatAbility ability)
        {
            _log.LogStatus($"  {actor.Name} uses {ability.Name}.");
            RecordUse(actor, ability);

            if (!string.IsNullOrEmpty(ability.ShieldingStat))
            {
                int shieldAmt = GetStat(actor, ability.ShieldingStat) + RollDie("2d6");
                if (actor.GainShielding(shieldAmt))   // highest wins (VoL §4)
                {
                    _log.LogStatus($"    Gains {shieldAmt} Shielding.");
                    _log.UpdateCombatant(actor);
                }
            }

            if (ability.GrantsRally && actor.Rallies > 0)
            {
                SpendRally(actor);
                int h = actor.RallyValue;
                actor.CurrentPD = Mathf.Min(actor.CurrentPD + h, actor.MaxPD);
                _log.LogRally(actor.Name, h);
                _log.UpdateCombatant(actor);
            }

            // Teleport up to N (no Opportunity Attacks, VoL §5): the AI goes to the free square that is farthest from the
            // nearest standing enemy (ties: nearer where it stands) — sim tactics
            if (ability.Teleport > 0 && _grid.TryGetPosition(actor, out var from))
            {
                var foes = _all.Where(o => o.IsAlive && !o.IsDowned && o.IsPlayerCharacter != actor.IsPlayerCharacter && _grid.IsOnGrid(o))
                               .Select(o => _grid.GetPosition(o)).ToList();
                GridPosition best = from; int bestScore = foes.Count == 0 ? 0 : foes.Min(f => f.DistanceTo(from));
                for (int dx = -ability.Teleport; dx <= ability.Teleport; dx++)
                for (int dy = -ability.Teleport; dy <= ability.Teleport; dy++)
                {
                    var p = new GridPosition(from.X + dx, from.Y + dy);
                    if (!_grid.IsPassable(p)) continue;   // off the map, occupied, or Wall/Obstacle/DeepWater
                    int score = foes.Count == 0 ? 0 : foes.Min(f => f.DistanceTo(p));
                    if (score > bestScore || (score == bestScore && p.DistanceTo(from) < best.DistanceTo(from) && best != from)) { best = p; bestScore = score; }
                }
                if (best != from && _grid.Place(actor, best))
                {
                    _log.LogStatus($"    {actor.Name} teleports {from} -> {best} (no opportunity attacks)");
                    Visual?.UpdateToken(actor);
                }
                else _log.LogStatus($"    {actor.Name} has nowhere better to teleport");
            }
            if (!string.IsNullOrEmpty(ability.SelfCondition)) GainSelfCondition(actor, ability);

            // Move up to N toward the nearest standing enemy (Stalk); ordinary movement — it provokes
            if (ability.SelfMove > 0 && actor.CanMove)
            {
                var near = _grid.GetNearest(actor, _all.Where(o => o.IsAlive && !o.IsDowned && o.IsPlayerCharacter != actor.IsPlayerCharacter && _grid.IsOnGrid(o)).ToList());
                if (near != null)
                {
                    var p = _grid.MoveToward(actor, _grid.GetPosition(near), Mathf.Min(ability.SelfMove, actor.EffectiveSpeed), 1, OAHook(actor));
                    _log.LogStatus($"    {actor.Name} moves {p.Count} space(s) toward {near.Name} ({ability.Name})");
                    ShowMove(actor, p);
                }
            }

            // Up to N allies within range each shift and make a basic attack (Bloodthirsty Pack) — the allies attack
            if (ability.AlliesAttack > 0)
                foreach (var ally in PackAllies(actor, ability).Take(ability.AlliesAttack).ToList())
                {
                    var basic = ally.AtWills.First(a => a.IsMeleeAttack).Clone();
                    if (!string.IsNullOrEmpty(ability.AllyAttackVs)) { basic.TargetDefense = ability.AllyAttackVs; basic.TargetDefense2 = null; }
                    var foes = _all.Where(o => o.IsAlive && o.IsPlayerCharacter != ally.IsPlayerCharacter && _grid.IsOnGrid(o)).ToList();
                    if (!foes.Any(f => InReach(ally, f, ReachOf(ally, basic))) && ability.AllyShift > 0)
                    {
                        // Combat Maneuver: shift into reach of the nearest foe (no Opportunity Attacks)
                        var at = _grid.GetPosition(ally);
                        var near = _grid.GetNearest(ally, foes.Where(f => !f.IsDowned).ToList());
                        if (near != null)
                        {
                            var p = _grid.MoveToward(ally, _grid.GetPosition(near), ability.AllyShift, ReachOf(ally, basic));
                            if (p.Count > 0) { _log.LogStatus($"    [{ability.Name}] {ally.Name} shifts {p.Count} (Combat Maneuver)"); ShowMove(ally, p); }
                        }
                    }
                    var tgt = foes.Where(f => InReach(ally, f, ReachOf(ally, basic))).OrderBy(f => f.IsDowned).ThenBy(f => f.CurrentPD).FirstOrDefault();
                    if (tgt == null) continue;
                    Count($"Ally attack: {ability.Name}");
                    _log.LogStatus($"    [{ability.Name}] {ally.Name} makes a basic attack ({basic.Name} vs {basic.TargetDefense}) on {tgt.Name}");
                    var mates = _all.Where(o => o.IsPlayerCharacter == ally.IsPlayerCharacter && o != ally && o.IsAlive).ToList();
                    yield return Run(ResolveAttack(ally, tgt, basic, mates, _grid.HasFlankingBonus(ally, tgt, mates)));
                }

            // Regain PD = Rally value without spending a Rally (Triage: <healRallyValue>)
            if (ability.HealsRallyValue)
            {
                int h = actor.RallyValue;
                actor.CurrentPD = Mathf.Min(actor.CurrentPD + h, actor.MaxPD);
                _log.LogStatus($"    {ability.Name} restores {h} PD (no Rally consumed).");
                _log.UpdateCombatant(actor);
            }

            ability.Use();
            yield return null;
        }

        // ── Damage ────────────────────────────────────────────────────────────

        /// <param name="attacker">For stats only; does not affect the result.</param>
        /// <param name="source">Ability name, for stats only.</param>
        /// <param name="onHit">False for damage dealt on a miss (Crushing passive). Stats only.</param>
        void ApplyDamage(Combatant target, int raw, string dt, bool crit,
                         Combatant attacker = null, string source = null, bool onHit = true)
        {
            bool wasDowned = target.IsDowned;
            // VoL §4: resistance only if every type is resisted; Vulnerable highest-wins; then Shielding, then PD
            int resist = DamageMath.Resistance(target, dt);
            int vuln   = DamageMath.Vulnerability(target, dt);
            int dmg    = Mathf.Max(0, raw + vuln - resist);
            int absorbed = 0;
            if (vuln > 0)   _log.LogStatus($"    [Vulnerable {vuln}] {target.Name}: {raw} -> {raw + vuln}");
            if (resist > 0) _log.LogResist(target.Name, resist, dt, raw + vuln, dmg);
            if (target.Shielding > 0) { int abs=Mathf.Min(target.Shielding,dmg); target.Shielding-=abs; dmg-=abs; absorbed=abs; _log.LogStatus($"    Shield absorbs {abs}"); }
            int pdLost = Mathf.Clamp(dmg, 0, Mathf.Max(0, target.CurrentPD));   // PD actually removed (no overkill)
            target.CurrentPD -= dmg;
            if (_cur != null)
            {
                StatsOf(target).DamageTaken += pdLost;
                if (attacker != null && attacker.IsPlayerCharacter != target.IsPlayerCharacter) StatsOf(attacker).DamageDealt += pdLost;
            }
            if (attacker != null && attacker.IsPlayerCharacter != target.IsPlayerCharacter) target.LastAttacker = attacker;
            _log.LogDamage(target.Name, dmg, dt, crit?"(CRIT)":"");
            RecordDamage(attacker, target, source, dt, raw, resist, absorbed, dmg, onHit);
            _log.UpdateCombatant(target);
            if (target.CurrentPD <= 0)
            {
                target.CurrentPD = 0;
                if (!target.IsPlayerCharacter) MonsterDies(target, attacker);
                else if (!wasDowned) { target.DownedBy = attacker; _log.LogDowned(target.Name); }
                else
                {
                    // VoL §8: damage to a Downed PC is applied and forces a death save immediately.
                    _log.LogStatus($"    {target.Name} is damaged while Downed: forced death save");
                    DeathSave(target);
                    if (!target.IsAlive) { _grid.Remove(target); Visual?.UpdateToken(target); }
                }
            }
        }

        void RecordDamage(Combatant attacker, Combatant target, string source, string dt,
                          int raw, int resist, int absorbed, int dealt, bool onHit)
        {
            if (_cur == null) return;
            string key = source ?? "(unknown)";
            _cur.DamageByAbility.TryGetValue(key, out int sum);
            _cur.DamageByAbility[key] = sum + dealt;
            if (dealt <= 1)
                _cur.LowDamageAttacks.Add(new LowDamageAttack
                {
                    Round = _cur.Rounds, Attacker = attacker?.Name, Target = target.Name, Ability = key,
                    DamageType = dt, Raw = raw, Resisted = resist, Absorbed = absorbed, Dealt = dealt, OnHit = onHit
                });
        }

        // ── Collision (VoL §5) ────────────────────────────────────────────────

        /// <summary>
        /// Forced movement stopped by a creature (or a wall, when a map has them): 1d6 per prevented space
        /// to the moved creature, save (11+) for half; the creature collided into takes the same and gets
        /// no save. Crushing (VoL §5). The sim's grid edge is not a wall — movement just stops there.
        /// Falling needs elevation, which the grid doesn't have.
        /// </summary>
        /// <summary>
        /// A monster at 0 PD dies: its OnDeath triggers fire first ("before dying" — Scatter), then it is
        /// removed, then each living ally that was adjacent gets its OnAdjacentAllyKilled trigger (Press the Line).
        /// </summary>
        void MonsterDies(Combatant m, Combatant killer)
        {
            FireTriggers(m, "OnDeath", killer);
            bool placed = _grid.TryGetPosition(m, out var at);
            m.Dead = true;   // monsters have no Life Points: 0 PD is death (VoL §8, RULED 2026-12-16)
            _log.LogDeath(m.Name, m.IsMinion);
            _log.MarkDead(m);
            _grid.Remove(m);
            if (!placed) return;
            foreach (var ally in _all.Where(a => a.IsAlive && a.IsPlayerCharacter == m.IsPlayerCharacter &&
                                                 _grid.TryGetPosition(a, out var ap) && ap.DistanceTo(at) <= 1).ToList())
                FireTriggers(ally, "OnAdjacentAllyKilled", killer);
        }

        /// <summary>
        /// Carapace Brace: forced movement against `t` is shorter by the highest OnForcedMovement reduction it
        /// can use now (a Passive always; an Immediate only if it has one left this round).
        /// </summary>
        int ForcedMoveReduction(Combatant t, Combatant source)
        {
            int best = 0; CombatAbility used = null;
            foreach (var ab in t.Triggered.Where(a => a.Trigger == "OnForcedMovement" && a.ForcedMoveReduction > best))
            {
                bool ok = ab.TriggerAction is TriggerAction.Passive or TriggerAction.Free
                    ? t.IsAlive && !t.IsDowned
                    : CanTakeImmediate(t);
                if (ok) { best = ab.ForcedMoveReduction; used = ab; }
            }
            if (used == null) return 0;
            if (used.TriggerAction is TriggerAction.Reaction or TriggerAction.Interrupt) t.ImmediateUsedRound = _round;
            Count($"{used.Name} ({used.TriggerAction})");
            _log.LogStatus($"    [{used.TriggerAction.ToString().ToUpper()}] {t.Name}: {used.Name} — forced movement {best} shorter");
            return best;
        }

        const string CollisionType = "Crushing";

        void Collision(Combatant moved, Combatant blocker, int prevented, Combatant source, Terrain? wall = null)
        {
            int dmg = Dice.Roll($"{prevented}d6");
            Count(wall != null ? $"Collision ({wall})" : "Collision");
            bool saved = SaveRoll(moved, moved.SaveBonus, "vs collision", out int roll);
            int taken  = saved ? dmg / 2 : dmg;
            string sb  = moved.SaveBonus != 0 ? $" + {moved.SaveBonus}" : "";
            _log.LogStatus($"    [COLLISION] {moved.Name} hits {(blocker != null ? blocker.Name : wall == Terrain.Obstacle ? "an obstacle" : "a wall")}: " +
                           $"{prevented}d6 = {dmg}; save d20({roll}){sb} -> {(saved ? $"half, {taken}" : "fails")}");
            // Collision damage is Crushing (VoL §5, RULED 2026-12-12): resistance and Vulnerable apply
            if (moved.IsAlive && taken > 0) ApplyDamage(moved, taken, CollisionType, false, source, "Collision", true);
            if (blocker != null && blocker.IsAlive) ApplyDamage(blocker, dmg, CollisionType, false, source, "Collision", true);
        }

        // ── Triggered abilities and Immediate Actions (VoL §5) ────────────────

        /// <summary>Can take an Immediate Action now: alive, not Downed, Dazed or Stunned (Dazed blocks
        /// immediates, RULED 2026-12-09), not its own turn, and none taken yet this round.</summary>
        bool CanTakeImmediate(Combatant c)
            => c.IsAlive && !c.IsDowned && !c.HasCondition("Dazed") && !c.HasCondition("Stunned") &&
               c != _actor && c.ImmediateUsedRound != _round && _grid.IsOnGrid(c);

        /// <summary>This encounter's stats for `c` (summary.json "stats").</summary>
        CombatStats StatsOf(Combatant c)
        {
            if (!_cur.Stats.TryGetValue(c.Name, out var s)) _cur.Stats[c.Name] = s = new CombatStats { Side = c.IsPlayerCharacter ? "Party" : "Enemy" };
            return s;
        }

        /// <summary>
        /// Uses per PC and ability over the whole run (by name, so a rebuilt party in reset mode keeps its counts): the PC
        /// picker's least-used rule and summary.json "abilitiesNeverUsed".
        /// </summary>
        public Dictionary<(string Pc, string Ability), int> RunUses { get; } = new Dictionary<(string, string), int>();

        /// <summary>The candidates this PC has used fewest times this run (all of them tied).</summary>
        List<CombatAbility> FewestUses(Combatant c, List<CombatAbility> candidates)
        {
            if (candidates.Count == 0) return candidates;
            int Uses(CombatAbility a) => RunUses.TryGetValue((c.Name, a.Name), out int n) ? n : 0;
            int min = candidates.Min(Uses);
            return candidates.Where(a => Uses(a) == min).ToList();
        }

        /// <summary>The candidate this PC has used least this run; ties at random (UnityEngine.Random, so the seed decides). Null if none.</summary>
        CombatAbility LeastUsed(Combatant c, List<CombatAbility> candidates)
        {
            var tied = FewestUses(c, candidates);
            if (tied.Count == 0) return null;
            return tied.Count == 1 ? tied[0] : tied[Random.Range(0, tied.Count)];
        }

        /// <summary>
        /// Every active ability (at-will or cooldown) of a PC built this run that it never used — summary.json "abilitiesNeverUsed".
        /// </summary>
        public List<(string Pc, string Ability)> NeverUsed()
            => _runAbilities.Where(k => !RunUses.ContainsKey(k)).ToList();
        private readonly List<(string, string)> _runAbilities = new List<(string, string)>();

        /// <summary>One use of an ability (an attack, OA, self or ally utility, re-roll; not a Crush sub-attack or Claw repeat).</summary>
        void RecordUse(Combatant c, CombatAbility ab)
        {
            if (ab == null) return;
            if (c.IsPlayerCharacter) { RunUses.TryGetValue((c.Name, ab.Name), out int r); RunUses[(c.Name, ab.Name)] = r + 1; }
            if (_cur == null) return;
            var u = StatsOf(c).AbilityUses;
            u.TryGetValue(ab.Name, out int n);
            u[ab.Name] = n + 1;
        }

        void Count(string key)
        {
            if (_cur == null) return;
            _cur.Events.TryGetValue(key, out int n);
            _cur.Events[key] = n + 1;
        }

        /// <summary>
        /// Every Interrupt of `target` triggered by being attacked ("OnAttacked"). Returns false if it
        /// invalidated the attack (the attacker is down, dead, or no longer able to act).
        /// </summary>
        bool RunInterrupts(Combatant target, Combatant attacker)
        {
            if (target == null || attacker == null) return true;
            FireTriggers(target, "OnAttacked", attacker, TriggerAction.Interrupt);
            return attacker.IsAlive && !attacker.IsDowned && !attacker.HasCondition("Stunned") && target.IsAlive;
        }

        /// <summary>
        /// Fire `owner`'s triggered abilities for `trigger`. `other` is the creature that caused it.
        /// Immediates (Interrupt/Reaction) obey one-per-round and never-on-your-own-turn; Free
        /// triggers fire every time. `only` restricts to one action type (Interrupts before a trigger).
        /// </summary>
        void FireTriggers(Combatant owner, string trigger, Combatant other, TriggerAction? only = null)
        {
            if (owner == null || owner.Triggered.Count == 0) return;
            foreach (var ab in owner.Triggered)
            {
                if (ab.Trigger != trigger) continue;
                if (only != null && ab.TriggerAction != only) continue;
                if (ab.TriggerAction == TriggerAction.Interrupt && only == null) continue;   // interrupts fire before, not after
                if (ab.TriggerAction == TriggerAction.Free || ab.TriggerAction == TriggerAction.Passive)
                {
                    // OnDeath fires as the creature dies ("before dying"), at 0 PD
                    if (!owner.IsAlive || (owner.IsDowned && trigger != "OnDeath")) continue;
                }
                else
                {
                    if (!CanTakeImmediate(owner)) continue;
                    owner.ImmediateUsedRound = _round;
                    // Bruised rib / Painful scar: a save to take an Immediate Action, or it is lost (Injury Table)
                    var rib = owner.Injuries.FirstOrDefault(i => i.Def.saveTrigger == "ImmediateAction");
                    if (rib != null && !InjurySave(owner, rib.Def.saveType, false, rib.Def.label))
                    { _log.LogStatus($"    {owner.Name} loses the Immediate Action ({ab.Name})"); continue; }
                }
                string kind = ab.TriggerAction.ToString().ToUpper();
                _log.LogStatus($"    [{kind}] {owner.Name}: {ab.Name}");
                Count($"{ab.Name} ({ab.TriggerAction})");
                ResolveTriggered(owner, ab, other);
            }
        }

        void ResolveTriggered(Combatant owner, CombatAbility ab, Combatant other)
        {
            // +N Initiative to the owner and its allies within range; turn order re-sorts next round
            if (ab.InitiativeGain > 0 && _grid.TryGetPosition(owner, out var ip))
                foreach (var a in _all.Where(a => a.IsAlive && a.IsPlayerCharacter == owner.IsPlayerCharacter &&
                                                  _initScore.ContainsKey(a) && _grid.TryGetPosition(a, out var ap) &&
                                                  ap.DistanceTo(ip) <= ab.AllyShiftRadius))
                {
                    _initScore[a] += ab.InitiativeGain;
                    _initDirty = true;
                    _log.LogStatus($"      {a.Name}: +{ab.InitiativeGain} Initiative (now {_initScore[a]}, from next round)");
                }

            // The owner shifts (a Combat Maneuver: never provokes) toward or away from whoever caused it
            if (ab.SelfShift > 0 && other != null && _grid.TryGetPosition(other, out var otherPos) && _grid.IsOnGrid(owner))
            {
                var path = ab.SelfShiftToward
                    ? _grid.MoveToward(owner, otherPos, ab.SelfShift, 1)
                    : _grid.MoveAwayFrom(owner, otherPos, ab.SelfShift, int.MaxValue);
                if (path.Count > 0)
                {
                    _log.LogStatus($"      {owner.Name} shifts {path.Count} {(ab.SelfShiftToward ? "toward" : "away from")} {other.Name}");
                    Visual?.UpdateToken(owner);
                }
            }

            // A free attack against whoever caused it, if in reach (Press the Line: a free Blade Strike)
            if (!string.IsNullOrEmpty(ab.FreeAttack) && other != null && other.IsAlive && _grid.IsOnGrid(other))
            {
                var atk = owner.AtWills.FirstOrDefault(a => a.Name == ab.FreeAttack);
                if (atk != null && owner.IsAlive && !owner.IsDowned && InReach(owner, other, atk.Reach))
                {
                    _log.LogStatus($"      {owner.Name} makes a free {atk.Name} against {other.Name}");
                    var mates = _all.Where(a => a.IsAlive && a != owner && a.IsPlayerCharacter == owner.IsPlayerCharacter).ToList();
                    Drain(ResolveAttack(owner, other, atk, mates, _grid.HasFlankingBonus(owner, other, mates)));
                }
                else if (atk != null) _log.LogStatus($"      {owner.Name}: {other.Name} is out of reach for {ab.FreeAttack}");
            }

            // Damage with no attack roll: "the attacker takes INT Acid damage"
            int amt = ab.FixedDamage > 0 ? ab.FixedDamage
                    : !string.IsNullOrEmpty(ab.DamageStat) ? GetStat(owner, ab.DamageStat) : 0;
            if (amt > 0 && other != null && other.IsAlive)
                ApplyDamage(other, amt, ab.DamageType, false, owner, ab.Name, true);

            // Allies within N may shift (a Combat Maneuver: never provokes). Melee allies close on their
            // nearest foe; Artillery adjacent to a foe steps away from it; anyone else stays.
            if (ab.AllyShiftSpaces > 0 && _grid.TryGetPosition(owner, out var op))
            {
                var allies = _all.Where(a => a != owner && a.IsAlive && !a.IsDowned && a.IsPlayerCharacter == owner.IsPlayerCharacter &&
                                             a.CanMove && _grid.TryGetPosition(a, out var ap) && ap.DistanceTo(op) <= ab.AllyShiftRadius).ToList();
                var foes = _all.Where(f => f.IsAlive && f.IsPlayerCharacter != owner.IsPlayerCharacter && _grid.IsOnGrid(f)).ToList();
                foreach (var a in allies)
                {
                    var foe = _grid.GetNearest(a, foes);
                    if (foe == null) continue;
                    bool adjacent = InReach(a, foe, 1);
                    List<GridPosition> path = null;
                    if (a.Role == "Artillery" && adjacent)
                        path = _grid.MoveAwayFrom(a, _grid.GetPosition(foe), ab.AllyShiftSpaces, int.MaxValue);
                    else if (a.Role != "Artillery" && !adjacent)
                        path = _grid.MoveToward(a, _grid.GetPosition(foe), ab.AllyShiftSpaces, 1);
                    if (path != null && path.Count > 0)
                    {
                        _log.LogStatus($"      {a.Name} shifts {path.Count} ({(adjacent ? "away from" : "toward")} {foe.Name})");
                        Visual?.UpdateToken(a);
                    }
                }
            }
        }

        static readonly System.Text.RegularExpressions.Regex TriggerDamageText =
            new System.Text.RegularExpressions.Regex(@"\b(\d+|POW|AGI|STA|INT|CUN|PER) (\w+) damage");
        static readonly System.Text.RegularExpressions.Regex AllyShiftText =
            new System.Text.RegularExpressions.Regex(@"within (\d+) spaces[^.]*? may shift (\d+) space", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex InitiativeText =
            new System.Text.RegularExpressions.Regex(@"within (\d+) spaces gain \+(\d+) Initiative", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex SelfShiftText =
            new System.Text.RegularExpressions.Regex(@"(?<!may )\bshift (\d+) spaces?( toward the attacker)?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex FreeAttackText =
            new System.Text.RegularExpressions.Regex(@"make a free ([A-Z][\w ]*?)\.");
        static readonly System.Text.RegularExpressions.Regex ForcedReduceText =
            new System.Text.RegularExpressions.Regex(@"reduce the forced movement by (\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>
        /// A monster triggered ability from its def. Action type from the text: "Immediate Interrupt",
        /// "Immediate Reaction", "as a free action" (Free); anything else is a Reaction (VoL §5).
        /// Damage named by the text ("INT Acid damage") uses the monster's attribute (VoL §2).
        /// </summary>
        static CombatAbility ParseTriggered(EnemyAbilityEntry e, EnemyDef def)
        {
            string d = e.description ?? "";
            var ab = new CombatAbility
            {
                Name          = e.name,
                Description   = d,
                Trigger       = e.triggerCondition,
                TriggerAction = !string.IsNullOrEmpty(e.action) ? (TriggerAction)System.Enum.Parse(typeof(TriggerAction), e.action)
                              : d.IndexOf("Interrupt", System.StringComparison.OrdinalIgnoreCase) >= 0 ? TriggerAction.Interrupt
                              : d.IndexOf("as a free action", System.StringComparison.OrdinalIgnoreCase) >= 0 ? TriggerAction.Free
                              : TriggerAction.Reaction,
            };
            var m = TriggerDamageText.Match(d);
            if (m.Success)
            {
                ab.DamageType = DamageTypes.Require(m.Groups[2].Value, $"{def.defName} '{e.name}' triggered damage");
                if (int.TryParse(m.Groups[1].Value, out int n)) ab.FixedDamage = n; else ab.DamageStat = m.Groups[1].Value;
            }
            var s = AllyShiftText.Match(d);
            if (s.Success) { ab.AllyShiftRadius = int.Parse(s.Groups[1].Value); ab.AllyShiftSpaces = int.Parse(s.Groups[2].Value); }
            var ini = InitiativeText.Match(d);
            if (ini.Success) { ab.AllyShiftRadius = int.Parse(ini.Groups[1].Value); ab.InitiativeGain = int.Parse(ini.Groups[2].Value); }
            var self = SelfShiftText.Match(d);
            if (!s.Success && self.Success) { ab.SelfShift = int.Parse(self.Groups[1].Value); ab.SelfShiftToward = self.Groups[2].Success; }
            var fa = FreeAttackText.Match(d);
            if (fa.Success)
            {
                ab.FreeAttack = fa.Groups[1].Value.Trim();
                if (!def.atWillAbilities.Any(a => a.name == ab.FreeAttack))
                    throw new System.InvalidOperationException($"{def.defName} '{e.name}': free attack '{ab.FreeAttack}' is not one of its at-wills");
            }
            var fr = ForcedReduceText.Match(d);
            if (fr.Success) ab.ForcedMoveReduction = int.Parse(fr.Groups[1].Value);
            return ab;
        }

        // ── Death Saves ───────────────────────────────────────────────────────

        IEnumerator ResolveDeathSave(Combatant c)
        {
            DeathSave(c);
            yield return null;
        }

        /// <summary>d20, 11+ (VoL §8). Failure costs a Life Point, and a Life Point lost rolls on the Injury Table.</summary>
        void DeathSave(Combatant c)
        {
            var why = new List<string>();
            int mod = DeathSaveMod(c, why);
            bool ok = SaveRoll(c, mod, "death save", out int roll);
            if (mod != 0) _log.LogStatus($"    [INJURY] death save {mod:+0;-0} ({string.Join(", ", why)})");
            _log.LogDeathSave(c.Name,roll,ok);
            if (!ok) LoseLifePoint(c);
            else
            {
                // Unexpected KO: the next successful death save brings the PC to 1 PD, Prone
                var ko = c.Injuries.FirstOrDefault(i => i.Def.special == "UnexpectedKO");
                if (ko != null) ComeUp(c, 1, ko.Def.label);
            }
            _log.UpdateCombatant(c);
        }

        /// <summary>Death-save modifiers from injuries: ruptured aorta / artery −2, Second wind +2/+5 this Downed,
        /// Second wind− +2 on the next one, and Ready for round two's +2 on the next save.</summary>
        int DeathSaveMod(Combatant c, List<string> why)
        {
            int mod = 0;
            foreach (var i in c.Injuries.Where(i => i.Def.deathSaveMod != 0 && i.Def.deathSaveScope != "Next"))
            { mod += i.Def.deathSaveMod; why.Add($"{i.Def.label} {i.Def.deathSaveMod:+0;-0}"); }
            var next = c.Injuries.FirstOrDefault(i => i.Def.deathSaveMod != 0 && i.Def.deathSaveScope == "Next");
            if (next != null) { mod += next.Def.deathSaveMod; why.Add($"{next.Def.label} {next.Def.deathSaveMod:+0;-0}"); c.Injuries.Remove(next); }
            return mod + SaveBoon(c, why);
        }

        /// <summary>
        /// A PC's Life Point lost (VoL §8, Injury Table §1). The Life Point that reaches zero is death and
        /// rolls nothing (RULED 2026-12-16); otherwise the PC rolls once on the Injury Table. Monsters have
        /// no Life Points and never get here.
        /// </summary>
        void LoseLifePoint(Combatant c)
        {
            if (!c.IsAlive || !c.IsPlayerCharacter) return;
            c.LifePoints--;
            _log.LogStatus($"    {c.Name} loses a Life Point ({c.LifePoints} left)");
            if (c.LifePoints <= 0) { PcDies(c, DeathCauseLifePoints); return; }
            RollInjury(c);
        }

        public const string DeathCauseLifePoints = "Life Points exhausted";
        public const string DeathCauseKillingBlow = "Killing Blow";

        void PcDies(Combatant c, string cause)
        {
            c.LifePoints = 0;
            c.Dead = true;
            c.DeathCause = cause;
            _log.LogDeath(c.Name, false);
            _log.LogStatus($"    {c.Name}: cause of death — {cause}");
            PcDeaths.Add(new PcDeathRecord { Encounter = _cur?.Index ?? 0, Round = _round, Pc = c.Name, Cause = cause });
        }

        /// <summary>The Injury Table: d89, equal weights (VOL_INJURY_TABLE §1). The row resolves at once.</summary>
        void RollInjury(Combatant c)
        {
            int d = Random.Range(1, InjuryTable.Die + 1);
            var row = InjuryTable.Row(d);
            Injuries.Add(new InjuryRecord
            {
                Encounter = _cur?.Index ?? 0, Round = _round, Pc = c.Name, Row = row.row, Name = row.label,
                Tier = row.tier, SimImplemented = row.simImplemented,
            });
            _log.LogStatus($"    [INJURY] {c.Name}: d{InjuryTable.Die}({d}) {row.label} [{row.tier}] — {row.logText.Replace("{pc}", c.Name)}" +
                           (row.simImplemented ? "" : " (not in the sim)"));
            ApplyInjury(c, row);
        }

        void ApplyInjury(Combatant c, InjuryDef row)
        {
            if (row.special == "KillingBlow") { PcDies(c, DeathCauseKillingBlow); return; }
            var inj = new ActiveInjury { Def = row, Encounter = _cur?.Index ?? 0, Round = _round, DownedBy = c.DownedBy };
            if (row.special == "Phobia") inj.PhobiaOf = c.DownedBy?.CreatureType;
            c.Injuries.Add(inj);
            if (row.special == "Phobia")
                _log.LogStatus(inj.PhobiaOf != null ? $"      {c.Name} now fears every {inj.PhobiaOf}"
                                                    : $"      nothing Downed {c.Name} (no creature to fear)");

            switch (row.special)
            {
                case "EasyPrey":   // every enemy within 2: Moxie save or spend its next action attacking the PC
                    if (_grid.TryGetPosition(c, out var at))
                        foreach (var e in _all.Where(e => e.IsAlive && !e.IsDowned && !e.IsPlayerCharacter &&
                                                          _grid.TryGetPosition(e, out var ep) && ep.DistanceTo(at) <= 2).ToList())
                            ForceAttack(e, c, row.label);
                    break;
                case "FinishIt":   // the attacker alone saves; on a fail it attacks the PC next
                    if (c.LastAttacker != null && c.LastAttacker.IsAlive && _grid.IsOnGrid(c.LastAttacker))
                        ForceAttack(c.LastAttacker, c, row.label);
                    break;
                case "UnexpectedKOPlus":
                    ComeUp(c, 1, row.label);
                    break;
            }

            // "Suffer one failed death save now": a Life Point and another roll (recursion allowed, RULED)
            for (int i = 0; i < row.failedDeathSaves && c.IsAlive; i++)
            {
                _log.LogStatus($"    {c.Name} suffers a failed death save ({row.label})");
                LoseLifePoint(c);
            }
        }

        // ── Injury effects in combat (VOL_INJURY_TABLE §3) ────────────────────

        /// <summary>Easy Prey / Finish It: the monster saves (Moxie, d20 11+ with its tier bonus) or spends its next action attacking `pc`.</summary>
        void ForceAttack(Combatant monster, Combatant pc, string why)
        {
            int pen = SavePenalty(monster, "Moxie");   // Darkness of the Void (VOL_RULES §12)
            bool ok = Combatant.RollSave(out int roll, monster.SaveBonus - pen);
            string sb = (monster.SaveBonus != 0 ? $" + {monster.SaveBonus}" : "") + (pen != 0 ? $" - {pen} (Moxie Save Penalty)" : "");
            _log.LogStatus($"      [{why.ToUpper()}] {monster.Name} Moxie save d20({roll}){sb} -> " +
                           (ok ? "saved" : $"fails: its next action is an attack on {pc.Name}"));
            if (!ok) monster.ForcedTarget = pc;
        }

        /// <summary>Left for Dead: every enemy ignores this Downed PC. Exaggerated wound: the creature that Downed it does.</summary>
        static bool Ignores(Combatant monster, Combatant pc)
            => pc.IsPlayerCharacter && pc.IsDowned && !monster.IsPlayerCharacter &&
               pc.Injuries.Any(i => i.Def.special == "LeftForDead" ||
                                    (i.Def.special == "ExaggeratedWound" && i.DownedBy == monster));

        /// <summary>Up from Downed with `pd` PD, Prone (Unexpected KO, KO+, Adrenaline rush). Ends every "until conscious" row.</summary>
        void ComeUp(Combatant c, int pd, string why)
        {
            if (!c.IsAlive || !c.IsDowned) return;
            c.CurrentPD = Mathf.Min(pd, c.MaxPD);
            ApplyCondition(c, "Prone", ConditionEnd.UntilStand, c);
            Count($"Injury: back up ({why})");
            _log.LogStatus($"    [{why.ToUpper()}] {c.Name} is back up with {c.CurrentPD} PD, Prone");
            ClearUntilConscious(c);
            _log.UpdateCombatant(c);
            Visual?.UpdateToken(c);
        }

        /// <summary>A PC that is up again loses every row that lasts "until conscious" or "this Downed" (and Left for Dead).</summary>
        void ClearUntilConscious(Combatant c)
        {
            if (c.IsDowned) return;
            int n = c.Injuries.RemoveAll(i => i.Def.tier == "UntilConscious" || i.Def.deathSaveScope == "ThisDowned" ||
                                              i.Def.special == "LeftForDead");
            if (n > 0) _log.LogStatus($"      {c.Name} is conscious: {n} 'until conscious' injur{(n == 1 ? "y ends" : "ies end")}");
        }

        /// <summary>Spend a Rally. Minor rows and Open wound end the moment a Rally is spent.</summary>
        void SpendRally(Combatant c)
        {
            c.Rallies--;
            if (_cur != null) StatsOf(c).RalliesSpent++;
            foreach (var i in c.Injuries.Where(i => i.Def.endsOnRally).ToList())
            {
                c.Injuries.Remove(i);
                _log.LogStatus($"      {c.Name} spends a Rally: {i.Def.label} ends");
            }
        }

        /// <summary>"+2 on your next save" (Ready for round two): used by the next save of any kind. Returns the bonus.</summary>
        int SaveBoon(Combatant c, List<string> why)
        {
            var b = c.Injuries.FirstOrDefault(i => i.Def.special == "BoonNextSave" && !i.Used);
            if (b == null) return 0;
            b.Used = true; c.Injuries.Remove(b);
            why.Add($"{b.Def.label} +2");
            return 2;
        }

        /// <summary>A save an injury row calls for (d20 11+). Moxie saves take Despair/Shaken; saves against Prone take Pulled thigh.</summary>
        bool InjurySave(Combatant c, string type, bool vsProne, string what, string detail = "")
        {
            var why = new List<string>();
            int mod = 0;
            if (type == "Moxie")
                foreach (var i in c.Injuries.Where(i => i.Def.moxieSaveMod != 0)) { mod += i.Def.moxieSaveMod; why.Add($"{i.Def.label} {i.Def.moxieSaveMod}"); }
            int typedPen = SavePenalty(c, type);
            if (typedPen != 0) { mod -= typedPen; why.Add($"{type} Save Penalty -{typedPen}"); }
            if (vsProne)
                foreach (var i in c.Injuries.Where(i => i.Def.proneSaveMod != 0)) { mod += i.Def.proneSaveMod; why.Add($"{i.Def.label} {i.Def.proneSaveMod}"); }
            mod += SaveBoon(c, why);
            bool ok = SaveRoll(c, mod + c.SaveBonus, $"vs {what}", out int roll);
            if (!ok) Count($"Injury: failed save ({what})");
            _log.LogStatus($"    [INJURY SAVE] {c.Name} {type} save vs {what}{detail}: d20({roll})" +
                           (why.Count > 0 ? $" {mod:+0;-0} ({string.Join(", ", why)})" : "") + $" -> {(ok ? "saved" : "fails")}");
            return ok;
        }

        /// <summary>Lose PD with no damage roll (Internal bleeding, Bleeding gut). A Downed PC makes a forced death save instead.</summary>
        void LosePD(Combatant c, int n, string why)
        {
            if (!c.IsAlive) return;
            if (c.IsDowned)
            {
                _log.LogStatus($"    {c.Name} bleeds while Downed ({why}): forced death save");
                DeathSave(c);
                if (!c.IsAlive) { _grid.Remove(c); Visual?.UpdateToken(c); }
                return;
            }
            c.CurrentPD = Mathf.Max(0, c.CurrentPD - n);
            _log.LogStatus($"    {c.Name} loses {n} PD ({why}) -> {c.CurrentPD}");
            if (c.CurrentPD == 0) { c.DownedBy = null; _log.LogDowned(c.Name); }
            _log.UpdateCombatant(c);
        }

        /// <summary>
        /// Start of a PC's turn, before anything else (also while Downed): Adrenaline rush, Internal bleeding,
        /// Open wound, expired Minor rows, and "until conscious" rows on a PC that is up again.
        /// </summary>
        void InjuryStartOfTurn(Combatant c)
        {
            if (!c.IsPlayerCharacter || c.Injuries.Count == 0) return;
            var ar = c.Injuries.FirstOrDefault(i => i.Def.special == "AdrenalineRush");
            if (ar != null && c.IsDowned) ComeUp(c, c.RallyValue, ar.Def.label);
            ClearUntilConscious(c);

            // Minor: 10 rounds (or a Rally, or the encounter's end)
            foreach (var i in c.Injuries.Where(i => i.Def.tier == "Minor" && i.Encounter == _cur.Index && _round >= i.Round + 10).ToList())
            {
                c.Injuries.Remove(i);
                _log.LogStatus($"    {c.Name}: {i.Def.label} ends (10 rounds)");
            }

            // Internal bleeding: −1 PD every round, no save; while Downed each point forces a death save
            foreach (var i in c.Injuries.Where(i => i.Def.special == "InternalBleeding").ToList())
            {
                if (!c.IsAlive) break;
                Count("Injury: internal bleeding tick");
                LosePD(c, 1, i.Def.label);
            }

            // Open wound: ongoing damage each turn while conscious, until a Rally is spent
            if (c.IsAlive && !c.IsDowned)
                foreach (var i in c.Injuries.Where(i => i.Def.ongoing != "").ToList())
                {
                    var parts = i.Def.ongoing.Split(' ');
                    int dmg = Dice.Roll(parts[0]);
                    _log.LogStatus($"    [{i.Def.label.ToUpper()}] {c.Name} takes {i.Def.ongoing} = {dmg}");
                    ApplyDamage(c, dmg, parts[1], false, null, i.Def.label, false);
                    if (c.IsDowned || !c.IsAlive) break;
                }
        }

        /// <summary>
        /// The start of a conscious PC's acting turn: the "start of turn" saves (Broken rib, Flee, Freeze,
        /// Paranoia, Seek cover, Berserk, Crotch hit), Blood in eyes wiped, Catatonic. False = the turn is over.
        /// </summary>
        bool InjuryTurnStart(Combatant c, TurnBudget turn)
        {
            c.SpeedZero = false;
            _movedThisTurn = 0; _proneMoveChecked = false;
            if (c.Injuries.Count == 0) return true;

            foreach (var i in c.Injuries.Where(i => i.Def.special == "WipeOnTurn").ToList())
            {
                c.Injuries.Remove(i);
                _log.LogStatus($"    {c.Name} wipes the blood from their eyes ({i.Def.label} ends)");
            }

            if (c.Injuries.Any(i => i.Def.special == "Catatonic"))
            {
                _log.LogStatus($"    {c.Name} is Catatonic: Speed 0, no actions but Defend");
                if (turn.CanUseStandard) { turn.SpendStandard(); UseDefend(c); }
                return false;
            }

            foreach (var i in c.Injuries.Where(i => i.Def.saveTrigger == "TurnStart").ToList())
            {
                if (i.Def.nextTurnOnly) c.Injuries.Remove(i);   // "next turn only": this is that turn
                bool ok = InjurySave(c, i.Def.saveType, false, i.Def.label);
                if (ok)
                {
                    if (i.Def.endsOnSave) { c.Injuries.Remove(i); _log.LogStatus($"      {i.Def.label} ends"); }
                    continue;
                }
                var nearestFoe = _grid.GetNearest(c, _all.Where(e => e.IsAlive && !e.IsDowned && e.IsPlayerCharacter != c.IsPlayerCharacter).ToList());
                switch (i.Def.onFail)
                {
                    case "OneAction":
                        turn.Actions = Mathf.Min(turn.Actions, 1);
                        _log.LogStatus($"      {c.Name}: a Standard or a Move this turn, not both");
                        break;
                    case "SpeedZero":
                        c.SpeedZero = true;
                        _log.LogStatus($"      {c.Name}: Speed 0 this turn");
                        break;
                    case "FearedOfEnemies":
                    case "FleeEnemies":
                        if (nearestFoe == null) break;
                        c.AddCondition(new ActiveCondition { Name = "Feared", Ends = ConditionEnd.EndOfTurn, Source = nearestFoe, TimedBy = c });
                        _log.LogStatus($"      {c.Name} is Feared of {nearestFoe.Name} this turn");
                        if (i.Def.onFail == "FleeEnemies" && turn.CanUseStandard)
                        {
                            turn.SpendStandard();
                            _log.LogStatus($"      {c.Name} spends the turn moving away");
                        }
                        break;
                    case "AttackNearest":
                        turn.AttackNearest = true;
                        break;
                }
            }
            return true;
        }

        /// <summary>After each attack a PC makes (Bleeding gut, Bruised kidney).</summary>
        void InjuryAfterAttack(Combatant c)
        {
            if (!c.IsPlayerCharacter || !c.IsAlive || c.IsDowned) return;
            foreach (var i in c.Injuries.Where(i => i.Def.saveTrigger == "AfterAttack").ToList())
                if (!InjurySave(c, i.Def.saveType, i.Def.onFail == "Prone", i.Def.label)) InjuryFail(c, i.Def);
        }

        /// <summary>After each Standard Action a PC takes this turn (Busted kidney).</summary>
        void InjuryAfterStandards(Combatant c, int standards)
        {
            for (int n = 0; n < standards; n++)
                foreach (var i in c.Injuries.Where(i => i.Def.saveTrigger == "AfterStandard").ToList())
                {
                    if (!c.IsAlive || c.IsDowned) return;
                    if (!InjurySave(c, i.Def.saveType, i.Def.onFail == "Prone", i.Def.label)) InjuryFail(c, i.Def);
                }
        }

        void InjuryFail(Combatant c, InjuryDef row)
        {
            if (row.onFail == "Prone" && !c.HasCondition("Prone"))
            {
                ApplyCondition(c, "Prone", ConditionEnd.UntilStand, c);
                _log.LogCondition(c.Name, $"Prone ({row.label})");
            }
            else if (row.onFail == "LosePD") LosePD(c, 1, row.label);
        }

        /// <summary>Lose a leg / Broken leg: moving more than N spaces in a turn = a save or Prone (checked once per turn, after the move).</summary>
        void InjuryAfterMove(Combatant c, int spaces)
        {
            if (c != _actor || !c.IsPlayerCharacter) return;
            _movedThisTurn += spaces;
            // Void Step: +N AD until the start of your next turn once you have moved M+ spaces this turn (VOL_RULES §12)
            if (c.MoveDefenseBonus > 0 && _movedThisTurn >= c.MoveDefenseSpaces && !c.HasCondition("AD Bonus (Void Step)"))
            {
                var vs = ApplyCondition(c, "AD Bonus (Void Step)", ConditionEnd.StartOfTurn, c, c.MoveDefenseBonus);
                _log.LogCondition(c.Name, vs + EndText(vs) + $" — moved {_movedThisTurn} this turn");
            }
            if (c.Injuries.Count == 0) return;
            if (_proneMoveChecked) return;
            var row = c.Injuries.Select(i => i.Def).Where(d => d.proneOnMoveOver > 0 && _movedThisTurn > d.proneOnMoveOver)
                                .OrderBy(d => d.proneOnMoveOver).FirstOrDefault();
            if (row == null) return;
            _proneMoveChecked = true;
            if (!InjurySave(c, row.saveType, true, row.label, $" (moved {_movedThisTurn})"))
            {
                ApplyCondition(c, "Prone", ConditionEnd.UntilStand, c);
                _log.LogCondition(c.Name, $"Prone ({row.label})");
            }
        }

        /// <summary>
        /// Attack-roll modifiers from injuries and boons: the attacker's penalties (all / ranged / weapon / POW /
        /// AGI) and "next attack" boons; the target's boons against its next attacker. One-shot boons are used here.
        /// </summary>
        int InjuryAttackMod(Combatant attacker, Combatant target, CombatAbility ability, string atkStat, List<string> why, bool consume = true)
        {
            int mod = 0;
            void Add(int n, string w) { if (n == 0) return; mod += n; why.Add($"{w} {n:+0;-0}"); }
            foreach (var i in attacker.Injuries.ToList())
            {
                var d = i.Def;
                Add(d.attackMod, d.label);
                if (ability.IsRanged) Add(d.rangedAttackMod, d.label);
                if (attacker.IsPlayerCharacter && ability.WeaponDieCount > 0) Add(d.weaponAttackMod, d.label);
                if (atkStat == "POW") Add(d.powAttackMod, d.label);
                if (atkStat == "AGI") Add(d.agiAttackMod, d.label);
                if (d.special == "BoonNextAttack" || (d.special == "BoonVsDowner" && i.DownedBy == target))
                { Add(2, d.label); if (consume) attacker.Injuries.Remove(i); }
            }
            foreach (var i in target.Injuries.ToList())
                if (i.Def.special == "BoonNextAttackAgainst" || (i.Def.special == "BoonDownerPenalty" && i.DownedBy == attacker))
                { Add(-2, $"{target.Name}'s {i.Def.label}"); if (consume) target.Injuries.Remove(i); }
            return mod;
        }

        /// <summary>New phobia: at the start of an encounter with the feared creature type, a Moxie save or Feared of it (save ends).</summary>
        void PhobiaChecks(List<Combatant> party, List<Combatant> enemies)
        {
            foreach (var c in party.Where(p => p.IsAlive && !p.IsDowned))
                foreach (var i in c.Injuries.Where(i => i.Def.special == "Phobia" && i.PhobiaOf != null).ToList())
                {
                    var feared = enemies.Where(e => e.IsAlive && e.CreatureType == i.PhobiaOf).ToList();
                    if (feared.Count == 0) continue;
                    if (InjurySave(c, i.Def.saveType, false, i.Def.label, $" ({i.PhobiaOf})")) continue;
                    var src = _grid.GetNearest(c, feared);
                    c.AddCondition(new ActiveCondition { Name = "Feared", Ends = ConditionEnd.SaveEnds, Source = src });
                    _log.LogCondition(c.Name, $"Feared of {src.Name} (save ends) — {i.Def.label}");
                }
        }

        /// <summary>The end of an encounter: Minor and "until Between Encounters" rows end; boons end after the next encounter.</summary>
        void InjuryEndOfEncounter(Combatant c)
        {
            int idx = _cur?.Index ?? 0;
            foreach (var i in c.Injuries.Where(i => i.Def.tier is "Minor" or "BetweenEncounters" ||
                                                    (i.Def.tier is "Boon" or "NextEncounter" && idx >= i.Encounter + 1)).ToList())
            {
                c.Injuries.Remove(i);
                _log.LogStatus($"  {c.Name}: {i.Def.label} ends (end of encounter)");
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        /// <param name="max">Crit: every die at its maximum instead of rolled (VoL §3).</param>
        int RollDamage(Combatant a, CombatAbility ab, bool max = false)
        {
            int t = 0;
            string die = ab.DieFor(a);   // a [W] attack: the wielder's weapon (VoL §12)
            for (int i = 0; i < ab.WeaponDieCount; i++) t += max ? Dice.Max(die) : RollDie(die);
            if (!string.IsNullOrEmpty(ab.DamageStat))  t += GetStat(a, ab.DamageStat);
            if (!string.IsNullOrEmpty(ab.DamageStat2)) t += GetStat(a, ab.DamageStat2);
            if (!string.IsNullOrEmpty(ab.BonusDice))   t += max ? Dice.Max(ab.BonusDice) : RollDie(ab.BonusDice);
            t += ab.FlatDamageBonus;   // monsters (VoL §2)
            t += EnemiesWithinBonus(a, ab);
            return Mathf.Max(1, t);
        }

        /// <summary>Jailbreak: +1 damage per living enemy within the user's [stat] spaces (BonusPerEnemyWithin).</summary>
        int EnemiesWithinBonus(Combatant a, CombatAbility ab)
        {
            if (string.IsNullOrEmpty(ab.BonusPerEnemyWithin) || !_grid.TryGetPosition(a, out var at)) return 0;
            int r = GetStat(a, ab.BonusPerEnemyWithin);
            return _all.Count(o => o.IsAlive && o.IsPlayerCharacter != a.IsPlayerCharacter &&
                                   _grid.TryGetPosition(o, out var op) && op.DistanceTo(at) <= r);
        }

        /// <summary>Crit chance in percent: PCs 5 + floor((CUN × 2) ÷ 7) (VoL §3; 15 at the attribute
        /// ceiling); monsters a flat 5 (VoL §2).</summary>
        int CritChancePercent(Combatant a, CombatAbility ab = null)
            => a.IsPlayerCharacter ? 5 + (GetStat(a, "CUN") * 2) / 7 + (ab == null ? 0 : a.WeaponPassivesFor(ab).Sum(p => p.CritBonus)) : 5;

        /// <summary>NdM rolls N dice of M sides (Dice.Roll); empty = 0; anything else throws.</summary>
        int RollDie(string die) => Dice.Roll(die);

        /// <summary>An attribute as read in combat: the base value plus condition modifiers (Fatigued, Deafened).</summary>
        /// <summary>
        /// An attribute as read in combat, with condition modifiers. A condition or injury penalty never
        /// takes an attribute below 1 (VoL §8, RULED 2026-12-16).
        /// </summary>
        int GetStat(Combatant c,string s)
        {
            int b = s switch{"POW"=>c.POW,"AGI"=>c.AGI,"STA"=>c.STA,"INT"=>c.INT,"CUN"=>c.CUN,"PER"=>c.PER,_=>1};
            int m = c.ConditionStatMod(s);
            return m < 0 ? Mathf.Max(Mathf.Min(b, 1), b + m) : b + m;
        }

        /// <param name="attacker">If given: Prone gives +2 to all defenses against a non-adjacent attacker (VoL §7).</param>
        int GetDefense(Combatant c, string d, Combatant attacker = null)
        {
            int baseVal = d switch
            {
                "AD"     => c.AD,
                "Reflex" => c.Reflex,
                "Moxie"  => c.Moxie,
                "Metal"  => c.Metal,
                _        => c.AD
            };

            // "<Defense> Bonus" conditions (Fold Space: AD Bonus 2 until the end of your next turn)
            // (each source has its own name — "AD Bonus", "AD Bonus (Void Step)" — so they stack: VOL_RULES §12 Fold Space + Void Step)
            baseVal += c.Conditions.Where(x => x.Name == $"{d} Bonus" || x.Name.StartsWith($"{d} Bonus (")).Sum(x => x.Value);
            if (d == "AD") baseVal += c.Buffs.Sum(b => b.Ability.BuffAdBonus);

            if (attacker != null && c.HasCondition("Prone") && !_grid.IsInMeleeRange(attacker, c, 1))
                baseVal += 2;

            // Defiance: +2 to all four defenses until the start of the user's next turn
            baseVal += c.GetCondition("Defiance")?.Value ?? 0;
            // DEFEND: +4 to all four defenses until the start of the user's next turn (VoL §5)
            baseVal += c.GetCondition("Defending")?.Value ?? 0;
            // Deafened: −2 AD (VoL_Conditions)
            if (d == "AD" && c.HasCondition("Deafened")) baseVal -= 2;

            return baseVal;
        }

        /// <summary>
        /// Dice in a damage formula: the first group sets WeaponDieCount × WeaponDie
        /// ("2d8 + POW" → 2 × d8), a second group goes to BonusDice. No dice = no dice rolled.
        /// </summary>
        static void SetDice(CombatAbility ab, string formula)
        {
            var groups = Dice.FindAll(formula);
            if (groups.Count > 2)
                throw new System.FormatException($"More than two dice groups in '{formula}'");
            ab.WeaponDieCount = groups.Count > 0 ? groups[0].count : 0;
            ab.WeaponDie      = groups.Count > 0 ? "d" + groups[0].sides : null;
            ab.BonusDice      = groups.Count > 1 ? $"{groups[1].count}d{groups[1].sides}" : null;
        }
        static readonly System.Text.RegularExpressions.Regex RangeText =
            new System.Text.RegularExpressions.Regex(@"\b[Rr]ange (\d+)");

        static readonly System.Text.RegularExpressions.Regex UntilEndOfNextTurn =
            new System.Text.RegularExpressions.Regex(@"until (the )?end of .*next turn",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex UntilStartOfNextTurn =
            new System.Text.RegularExpressions.Regex(@"until (the )?start of .*next turn",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>
        /// How a monster ability's condition ends: a stated "until the end/start of [the monster]'s next
        /// turn", else save ends (also when the text says "(save ends)" or says nothing).
        /// </summary>
        static ConditionEnd StatedConditionEnd(EnemyAbilityEntry e)
        {
            string d = e.description ?? "";
            if (UntilEndOfNextTurn.IsMatch(d))   return ConditionEnd.EndOfTurn;
            if (UntilStartOfNextTurn.IsMatch(d)) return ConditionEnd.StartOfTurn;
            return ConditionEnd.SaveEnds;
        }

        static readonly System.Text.RegularExpressions.Regex OngoingText =
            new System.Text.RegularExpressions.Regex(@"\bOngoing (\d+|POW|AGI|STA|INT|CUN|PER) (\w+) damage");

        /// <summary>
        /// "Ongoing 10 Poison damage (save ends)" / "Ongoing INT Acid damage" in a monster ability's
        /// description becomes its ongoing damage (VoL §7: save ends). The type must be one of the 14.
        /// </summary>
        static void SetStatedOngoing(CombatAbility ab, EnemyAbilityEntry e, EnemyDef def)
        {
            var m = OngoingText.Match(e.description ?? "");
            if (!m.Success) return;
            ab.OngoingDamageType = DamageTypes.Require(m.Groups[2].Value, $"{def.defName} '{e.name}' ongoing damage");
            // A stated number stands; an attribute ("Ongoing INT Acid") means the monster's own (VoL §2).
            if (int.TryParse(m.Groups[1].Value, out int n)) ab.OngoingDamageFlat = n;
            else ab.OngoingDamageStat = m.Groups[1].Value;
        }

        /// <summary>A monster ability's reach: "Range N" in its attack formula or description, else melee (1).</summary>
        static int StatedRange(EnemyAbilityEntry e)
        {
            var m = RangeText.Match((e.attackFormula ?? "") + " " + (e.description ?? ""));
            return m.Success ? int.Parse(m.Groups[1].Value) : 1;
        }

        /// <summary>
        /// The damage type(s) of a monster ability, from the types EnemyDef checked at load.
        /// Several types are joined ("Fire · Poison"); resistance then needs every one (VoL §4).
        /// </summary>
        static string AttackDamageType(EnemyAbilityEntry e) => DamageMath.Join(e.damageTypes);

        // ── Builders ──────────────────────────────────────────────────────────

        List<Combatant> BuildParty(bool selfChecks = true)
        {
            if (selfChecks)
            {
                CharacterBuilder.SelfCheck();   // each PcDef's <selfCheck> levels; all PCs valid at L1–32
                DamageMath.SelfCheck();         // §4 resistance / Vulnerable / Shielding arithmetic
                MonsterMath.SelfCheck();        // §2 band tax, Action Recovery, monster Defiance
                AuraMath.SelfCheck();           // §2 aura stacking
                InjuryTable.SelfCheck();        // §8 one InjuryDef per d89 row
            }
            var party = new List<Combatant>
            {
                CharacterBuilder.Build("Pc_Vorn"),
                CharacterBuilder.Build("Pc_Grukka"),
                CharacterBuilder.Build("Pc_Mosskin"),
                CharacterBuilder.Build("Pc_Skarrix")
            };
            foreach (var c in party)
                foreach (var ab in c.AtWills.Concat(c.CooldownAbilities))
                    if (!_runAbilities.Contains((c.Name, ab.Name))) _runAbilities.Add((c.Name, ab.Name));
            // Heroic Opportunities: 1 per Expedition for a PC (VoL §9) — the sim's run is the Expedition
            foreach (var c in party) c.HeroicOpportunities = 1;
            // AbilityDef checks the damage types at load; checked again on the built PCs ("" = deals no typed damage)
            foreach (var c in party)
                foreach (var ab in c.AtWills.Concat(c.CooldownAbilities))
                {
                    foreach (var ty in DamageMath.Types(ab.DamageTypeFor(c)))
                        DamageTypes.Require(ty, $"{c.Name} '{ab.Name}'");
                    if (!string.IsNullOrEmpty(ab.OngoingDamageType))
                        DamageTypes.Require(ab.OngoingDamageType, $"{c.Name} '{ab.Name}' ongoing damage");
                }
            return party;
        }

        List<Combatant> BuildEncounter()
        {
            var enemies = new List<Combatant>();

            // Level 11 Normal encounter — 2400 EP
            // 1 Champion Elite (1200) + 2 Veteran Spitters (600 each) = 2400
            var eliteDef   = DefDatabase<EnemyDef>.GetNamed("Instar_Soldier_T3_Elite");
            var spitterDef = DefDatabase<EnemyDef>.GetNamed("Instar_Spitter_T3_Standard");
            var soldierDef = DefDatabase<EnemyDef>.GetNamed("Instar_Soldier_T3_Standard");

            if (eliteDef   != null) enemies.Add(BuildEnemy(eliteDef,   "Champion-1"));
            if (spitterDef != null) enemies.Add(BuildEnemy(spitterDef, "Spitter-1"));
            if (spitterDef != null) enemies.Add(BuildEnemy(spitterDef, "Spitter-2"));

            return enemies;
        }

        Combatant BuildEnemy(EnemyDef def, string name)
        {
            // VoL §2: defenses, PD, attack and damage from level + role + tier (MonsterMath), never
            // from attributes. The attributes are real and used wherever a rule or ability names them
            // ("Ongoing INT Acid"). The def's defenses and pd are flavour. Monsters have no Life
            // Points (VoL §8, RULED 2026-12-16): at 0 PD they die.
            // Initiative: no monster rule yet (VOL_RULES §2) — d20 + 0 (FLAGGED, R24).
            var c = new Combatant
            {
                Name = name, Role = def.role, IsPlayerCharacter = false, AIBehaviour = def.aiBehaviour,
                CreatureType = System.Text.RegularExpressions.Regex.Replace(def.label ?? def.defName, @"\s*\(.*\)\s*$", ""),
                IsMinion = def.IsMinion, IsPrime = def.IsPrime, Level = def.level, Tier = def.enemyType,
                POW = def.pow, AGI = def.agi, STA = def.sta, INT = def.intel, CUN = def.cun, PER = def.per,
                Initiative = 0,
                AD     = MonsterMath.ActiveDefense(def.role, def.level),
                Reflex = MonsterMath.Defense(def.role, def.level, "Reflex"),
                Metal  = MonsterMath.Defense(def.role, def.level, "Metal"),
                Moxie  = MonsterMath.Defense(def.role, def.level, "Moxie"),
                Speed  = def.speed,
            };
            c.MaxPD = c.CurrentPD = MonsterMath.PD(def.role, def.level, def.enemyType);
            c.HeroicOpportunities = MonsterMath.HeroicOpportunities(def.enemyType);   // per encounter (VoL §9)
            c.HasMonsterDefiance  = def.defiance;                                     // only if the block carries it (VoL §2)
            foreach (var a in def.auras)
                c.Auras.Add(new Aura { Name = a.name, Radius = a.radius, Damage = a.damage, DamageType = a.damageType, Binary = a.binary, Owner = c });
          foreach(var kvp in def.resistances) c.Resistances[kvp.Key]=kvp.Value;
          foreach(var a in def.atWillAbilities){var ab=ParseAbility(a,def,0);if(ab!=null)c.AtWills.Add(ab);}
          foreach(var a in def.rechargeAbilities){var ab=ParseAbility(a,def,a.cooldown);if(ab!=null)c.CooldownAbilities.Add(ab);}
          foreach(var a in def.triggeredAbilities) c.Triggered.Add(ParseTriggered(a, def));   // VoL §5
          return c;
        }

        static readonly System.Text.RegularExpressions.Regex AreaText =
            new System.Text.RegularExpressions.Regex(@"\b(Burst|Blast)\s+\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>
        /// Monster damage (VoL §2): the formula keeps its dice; the attribute modifier is replaced by a flat
        /// number so the average equals MonsterMath.DamagePerHit (floor). A Minion deals half, flat, no dice.
        /// </summary>
        static void SetMonsterDamage(CombatAbility ab, EnemyDef def, bool recharge)
        {
            if (!(ab.WeaponDieCount > 0 || !string.IsNullOrEmpty(ab.DamageStat) || def.IsMinion)) return; // no damage line
            float target = MonsterMath.DamagePerHit(def.role, def.level, def.enemyType, recharge, ab.MultiTarget, ab.IsRanged);
            ab.DamageStat = null;
            if (def.IsMinion)
            {
                ab.WeaponDieCount = 0; ab.WeaponDie = null; ab.BonusDice = null;
                ab.FixedDamage = Mathf.Max(1, Mathf.FloorToInt(target));
                return;
            }
            float dice = 0;
            if (ab.WeaponDieCount > 0 && Dice.TryParse(ab.WeaponDie, out _, out int s1)) dice += ab.WeaponDieCount * (s1 + 1) / 2f;
            if (!string.IsNullOrEmpty(ab.BonusDice) && Dice.TryParse(ab.BonusDice, out int n2, out int s2)) dice += n2 * (s2 + 1) / 2f;
            ab.FlatDamageBonus = Mathf.FloorToInt(target - dice);
        }

        /// <param name="cooldown">0 = at-will; N = CD N (starts the encounter ready).</param>
        CombatAbility ParseAbility(EnemyAbilityEntry e, EnemyDef def, int cooldown)
        {
            var ab = new CombatAbility
            {
                Name         = e.name,
                CooldownType = cooldown > 0 ? $"CD{cooldown}" : "AtWill",
                Description  = e.description,
                Range        = StatedRange(e),
                Kind         = StatedRange(e) > 1 ? AttackKind.Ranged : AttackKind.Melee,
                ConditionEnds= StatedConditionEnd(e),
                DamageType   = def.IsMinion ? def.minionDamageType : ""
            };
            ab.MultiTarget = AreaText.IsMatch(e.description ?? "") || AreaText.IsMatch(e.attackFormula ?? "");
            SetStatedOngoing(ab, e, def);

            // Parse attack formula "AGI vs AD"
            if (!string.IsNullOrEmpty(e.attackFormula) && e.attackFormula.Contains(" vs "))
            {
                var pts = e.attackFormula.Split(new[]{" vs "}, System.StringSplitOptions.None);
                ab.AttackStat    = pts[0].Trim().Split(' ')[0];
                ab.TargetDefense = pts.Length > 1 ? pts[1].Trim().Split(' ')[0] : "AD";
            }

            // Parse damage formula — if empty, fall back to first at-will ability's stats
            // This fixes Coordinated Assault which makes a "free Blade Strike" but has no formula
            if (!string.IsNullOrEmpty(e.damageFormula) && !def.IsMinion)
            {
                SetDice(ab, e.damageFormula);
                ab.DamageStat     = DamageFormula.Stat(e.damageFormula);
                ab.DamageType     = AttackDamageType(e);
            }
            else if (!def.IsMinion && def.atWillAbilities.Count > 0)
            {
                // Recharge ability with no formula — use first at-will as template
                var template = def.atWillAbilities[0];
                if (!string.IsNullOrEmpty(template.damageFormula))
                {
                    SetDice(ab, template.damageFormula);
                    ab.DamageStat     = DamageFormula.Stat(template.damageFormula);
                    ab.DamageType     = AttackDamageType(template);
                    // Also use template attack formula if this ability has none
                    if (string.IsNullOrEmpty(ab.AttackStat) &&
                        !string.IsNullOrEmpty(template.attackFormula) &&
                        template.attackFormula.Contains(" vs "))
                    {
                        var pts = template.attackFormula.Split(new[]{" vs "}, System.StringSplitOptions.None);
                        ab.AttackStat    = pts[0].Trim().Split(' ')[0];
                        ab.TargetDefense = pts.Length > 1 ? pts[1].Trim().Split(' ')[0] : "AD";
                    }
                }
            }

            foreach (var fx in e.effects)
            {
                if (fx.StartsWith("ApplyCondition_"))
                    ab.ConditionApplied = fx.Replace("ApplyCondition_", "");
                else if (fx.StartsWith("Push") || fx.StartsWith("Pull") || fx.StartsWith("Slide"))
                    ab.ForcedMovement = fx;
            }
            SetMonsterDamage(ab, def, recharge: cooldown > 0);
            return ab;
        }
    }

    // ── Results (headless summary) ────────────────────────────────────────────

    public class EncounterResult
    {
        public int    Index;
        /// <summary>The battlemap this encounter was fought on (terrain pass 1).</summary>
        public BattleMap Map;
        /// <summary>"Party", "Enemies", or "None (round limit)" (the log still says PARTY DEFEATED for the last).</summary>
        public string Winner = "None (round limit)";
        /// <summary>Last round started.</summary>
        public int    Rounds;
        public List<CombatantResult>    Combatants       = new List<CombatantResult>();
        /// <summary>PD actually lost by targets (after resistance and shielding), by ability name.</summary>
        public Dictionary<string, int>  DamageByAbility  = new Dictionary<string, int>();
        /// <summary>Every damage application that left 0 or 1 PD of damage.</summary>
        public List<LowDamageAttack>    LowDamageAttacks = new List<LowDamageAttack>();
        /// <summary>How often each special action fired: triggered abilities, Heroic Opportunities, Defend, collisions.</summary>
        public Dictionary<string, int>  Events           = new Dictionary<string, int>();
        /// <summary>Per creature (by name): damage, Rallies, attack rolls, ability uses this encounter.</summary>
        public Dictionary<string, CombatStats> Stats     = new Dictionary<string, CombatStats>();
    }

    public class CombatStats
    {
        public string Side;
        /// <summary>PD actually removed from enemies / from this creature (after resistance and Shielding; no overkill).</summary>
        public int DamageDealt, DamageTaken, RalliesSpent;
        /// <summary>Attack rolls made and hit (each area counts once: one roll); "VsStanding" = the target was not Downed.</summary>
        public int Attacks, Hits, AttacksVsStanding, HitsVsStanding;
        public Dictionary<string, int> AbilityUses = new Dictionary<string, int>();
    }

    public class CombatantResult
    {
        public string Name, Side, Status;
        public int    FinalPD, MaxPD, Rallies;

        public static CombatantResult From(Combatant c) => new CombatantResult
        {
            Name    = c.Name,
            Side    = c.IsPlayerCharacter ? "Party" : "Enemy",
            Status  = !c.IsAlive ? "Dead" : c.IsDowned ? "Downed" : "Up",
            FinalPD = c.CurrentPD,
            MaxPD   = c.MaxPD,
            Rallies = c.Rallies,
        };
    }

    public class InjuryRecord
    {
        public int    Encounter, Round, Row;
        public string Pc, Name, Tier;
        public bool   SimImplemented;
    }

    public class PcDeathRecord
    {
        public int    Encounter, Round;
        public string Pc, Cause;
    }

    public class LowDamageAttack
    {
        public int    Round;
        public string Attacker, Target, Ability, DamageType;
        public int    Raw, Resisted, Absorbed, Dealt;
        public bool   OnHit;
    }
}
