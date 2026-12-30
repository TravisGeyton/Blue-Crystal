using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BlueCrystal.Combat;
using BlueCrystal.Database;
using UnityEngine;

namespace BlueCrystal.Sim
{
    /// <summary>
    /// Headless combat simulation for Unity batch mode:
    ///
    ///   Unity.exe -batchmode -nographics -quit -projectPath &lt;root&gt;
    ///             -executeMethod BlueCrystal.Sim.Headless.Main
    ///             [-encounterCount N] [-seed N] [-outDir path] [-resetBetweenEncounters]
    ///             [-biome Forest|Forest+Marsh|Forest+Marsh:20] [-map name-or-path]
    ///
    /// Writes &lt;outDir&gt;/run_&lt;timestamp&gt;_seed&lt;seed&gt;/combat_log.txt and summary.json,
    /// and prints "SUMMARY_PATH=&lt;path&gt;" to the Unity log. See docs/HEADLESS.md.
    /// </summary>
    public static class Headless
    {
        public const string SummaryMarker = "SUMMARY_PATH=";

        public static void Main()
        {
            int exitCode;
            try
            {
                var summary = Run(Environment.GetCommandLineArgs());
                Debug.Log(SummaryMarker + summary);
                exitCode = 0;
            }
            catch (Exception ex)
            {
                Debug.LogError("[BlueCrystal.Sim] Headless run failed: " + ex);
                exitCode = 1;
            }
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(exitCode);
#endif
        }

        /// <summary>Run the simulation for the given command line; returns the summary.json path.</summary>
        public static string Run(string[] args)
        {
            int encounterCount = IntArg(args, "-encounterCount", 10);
            int seedRequested  = IntArg(args, "-seed", 0);
            bool reset         = args.Any(a => string.Equals(a, "-resetBetweenEncounters", StringComparison.OrdinalIgnoreCase));
            string biome       = StringArg(args, "-biome", "");
            string map         = StringArg(args, "-map", "");
            // Test only: a scripted "human" plays the PCs through the player-control command path (HumanBot)
            bool humanBot      = args.Any(a => string.Equals(a, "-humanbot", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(biome) && !string.IsNullOrEmpty(map))
                throw new ArgumentException("Give -biome (generate a map per encounter) or -map (one map file), not both");
            string outRoot     = StringArg(args, "-outDir",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                             "BlueCrystal", "CombatLogs", "headless"));
            if (encounterCount < 1) throw new ArgumentException("-encounterCount must be at least 1");

            // Seed 0 = random, but pick and record a concrete seed so the run can be replayed.
            int seedUsed = seedRequested != 0 ? seedRequested : NewSeed();
            UnityEngine.Random.InitState(seedUsed);

            string runDir = Path.Combine(outRoot,
                $"run_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_seed{seedUsed}");
            Directory.CreateDirectory(runDir);
            string logPath     = Path.Combine(runDir, "combat_log.txt");
            string summaryPath = Path.Combine(runDir, "summary.json");

            AIBehaviourRegistry.RegisterDefaults();
            DefLoader.LoadAll();
            if (DefLoader.Errors.Count > 0)
                throw new InvalidOperationException(
                    $"{DefLoader.Errors.Count} def load error(s):\n  " + string.Join("\n  ", DefLoader.Errors));

            CombatRunner runner;
            using (var log = new FileCombatLog(logPath))
            {
                runner = new CombatRunner(log, animate: false)
                {
                    SimulationCount = encounterCount,
                    LoadDefs        = false,   // loaded above
                    ResetBetweenEncounters = reset,
                    BiomeSpec       = biome,
                    MapName         = map,
                    MapSeedBase     = seedUsed,   // map seed = seed × 1000 + encounter
                    MapOutDir       = runDir,     // generated maps saved as map_encNN.xml
                };
                if (humanBot) runner.Human = new HumanPlayer { Bot = HumanBot.Next };
                runner.RunSync();
            }

            File.WriteAllText(summaryPath,
                SummaryJson(runner, encounterCount, seedRequested, seedUsed, logPath),
                new UTF8Encoding(false));
            return summaryPath;
        }

        static int NewSeed()
        {
            var rng = new System.Random(Guid.NewGuid().GetHashCode());
            int s;
            do s = rng.Next(int.MinValue, int.MaxValue); while (s == 0);
            return s;
        }

        // ── Command line ──────────────────────────────────────────────────────

        static string StringArg(string[] args, string name, string fallback)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return fallback;
        }

        static int IntArg(string[] args, string name, int fallback)
        {
            var s = StringArg(args, name, null);
            if (s == null) return fallback;
            if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                throw new ArgumentException($"{name} expects an integer, got '{s}'");
            return v;
        }

        // ── summary.json (hand-written: JsonUtility can't do dictionaries) ────

        static string SummaryJson(CombatRunner runner, int requested, int seedRequested, int seedUsed, string logPath)
        {
            var j = new JsonWriter();
            j.Open('{');
            j.Prop("seedRequested", seedRequested);
            j.Prop("seedUsed", seedUsed);
            j.Prop("encountersRequested", requested);
            j.Prop("encountersRun", runner.Results.Count);
            j.Prop("mode", runner.ResetBetweenEncounters ? "resetBetweenEncounters" : "carryOver");
            if (runner.Human != null) j.Prop("pcControl", "humanbot");
            j.Prop("biome", runner.BiomeSpec);
            j.Prop("map", runner.MapName);
            j.Prop("logFile", logPath);

            j.Key("encounters"); j.Open('[');
            foreach (var e in runner.Results)
            {
                j.Open('{');
                j.Prop("index", e.Index);
                j.Prop("winner", e.Winner);
                j.Prop("rounds", e.Rounds);
                if (e.Map != null)
                {
                    j.Key("map"); j.Open('{');
                    j.Prop("name", e.Map.Name);
                    j.Prop("biome", e.Map.Biome);
                    j.Prop("secondaryBiome", e.Map.SecondaryBiome);
                    j.Prop("mixPercent", e.Map.MixPercent);
                    j.Prop("water", e.Map.Water);
                    j.Prop("seed", e.Map.Seed);
                    j.Prop("width", e.Map.Width);
                    j.Prop("height", e.Map.Height);
                    j.Close('}');
                }

                j.Key("combatants"); j.Open('[');
                foreach (var c in e.Combatants) WriteCombatant(j, c);
                j.Close(']');

                j.Key("damageByAbility"); j.Open('{');
                foreach (var kv in e.DamageByAbility.OrderByDescending(kv => kv.Value))
                    j.Prop(kv.Key, kv.Value);
                j.Close('}');

                j.Key("events"); j.Open('{');
                foreach (var kv in e.Events.OrderBy(kv => kv.Key))
                    j.Prop(kv.Key, kv.Value);
                j.Close('}');

                j.Key("stats"); j.Open('{');
                foreach (var kv in e.Stats.OrderBy(kv => kv.Key))
                {
                    var s = kv.Value;
                    j.Key(kv.Key); j.Open('{');
                    j.Prop("side", s.Side);
                    j.Prop("damageDealt", s.DamageDealt);
                    j.Prop("damageTaken", s.DamageTaken);
                    j.Prop("ralliesSpent", s.RalliesSpent);
                    j.Prop("attacks", s.Attacks);
                    j.Prop("hits", s.Hits);
                    j.Prop("attacksVsStanding", s.AttacksVsStanding);
                    j.Prop("hitsVsStanding", s.HitsVsStanding);
                    j.Key("abilityUses"); j.Open('{');
                    foreach (var u in s.AbilityUses.OrderBy(u => u.Key)) j.Prop(u.Key, u.Value);
                    j.Close('}');
                    j.Close('}');
                }
                j.Close('}');

                j.Key("lowDamageAttacks"); j.Open('[');
                foreach (var a in e.LowDamageAttacks)
                {
                    j.Open('{');
                    j.Prop("round", a.Round);
                    j.Prop("attacker", a.Attacker);
                    j.Prop("target", a.Target);
                    j.Prop("ability", a.Ability);
                    j.Prop("damageType", a.DamageType);
                    j.Prop("raw", a.Raw);
                    j.Prop("resisted", a.Resisted);
                    j.Prop("absorbedByShielding", a.Absorbed);
                    j.Prop("dealt", a.Dealt);
                    j.Prop("onHit", a.OnHit);
                    j.Close('}');
                }
                j.Close(']');
                j.Close('}');
            }
            j.Close(']');

            // Every PC active ability (at-will or cooldown) never used this run (the coverage gap; target: empty)
            j.Key("abilitiesNeverUsed"); j.Open('[');
            foreach (var (pc, ab) in runner.NeverUsed())
            {
                j.Open('{'); j.Prop("pc", pc); j.Prop("ability", ab); j.Close('}');
            }
            j.Close(']');

            // Injury Table (VoL §8): every roll this run, in order
            j.Key("injuries"); j.Open('[');
            foreach (var i in runner.Injuries)
            {
                j.Open('{');
                j.Prop("encounter", i.Encounter);
                j.Prop("round", i.Round);
                j.Prop("pc", i.Pc);
                j.Prop("row", i.Row);
                j.Prop("name", i.Name);
                j.Prop("tier", i.Tier);
                j.Prop("simImplemented", i.SimImplemented);
                j.Close('}');
            }
            j.Close(']');

            j.Key("pcDeathsByCause"); j.Open('{');
            j.Prop(CombatRunner.DeathCauseKillingBlow, runner.PcDeaths.Count(d => d.Cause == CombatRunner.DeathCauseKillingBlow));
            j.Prop(CombatRunner.DeathCauseLifePoints,  runner.PcDeaths.Count(d => d.Cause == CombatRunner.DeathCauseLifePoints));
            j.Close('}');
            j.Key("pcDeaths"); j.Open('[');
            foreach (var d in runner.PcDeaths)
            {
                j.Open('{');
                j.Prop("encounter", d.Encounter);
                j.Prop("round", d.Round);
                j.Prop("pc", d.Pc);
                j.Prop("cause", d.Cause);
                j.Close('}');
            }
            j.Close(']');

            j.Key("partyFinal"); j.Open('[');
            foreach (var c in runner.Party) WriteCombatant(j, CombatantResult.From(c));
            j.Close(']');

            j.Close('}');
            return j.ToString();
        }

        static void WriteCombatant(JsonWriter j, CombatantResult c)
        {
            j.Open('{');
            j.Prop("name", c.Name);
            j.Prop("side", c.Side);
            j.Prop("status", c.Status);
            j.Prop("finalPD", c.FinalPD);
            j.Prop("maxPD", c.MaxPD);
            j.Prop("rallies", c.Rallies);
            j.Close('}');
        }

        /// <summary>Minimal indented JSON writer.</summary>
        sealed class JsonWriter
        {
            readonly StringBuilder _sb = new StringBuilder();
            readonly Stack<bool> _first = new Stack<bool>();   // per open container: no element written yet?
            bool _afterKey;

            void BeforeValue()
            {
                if (_afterKey) { _afterKey = false; return; }
                if (_first.Count == 0) return;
                if (!_first.Pop()) _sb.Append(',');
                _first.Push(false);
                NewLine();
            }

            void NewLine() { _sb.Append('\n').Append(' ', _first.Count * 2); }

            public void Open(char c) { BeforeValue(); _sb.Append(c); _first.Push(true); }

            public void Close(char c)
            {
                bool empty = _first.Pop();
                if (!empty) NewLine();
                _sb.Append(c);
            }

            public void Key(string k) { BeforeValue(); Str(k); _sb.Append(": "); _afterKey = true; }

            public void Prop(string k, string v) { Key(k); BeforeValue(); if (v == null) _sb.Append("null"); else Str(v); }
            public void Prop(string k, int v)    { Key(k); BeforeValue(); _sb.Append(v.ToString(CultureInfo.InvariantCulture)); }
            public void Prop(string k, bool v)   { Key(k); BeforeValue(); _sb.Append(v ? "true" : "false"); }

            void Str(string s)
            {
                _sb.Append('"');
                foreach (char ch in s)
                {
                    switch (ch)
                    {
                        case '"':  _sb.Append("\\\""); break;
                        case '\\': _sb.Append("\\\\"); break;
                        case '\n': _sb.Append("\\n");  break;
                        case '\r': _sb.Append("\\r");  break;
                        case '\t': _sb.Append("\\t");  break;
                        default:
                            if (ch < 0x20) _sb.Append("\\u").Append(((int)ch).ToString("x4"));
                            else _sb.Append(ch);
                            break;
                    }
                }
                _sb.Append('"');
            }

            public override string ToString() => _sb.ToString() + "\n";
        }
    }

    /// <summary>
    /// A scripted player for the headless -humanbot test: it drives the PCs only through HumanPlayer commands and the
    /// runner's read-only player API, so a run exercises the same path as the on-screen panel. Not tactics.
    /// </summary>
    public static class HumanBot
    {
        static Combatant _actor; static int _issued;

        public static PlayerCommand Next(CombatRunner r, Combatant actor)
        {
            if (actor == null)   // between encounters: a Rally for anyone at half PD or less, then on
            {
                var low = r.Resting?.FirstOrDefault(c => c.Rallies > 0 && c.CurrentPD * 2 <= c.MaxPD);
                return low != null ? new PlayerCommand { Kind = CommandKind.Rally, Target = low } : PlayerCommand.Of(CommandKind.EndRest);
            }
            if (actor != _actor) { _actor = actor; _issued = 0; }
            if (++_issued > 12) return PlayerCommand.Of(CommandKind.EndTurn);   // never loop on a refused command
            if (actor.IsBloodied && r.StandardLeft && actor.CanUseDefiance) return PlayerCommand.Of(CommandKind.Defiance);
            if (r.CanHeroic(actor) && r.AbilitiesOf(actor).Any(a => a.Action == "Standard" && !a.IsOnCooldown && !a.IsSelfUtility && r.ValidTargets(actor, a).Count > 0))
                return PlayerCommand.Of(CommandKind.HeroicOpportunity);
            var g = r.Grid; var here = g.GetPosition(actor);
            var foes = r.Everyone.Where(c => c.IsAlive && !c.IsDowned && c.IsPlayerCharacter != actor.IsPlayerCharacter && g.IsOnGrid(c)).ToList();
            if (foes.Count == 0) return PlayerCommand.Of(CommandKind.EndTurn);
            int Near(GridPosition p) => foes.Min(f => g.GetPosition(f).DistanceTo(p));
            if (actor.HasCondition("Prone") && r.MoveLeft) return PlayerCommand.Of(CommandKind.Stand);
            // an ability: rotate through the usable ones (to exercise them), then the target with the lowest PD
            var usable = r.AbilitiesOf(actor).Where(a => r.WhyNot(actor, a) == null && a.Action != "Move").ToList();
            if (usable.Count > 0 && (Near(here) <= 1 || !r.MoveLeft || usable.Any(a => a.IsRanged || a.AllyTarget)))
            {
                var ab = usable[(r.Round + _issued) % usable.Count];
                var cmd = new PlayerCommand { Kind = CommandKind.Ability, Ability = ab };
                var targets = r.ValidTargets(actor, ab);
                if (ab.IsSelfUtility) cmd.Target = actor;
                else if (ab.BlastSize > 0)
                    cmd.Area = g.BlastPlacements(actor, ab.BlastSize).OrderByDescending(cs => cs.Count(c => foes.Contains(g.GetOccupant(c)))).First();
                else if (ab.LineLength > 0)
                    cmd.Area = g.LineCells(here, g.GetPosition(targets.OrderBy(t => t.CurrentPD).First()), ab.LineLength);
                else cmd.Target = targets.OrderBy(t => t.CurrentPD).First();
                var t0 = cmd.Target ?? cmd.Area?.Select(g.GetOccupant).FirstOrDefault(c => c != null && foes.Contains(c));
                if (t0 != null && !ab.IsSelfUtility && !ab.AllyTarget)
                {
                    var p = r.PreviewAttack(actor, t0, ab, cmd.Area);
                    Debug.Log($"[HumanBot] PREVIEW {actor.Name}|{ab.Name}|{t0.Name}|{p.Attack}|{p.Bonus}|{p.DefName}|{p.Defense}|{p}");
                }
                return cmd;
            }
            if (r.MoveLeft && Near(here) > 1)
            {
                var opts = r.MoveOptions(actor);
                // every third PC turn a Combat Maneuver instead, to exercise it
                if ((r.Round + actor.Name.Length) % 3 == 0 && r.ManeuverOptions(actor).Count > 0)
                    return new PlayerCommand { Kind = CommandKind.Maneuver, Cell = r.ManeuverOptions(actor).OrderBy(Near).First() };
                var door = r.DoorOptions(actor).FirstOrDefault(d => Near(d) < Near(here));
                if (r.DoorOptions(actor).Any(d => Near(d) < Near(here))) return new PlayerCommand { Kind = CommandKind.Move, Cell = door };
                if (opts.Count > 0)
                {
                    var best = opts.Keys.OrderBy(Near).ThenBy(c => opts[c]).First();
                    if (Near(best) < Near(here)) return new PlayerCommand { Kind = CommandKind.Move, Cell = best };
                }
            }
            if (r.StandardLeft && actor.IsBloodied) return PlayerCommand.Of(CommandKind.Defend);
            return PlayerCommand.Of(CommandKind.EndTurn);
        }
    }

    /// <summary>
    /// Batch-mode test of the player-control UI (-executeMethod BlueCrystal.Sim.UiSmoke.Main [-biome X] [-seed N]
    /// [-encounterCount N]): builds the real canvas (CombatUI, the Play screen, GridVisual, PlayerPanel), presses PLAY,
    /// then plays every PC turn by pressing the panel's buttons and raising the grid's hover / click events — what a
    /// mouse would do — with HumanBot deciding what to do. Each command the UI posts is checked against HumanBot's.
    /// Edit mode: nothing is drawn and no coroutine runs; it tests the panel's logic, not the look.
    /// </summary>
    public static class UiSmoke
    {
        static int _driven, _matched, _previews;
        static readonly List<string> Problems = new List<string>();
        static CombatGrid _builtFor;
        static string _lastState = "";

        public static void Main()
        {
            int exit = 0;
            try { Debug.Log("UISMOKE_RESULT=" + Run(Environment.GetCommandLineArgs())); }
            catch (Exception ex) { Debug.LogError("[UiSmoke] failed: " + ex); exit = 1; }
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(exit);
#endif
        }

        static string Arg(string[] a, string n, string d) { for (int i = 0; i < a.Length - 1; i++) if (string.Equals(a[i], n, StringComparison.OrdinalIgnoreCase)) return a[i + 1]; return d; }

        static string Run(string[] args)
        {
            int seed = int.Parse(Arg(args, "-seed", "42"));
            int n = int.Parse(Arg(args, "-encounterCount", "3"));
            string biome = Arg(args, "-biome", "");
            UnityEngine.Random.InitState(seed);
            AIBehaviourRegistry.RegisterDefaults();
            DefLoader.LoadAll();

            var canvasGO = new GameObject("Canvas", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
            var ui = canvasGO.AddComponent<CombatUI>();
            Call(ui, "Awake");
            bool started = false;
            ui.ShowPlayMenu(biome, seed, n, (b, s, k, h) => started = h && b == biome && s == seed && k == n);
            Press(canvasGO, "Btn_PLAY  (you control the party)");
            if (!started) Problems.Add("Play screen: PLAY did not start with the chosen map / seed / encounters");

            var runner = new CombatRunner(ui, animate: false) { SimulationCount = n, LoadDefs = false, BiomeSpec = biome, MapSeedBase = seed };
            var human = new HumanPlayer();
            runner.Human = human;
            ui.ActionArea.gameObject.SetActive(true);
            var panel = ui.ActionArea.gameObject.AddComponent<PlayerPanel>();
            panel.Init(runner, human, ui.UIFont);
            human.Bot = (r, a) => Drive(r, a, human, canvasGO);
            runner.RunSync();

            string results = string.Join(" ", runner.Results.Select(e => $"{e.Rounds}r:{e.Winner}"));
            return $"driven={_driven} matched={_matched} previewsShown={_previews} problems={Problems.Count} results=[{results}]" +
                   (Problems.Count > 0 ? "\n  " + string.Join("\n  ", Problems.Distinct().Take(25)) : "");
        }

        static void Call(object o, string method) =>
            o.GetType().GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Invoke(o, null);

        /// <summary>GridVisual's cells, built by hand here (its one-frame-later coroutine never runs in edit mode).</summary>
        static GridVisual EnsureGrid(CombatRunner r, GameObject canvas)
        {
            var gv = canvas.GetComponentInChildren<GridVisual>(true);
            if (gv == null || r.Grid == null) return gv;
            if (_builtFor != r.Grid)
            {
                if (GridVisual.Instance != gv) Call(gv, "Awake");
                gv.Clear();
                gv.Initialise(r.Grid, (RectTransform)gv.transform);
                foreach (var c in r.Everyone) if (r.Grid.IsOnGrid(c)) gv.AddToken(c, r.Grid.GetPosition(c));
                _builtFor = r.Grid;
                Call(canvas.GetComponentInChildren<PlayerPanel>(), "HookGrid");   // in Play mode its Update does this every frame
            }
            return gv;
        }

        static UnityEngine.UI.Button Find(GameObject canvas, Func<string, bool> name) =>
            canvas.GetComponentsInChildren<UnityEngine.UI.Button>(false).FirstOrDefault(b => name(b.gameObject.name));

        static bool Press(GameObject canvas, string name, bool prefix = false)
        {
            var b = Find(canvas, n => prefix ? n.StartsWith(name, StringComparison.Ordinal) : n == name);
            if (b == null) { Problems.Add($"no button '{name}'"); return false; }
            if (!b.interactable) { Problems.Add($"button '{b.gameObject.name}' is disabled"); return false; }
            b.onClick.Invoke();
            return true;
        }

        static string Hint(GameObject canvas) =>
            canvas.GetComponentsInChildren<UnityEngine.UI.Text>(false).FirstOrDefault(t => t.gameObject.name == "H" && t.transform.parent.name == "Hint")?.text ?? "";

        static PlayerCommand Drive(CombatRunner r, Combatant actor, HumanPlayer human, GameObject canvas)
        {
            var gv = EnsureGrid(r, canvas);
            var want = HumanBot.Next(r, actor);
            _driven++;
            switch (want.Kind)
            {
                case CommandKind.EndTurn:  Press(canvas, "Btn_End Turn"); break;
                case CommandKind.EndRest:  Press(canvas, "Btn_Continue to the next encounter"); break;
                case CommandKind.Rally:    Press(canvas, $"Btn_{want.Target.Name}: ", true); break;
                case CommandKind.Stand:    Press(canvas, "Btn_Stand"); break;
                case CommandKind.Defend:   Press(canvas, "Btn_Defend"); break;
                case CommandKind.Defiance: Press(canvas, "Btn_Defiance", true); break;
                case CommandKind.HeroicOpportunity: Press(canvas, "Btn_Heroic Opp.", true); break;
                case CommandKind.Move:
                    bool door = r.Grid.TerrainAt(want.Cell) == BlueCrystal.Combat.Terrain.Door && r.DoorOptions(actor).Contains(want.Cell);
                    if (Press(canvas, door ? "Btn_Open Door" : "Btn_Move")) { gv.RaiseHover(want.Cell); gv.RaiseClick(want.Cell, false); Press(canvas, "Btn_Confirm"); }
                    break;
                case CommandKind.Maneuver:
                    if (Press(canvas, "Btn_Combat Maneuver")) { gv.RaiseHover(want.Cell); gv.RaiseClick(want.Cell, false); gv.RaiseClick(want.Cell, false); }
                    break;
                case CommandKind.Ability:
                    var ab = want.Ability;
                    if (!Press(canvas, $"Btn_{ab.Name} ·", true)) break;
                    if (ab.IsSelfUtility) { Press(canvas, "Btn_Confirm"); break; }
                    var cell = want.Target != null ? r.Grid.GetPosition(want.Target)
                             : want.Area.First(c => r.Grid.GetOccupant(c) is Combatant o && o.IsAlive && o.IsPlayerCharacter != actor.IsPlayerCharacter);
                    var pp = canvas.GetComponentInChildren<PlayerPanel>();
                    string F(string f) => pp.GetType().GetField(f, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(pp)?.ToString() ?? "null";
                    _lastState = $"mode={F("_mode")} pending={F("_pending")} ability={F("_ability")} gvSame={(object)pp.GetType().GetField("_gv", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(pp) == gv} cell={cell}";
                    gv.RaiseHover(cell);
                    if (!ab.AllyTarget && Hint(canvas).Contains("needs")) _previews++;
                    gv.RaiseClick(cell, false);
                    break;
            }
            var got = human.PeekPending();
            if (got == null)
            {
                var a = r.HumanActor;
                Problems.Add($"the UI posted nothing for {want} — {_lastState} — hint '{Hint(canvas)}'" +
                             (want.Target != null && a != null ? $"; {a.Name} at {r.Grid.GetPosition(a)}, target at {r.Grid.GetPosition(want.Target)}, valid: {string.Join("/", want.Ability == null ? new string[0] : r.ValidTargets(a, want.Ability).Select(t => t.Name))}" : ""));
                return want;
            }
            bool same = got.Kind == want.Kind && got.Ability == want.Ability &&
                        (want.Kind is CommandKind.Move or CommandKind.Maneuver ? got.Cell == want.Cell : true) &&
                        (want.Area == null && !(want.Kind is CommandKind.Move or CommandKind.Maneuver) ? got.Target == want.Target || (want.Ability != null && want.Ability.IsSelfUtility) : true);
            if (same) _matched++; else Problems.Add($"UI posted {got} (cell {got.Cell}) for {want} (cell {want.Cell})");
            return null;   // take the UI's command from the queue
        }
    }
}
