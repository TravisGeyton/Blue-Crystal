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

        public List<EncounterResult> Results { get; } = new List<EncounterResult>();
        public List<Combatant>       Party   { get; private set; } = new List<Combatant>();

        private readonly ICombatLog    _log;
        private readonly bool          _animate;
        private readonly MonoBehaviour _host;
        private CombatGrid      _grid;
        private EncounterResult _cur;
        /// <summary>Whose turn it is (null between turns).</summary>
        private Combatant       _actor;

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

                // Fresh grid and enemies each encounter
                _grid = new CombatGrid(GridWidth, GridHeight);
                var enemies = BuildEncounter();
                var all = new List<Combatant>();
                all.AddRange(party.Where(c => c.IsAlive));
                all.AddRange(enemies);

                _cur = new EncounterResult { Index = encounter };
                Results.Add(_cur);

                // Register new enemies — unregister dead party members
                foreach (var e in enemies) _log.RegisterCombatant(e);

                // Place on grid
                PlaceCombatants(party.Where(c => c.IsAlive).ToList(), enemies);

                // Re-init grid visual
                yield return null;
                _log.InitialiseGrid(_grid, all);

                yield return Wait(0.5f);
                yield return Run(RunCombat(party.Where(c=>c.IsAlive).ToList(),
                                           enemies, all));

                _cur.Combatants = all.Select(CombatantResult.From).ToList();

                // Between encounters the party keeps current PD, Rallies and cooldowns
                // (attrition is the point; a CD 10 outlasts an encounter — VoL §6).
                foreach (var c in party.Where(p => p.IsAlive))
                    c.Conditions.Clear();   // every condition ends with the encounter

                if (encounter < SimulationCount)
                {
                    _log.AddLogLine($"  -- Party rests briefly between encounters --", Color.gray);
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

        void PlaceCombatants(List<Combatant> party, List<Combatant> enemies)
        {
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

        // ── Combat Loop ───────────────────────────────────────────────────────

        IEnumerator RunCombat(List<Combatant> party, List<Combatant> enemies,
                               List<Combatant> all)
        {
            var initiative = all
                .Select(c => (c, Random.Range(1,21) + c.Initiative))
                .OrderByDescending(x => x.Item2).ToList();

            _log.AddLogLine("== INITIATIVE ===========================================", Color.white);
            foreach (var (c, roll) in initiative)
                _log.AddLogLine($"  {c.Name,-26} +{roll}", Color.gray);

            yield return Wait(RoundDelay);

            int round = 1;
            while (round <= 30)
            {
                if (!party.Any(c=>c.IsAlive) || !enemies.Any(c=>c.IsAlive)) break;

                _cur.Rounds = round;
                _log.SetRound(round);
                _log.LogRound(round);
                yield return Wait(ActionDelay);

                foreach (var (combatant, _) in initiative)
                {
                    if (!combatant.IsAlive) continue;
                    if (!party.Any(c=>c.IsAlive) || !enemies.Any(c=>c.IsAlive)) goto End;

                    Visual?.SetCurrentActor(combatant);
                    _actor = combatant;
                    StartOfTurn(combatant, all);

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
                        yield return Run(PlayerTurn(combatant, enemies, party));
                    else
                        yield return Run(EnemyTurn(combatant, party, enemies));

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
                    foreach (var ab in c.CooldownAbilities) ab.TickCooldown();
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

            if (c.IsPrime)   // RULES_GAP G3.5: VoL gives start-of-turn saves to UNBOUND creatures, not Primes
                for (int i=c.Conditions.Count-1; i>=0; i--)
                    if (c.Conditions[i].Ends == ConditionEnd.SaveEnds && Combatant.RollSave(out _))
                    { _log.LogStatus($"  [PRIME SAVE] {c.Name} saves vs {c.Conditions[i].Name}"); c.Conditions.RemoveAt(i); }
            // No recharge rolls: every cooldown is a countdown, ticked at the end of the round (VoL §6).
        }

        /// <summary>
        /// End of c's turn: "until the end of c's next turn" conditions end (on anyone), then c rolls
        /// a saving throw (d20 11+) against each of its own save-ends conditions (VoL §3).
        /// </summary>
        void EndOfTurn(Combatant c, List<Combatant> all)
        {
            foreach (var x in all)
                for (int i = x.Conditions.Count - 1; i >= 0; i--)
                {
                    var cond = x.Conditions[i];
                    if (cond.Ends != ConditionEnd.EndOfTurn || cond.TimedBy != c) continue;
                    if (cond.SkipNextBoundary) { cond.SkipNextBoundary = false; continue; }
                    x.Conditions.RemoveAt(i);
                    _log.LogStatus($"    {x.Name}: {cond} ends (end of {c.Name}'s turn)");
                }

            for (int i = c.Conditions.Count - 1; i >= 0; i--)
            {
                var cond = c.Conditions[i];
                if (cond.Ends != ConditionEnd.SaveEnds) continue;
                bool ok = Combatant.RollSave(out int roll);
                _log.LogStatus($"    [SAVE] {c.Name} vs {cond}: d20({roll}) -> {(ok ? "saved, ends" : "fails")}");
                if (ok) c.Conditions.RemoveAt(i);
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

        // ── Player Turn ───────────────────────────────────────────────────────

        IEnumerator PlayerTurn(Combatant actor, List<Combatant> enemies,
                                List<Combatant> party)
        {
            // Mosskin heals wounded allies before attacking
            if (actor.Name.Contains("Mosskin"))
            {
                var wounded = party.Where(p=>p.IsAlive&&!p.IsDowned&&p.CurrentPD<p.MaxPD*0.6f&&p.Rallies>0)
                                   .OrderBy(p=>p.CurrentPD).FirstOrDefault();
                if (wounded != null)
                {
                    wounded.Rallies--;
                    int h = wounded.RallyValue;
                    wounded.CurrentPD = Mathf.Min(wounded.CurrentPD+h, wounded.MaxPD);
                    _log.LogRally(wounded.Name, h);
                    _log.UpdateCombatant(wounded);
                    yield break;
                }
            }

            // Pick best ability: a CD ability that's off cooldown, else an at-will
            var ability = actor.CooldownAbilities.FirstOrDefault(a => !a.IsOnCooldown)
                       ?? actor.AtWills.FirstOrDefault();
            if (ability == null) yield break;

            int  range    = ability.Reach;

            // Always refresh live enemies at the moment of acting
            // (other combatants may have killed some since turn order started)
            var liveEnemies = enemies.Where(e=>e.IsAlive&&!e.IsDowned).ToList();
            if (!liveEnemies.Any()) yield break;

            // Find nearest enemy to move toward / attack
            var nearest = _grid.GetNearest(actor, liveEnemies);
            if (nearest == null) yield break;

            // STEP 1: Move toward nearest enemy if not already in range
            if (!_grid.IsInMeleeRange(actor, nearest, range))
            {
                var path = _grid.MoveToward(actor, _grid.GetPosition(nearest),
                                             actor.Speed, range);
                if (path.Count > 0)
                {
                    _log.LogStatus($"  {actor.Name} moves {path.Count} space(s) toward {nearest.Name}");
                    Visual?.HighlightPath(path);
                    Visual?.UpdateToken(actor);
                    yield return Wait(ActionDelay * 0.5f);
                }
            }

            // STEP 2: Refresh live enemies and find best attack target after moving
            liveEnemies = enemies.Where(e=>e.IsAlive&&!e.IsDowned).ToList();
            var target = liveEnemies
                .Where(e => _grid.IsInMeleeRange(actor, e, range))
                .OrderBy(e => e.CurrentPD) // focus lowest HP
                .FirstOrDefault();

            if (target == null)
            {
                _log.LogStatus($"  {actor.Name} moved but still out of range.");
                yield break;
            }

            // STEP 3: Attack
            bool flanking = _grid.HasFlankingBonus(actor, target, party);
            Visual?.HighlightAttack(target);
            yield return Run(ResolveAttack(actor, target, ability, party, flanking));
        }

        // ── Enemy Turn ────────────────────────────────────────────────────────

        IEnumerator EnemyTurn(Combatant actor, List<Combatant> party,
                               List<Combatant> enemies)
        {
            if (actor.HasCondition("Stunned")||actor.HasCondition("Immobilized"))
            { _log.LogStatus($"  {actor.Name} is held — skips turn."); yield break; }

            // Get AI behaviour from def
            var def = DefDatabase<EnemyDef>.GetNamedSilent(
                actor.Name.Contains("Champion") ? "Instar_Soldier_T3_Elite" :
                actor.Name.Contains("Spitter")  ? "Instar_Spitter_T3_Standard" :
                actor.Name.Contains("Soldier")  ? "Instar_Soldier_T3_Standard" :
                actor.Name.Contains("Scout")    ? "Instar_Scout_Standard" :
                actor.Name.Contains("Minion")   ? "Instar_Scout_Minion" :
                "Instar_Scout_Standard");

            string behaviourKey = def?.aiBehaviour ?? "Aggressive";
            var ai = AIBehaviourRegistry.Get(behaviourKey);

            var liveParty = party.Where(p=>p.IsAlive&&!p.IsDowned).ToList();
            if (!liveParty.Any()) yield break;

            var decision = ai.Decide(actor, _grid, liveParty,
                enemies.Where(e=>e.IsAlive&&e!=actor).ToList());

            _log.LogStatus($"  [{behaviourKey}] {actor.Name}: {decision.Reasoning}");

            switch (decision.Action)
            {
                case AIDecision.ActionType.Attack:
                    if (decision.Target != null && decision.Ability != null)
                    {
                        // Move Action first (VoL §5: Move + Standard): close to the ability's reach,
                        // or — Artillery with a ranged ability — back away from an adjacent target.
                        int range = decision.Ability.Reach;
                        var targetPos = _grid.GetPosition(decision.Target);
                        List<GridPosition> path = null;
                        if (actor.Role == "Artillery" && decision.Ability.IsRanged &&
                            _grid.IsInMeleeRange(actor, decision.Target, 1))
                        {
                            path = _grid.MoveAwayFrom(actor, targetPos, actor.Speed, range);
                            if (path.Count > 0)
                                _log.LogStatus($"    {actor.Name} backs away {path.Count} space(s) from {decision.Target.Name}");
                        }
                        else if (!_grid.IsInMeleeRange(actor, decision.Target, range))
                        {
                            path = _grid.MoveToward(actor, targetPos, actor.Speed, range);
                            if (path.Count > 0)
                                _log.LogStatus($"    {actor.Name} moves {path.Count} space(s) toward {decision.Target.Name}");
                        }
                        if (path != null && path.Count > 0)
                        {
                            Visual?.HighlightPath(path);
                            Visual?.UpdateToken(actor);
                            yield return Wait(ActionDelay * 0.5f);
                        }

                        if (_grid.IsInMeleeRange(actor, decision.Target, range))
                        {
                            bool flanking = _grid.HasFlankingBonus(actor, decision.Target,
                                enemies.Where(e=>e.IsAlive&&e!=actor).ToList());
                            Visual?.HighlightAttack(decision.Target);
                            yield return Run(ResolveAttack(actor, decision.Target,
                                decision.Ability, enemies, flanking));
                        }
                        else
                            _log.LogStatus($"    {actor.Name} couldn't reach {decision.Target.Name}");
                    }
                    break;

                case AIDecision.ActionType.Move:
                case AIDecision.ActionType.Retreat:
                    var movePath = _grid.MoveToward(actor, decision.MoveDestination,
                                                     actor.Speed, decision.StopAtRange);
                    if (movePath.Count > 0)
                    {
                        Visual?.HighlightPath(movePath);
                        Visual?.UpdateToken(actor);
                        _log.LogStatus($"    {actor.Name} moves {movePath.Count} spaces");
                    }
                    break;

                case AIDecision.ActionType.Wait:
                    _log.LogStatus($"    {actor.Name} waits.");
                    break;
            }
        }

        // ── Attack Resolution ─────────────────────────────────────────────────

        IEnumerator ResolveAttack(Combatant attacker, Combatant target,
                                   CombatAbility ability, List<Combatant> allies,
                                   bool hasFlanking = false)
        {
            // Self-utility abilities (Unstoppable, Fold Space, etc.) — no attack roll
            if (ability.IsSelfUtility)
            {
                yield return Run(ApplySelfUtility(attacker, ability));
                yield break;
            }

            // Pick best attack stat (synergy abilities have two options)
            string atkStat = ability.AttackStat;
            if (!string.IsNullOrEmpty(ability.AttackStat2))
                atkStat = GetStat(attacker, ability.AttackStat) >= GetStat(attacker, ability.AttackStat2)
                    ? ability.AttackStat : ability.AttackStat2;

            // Pick weakest target defense
            string defName = ability.TargetDefense;
            if (!string.IsNullOrEmpty(ability.TargetDefense2))
                defName = GetDefense(target, ability.TargetDefense) <= GetDefense(target, ability.TargetDefense2)
                    ? ability.TargetDefense : ability.TargetDefense2;

            int d20     = Random.Range(1, 21);
            int atkVal  = GetStat(attacker, atkStat);
            int def     = GetDefense(target, defName);
            int bonus   = (attacker.IsPlayerCharacter ? 1 : 0)
                        + (hasFlanking ? 2 : 0);
            int total   = d20 + atkVal + bonus;
            bool hit    = total >= def;

            if (hasFlanking) _log.LogStatus($"    [FLANKING] +2 to hit!");

            // Minion fixed damage path
            if (attacker.IsMinion && ability.FixedDamage > 0)
            {
                if (hit)
                {
                    _log.LogHit(attacker.Name, target.Name, ability.Name,
                               d20, atkVal, bonus, total, def, defName, false);
                    if (target.IsMinion) { target.CurrentPD=0; target.LifePoints=0; _log.LogDeath(target.Name,true); _grid.Remove(target); }
                    else ApplyDamage(target, ability.FixedDamage, ability.DamageType, false, attacker, ability.Name, true);
                }
                else
                    _log.LogMiss(attacker.Name, target.Name, ability.Name,
                                d20, atkVal, bonus, total, def, defName);
                yield break;
            }

            bool isCrit = hit && (Random.value < 0.05f || target.HasCondition("Helpless"));

            if (hit)
            {
                _log.LogHit(attacker.Name, target.Name, ability.Name,
                           d20, atkVal, bonus, total, def, defName, isCrit);

                // Area effect — hit all enemies in burst
                var targets = new List<Combatant> { target };
                if (ability.BurstRadius > 0)
                {
                    var burstTargets = _grid.GetCloseBurst(attacker, ability.BurstRadius)
                        .Where(c => c != target && c.IsAlive &&
                               (attacker.IsPlayerCharacter ? !c.IsPlayerCharacter : c.IsPlayerCharacter))
                        .ToList();
                    targets.AddRange(burstTargets);
                    if (burstTargets.Count > 0)
                        _log.LogStatus($"    [BURST {ability.BurstRadius}] Also hitting {burstTargets.Count} additional target(s)!");
                }

                // Cleave — check for second adjacent target
                if (ability.Name.Contains("Cleaving") || ability.Name.Contains("Cleave"))
                {
                    var adjacent = _grid.GetAdjacentTo(attacker)
                        .Where(c => c != target && c.IsAlive && !c.IsPlayerCharacter)
                        .FirstOrDefault();
                    if (adjacent != null && !targets.Contains(adjacent))
                    {
                        targets.Add(adjacent);
                        _log.LogStatus($"    [CLEAVE] Also hitting {adjacent.Name}!");
                    }
                }

                // Apply damage + effects to all targets
                foreach (var t in targets)
                {
                    if (!t.IsAlive) continue;
                    int dmg = RollDamage(attacker, ability);
                    if (isCrit && t == target) dmg *= 2;
                    if (attacker.IsPlayerCharacter) dmg += 2; // tree damage bonus
                    ApplyDamage(t, dmg, ability.DamageType, isCrit && t == target, attacker, ability.Name, true);

                    if (!string.IsNullOrEmpty(ability.ConditionApplied) && t.IsAlive)
                    {
                        // MoxiePenalty stores 1+INT as its value so GetDefense can subtract it
                        int condValue = ability.ConditionApplied == "MoxiePenalty"
                            ? 1 + GetStat(attacker, "INT")
                            : 0;
                        var applied = ApplyCondition(t, ability.ConditionApplied, ability.ConditionEnds, attacker, condValue);
                        string displayName = (ability.ConditionApplied == "MoxiePenalty"
                            ? $"Moxie Penalty -{condValue}"
                            : ability.ConditionApplied) + EndText(applied);
                        _log.LogCondition(t.Name, displayName);
                    }

                    if (!string.IsNullOrEmpty(ability.OngoingDamageStat) && t.IsAlive)
                    {
                        int ongoingAmt = GetStat(attacker, ability.OngoingDamageStat);
                        _log.LogStatus($"    {t.Name} gains ongoing {ongoingAmt} {ability.OngoingDamageType} dmg (save ends).");
                        ApplyCondition(t, $"Ongoing {ability.OngoingDamageType}", ConditionEnd.SaveEnds, attacker, ongoingAmt);
                    }

                    if (!string.IsNullOrEmpty(ability.ForcedMovement) && t.IsAlive)
                    {
                        var parts  = ability.ForcedMovement.Split(new char[0]);
                        string mt  = parts[0];
                        int spaces = parts.Length > 1
                            ? int.Parse(new string(System.Linq.Enumerable.Where(
                                parts[parts.Length-1], char.IsDigit).ToArray()))
                            : 1;
                        var src = _grid.GetPosition(attacker);
                        int moved = _grid.ForcedMove(t, src, mt, spaces);
                        if (moved > 0) _log.LogStatus($"    {t.Name} {mt.ToLower()}ed {moved} space(s).");
                    }
                }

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
                    // Shielding doesn't stack — replace if higher
                    if (shieldAmt > attacker.Shielding)
                    {
                        attacker.Shielding = shieldAmt;
                        _log.LogStatus($"    {attacker.Name} gains {shieldAmt} Shielding.");
                        _log.UpdateCombatant(attacker);
                    }
                }

                if (ability.GrantsRally && attacker.Rallies > 0)
                {
                    attacker.Rallies--;
                    int h = attacker.RallyValue;
                    attacker.CurrentPD = Mathf.Min(attacker.CurrentPD + h, attacker.MaxPD);
                    _log.LogRally(attacker.Name, h);
                    _log.UpdateCombatant(attacker);
                }

                // Regen while on cooldown
                if (!string.IsNullOrEmpty(ability.RegenStat) && ability.RegenStat != "")
                    _log.LogStatus($"    {attacker.Name} gains Regen {GetStat(attacker, ability.RegenStat)} while {ability.Name} is on cooldown.");
            }
            else
            {
                _log.LogMiss(attacker.Name, target.Name, ability.Name,
                            d20, atkVal, bonus, total, def, defName);

                // Miss damage (Crushing tree passive — on miss deal POW)
                if (ability.MissDamage > 0 || (ability.Name.Contains("Unavoidable") && attacker.IsPlayerCharacter))
                {
                    int missDmg = GetStat(attacker, "POW");
                    if (missDmg > 0)
                    {
                        ApplyDamage(target, missDmg, ability.DamageType, false, attacker, ability.Name, false);
                        _log.LogStatus($"    [CRUSHING PASSIVE] Miss still deals {missDmg} dmg.");
                    }
                }
            }

            // Tick cooldown after use
            ability.Use();

            yield return null;
        }

        IEnumerator ApplySelfUtility(Combatant actor, CombatAbility ability)
        {
            _log.LogStatus($"  {actor.Name} uses {ability.Name}.");

            if (!string.IsNullOrEmpty(ability.ShieldingStat))
            {
                int shieldAmt = GetStat(actor, ability.ShieldingStat) + RollDie("2d6");
                if (shieldAmt > actor.Shielding)
                {
                    actor.Shielding = shieldAmt;
                    _log.LogStatus($"    Gains {shieldAmt} Shielding.");
                    _log.UpdateCombatant(actor);
                }
            }

            if (ability.GrantsRally && actor.Rallies > 0)
            {
                actor.Rallies--;
                int h = actor.RallyValue;
                actor.CurrentPD = Mathf.Min(actor.CurrentPD + h, actor.MaxPD);
                _log.LogRally(actor.Name, h);
                _log.UpdateCombatant(actor);
            }

            // Triage: restore rally value PD without consuming a rally
            if (ability.Name.Contains("Triage"))
            {
                int h = actor.RallyValue;
                actor.CurrentPD = Mathf.Min(actor.CurrentPD + h, actor.MaxPD);
                _log.LogStatus($"    Triage restores {h} PD (no Rally consumed).");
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
            int resist = target.GetResistance(dt);
            int dmg    = Mathf.Max(0, raw - resist);
            int absorbed = 0;
            if (resist > 0) _log.LogResist(target.Name, resist, dt, raw, dmg);
            if (target.Shielding > 0) { int abs=Mathf.Min(target.Shielding,dmg); target.Shielding-=abs; dmg-=abs; absorbed=abs; _log.LogStatus($"    Shield absorbs {abs}"); }
            target.CurrentPD -= dmg;
            _log.LogDamage(target.Name, dmg, dt, crit?"(CRIT)":"");
            RecordDamage(attacker, target, source, dt, raw, resist, absorbed, dmg, onHit);
            _log.UpdateCombatant(target);
            if (target.CurrentPD <= 0)
            {
                target.CurrentPD = 0;
                if (!target.IsPlayerCharacter) { target.LifePoints=0; _log.LogDeath(target.Name,target.IsMinion); _log.MarkDead(target); _grid.Remove(target); }
                else _log.LogDowned(target.Name);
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

        // ── Death Saves ───────────────────────────────────────────────────────

        IEnumerator ResolveDeathSave(Combatant c)
        {
            int roll=Random.Range(1,21); bool ok=roll>=11;
            _log.LogDeathSave(c.Name,roll,ok);
            if (!ok) { c.LifePoints--; if (c.LifePoints<=0) _log.LogDeath(c.Name,false); }
            yield return null;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        int RollDamage(Combatant a, CombatAbility ab)
        {
            int t = 0;
            for (int i = 0; i < ab.WeaponDieCount; i++) t += RollDie(ab.WeaponDie);
            if (!string.IsNullOrEmpty(ab.DamageStat))  t += GetStat(a, ab.DamageStat);
            if (!string.IsNullOrEmpty(ab.DamageStat2)) t += GetStat(a, ab.DamageStat2);
            if (!string.IsNullOrEmpty(ab.BonusDice))   t += RollDie(ab.BonusDice);
            return Mathf.Max(1, t);
        }

        /// <summary>NdM rolls N dice of M sides (Dice.Roll); empty = 0; anything else throws.</summary>
        int RollDie(string die) => Dice.Roll(die);

        int GetStat(Combatant c,string s)=>s switch{"POW"=>c.POW,"AGI"=>c.AGI,"STA"=>c.STA,"INT"=>c.INT,"CUN"=>c.CUN,"PER"=>c.PER,_=>1};

        int GetDefense(Combatant c, string d)
        {
            int baseVal = d switch
            {
                "AD"     => c.AD,
                "Reflex" => c.Reflex,
                "Moxie"  => c.Moxie,
                "Metal"  => c.Metal,
                _        => c.AD
            };

            // Apply MoxiePenalty condition — Darkness of the Void debuff
            if (d == "Moxie")
            {
                var penalty = c.Conditions.FirstOrDefault(x => x.Name == "MoxiePenalty");
                if (penalty != null) baseVal -= penalty.Value;
            }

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

        /// <summary>A monster ability's reach: "Range N" in its attack formula or description, else melee (1).</summary>
        static int StatedRange(EnemyAbilityEntry e)
        {
            var m = RangeText.Match((e.attackFormula ?? "") + " " + (e.description ?? ""));
            return m.Success ? int.Parse(m.Groups[1].Value) : 1;
        }

        /// <summary>
        /// The damage type of a monster ability, from the types EnemyDef checked at load.
        /// CombatAbility carries one type; a multi-typed attack needs the all-types resistance
        /// rule (VoL §4), which is not built yet — refuse rather than drop a type.
        /// </summary>
        static string SingleDamageType(EnemyAbilityEntry e, EnemyDef def)
        {
            if (e.damageTypes.Count > 1)
                throw new System.NotSupportedException(
                    $"{def.defName} '{e.name}' deals {string.Join(" + ", e.damageTypes)}: multi-typed damage is not supported yet");
            return e.damageTypes.Count == 1 ? e.damageTypes[0] : "";
        }

        // ── Builders ──────────────────────────────────────────────────────────

        List<Combatant> BuildParty()
        {
            var party = new List<Combatant>
            {
                CharacterBuilder.BuildVorn(),
                CharacterBuilder.BuildGrukka(),
                CharacterBuilder.BuildMosskin(),
                CharacterBuilder.BuildSkarrix()
            };
            // The PCs are hard-coded, so check their damage types here ("" = deals no typed damage)
            foreach (var c in party)
                foreach (var ab in c.AtWills.Concat(c.CooldownAbilities))
                {
                    if (!string.IsNullOrEmpty(ab.DamageType))
                        DamageTypes.Require(ab.DamageType, $"{c.Name} '{ab.Name}'");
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
        { var c=new Combatant{Name=name,Role=def.role,IsPlayerCharacter=false,IsMinion=def.IsMinion,IsPrime=def.IsPrime,POW=def.pow,AGI=def.agi,STA=def.sta,INT=def.intel,CUN=def.cun,PER=def.per,AD=def.ad,Reflex=def.reflex,Moxie=def.moxie,Metal=def.metal,Speed=def.speed};
          c.MaxPD=c.CurrentPD=def.IsMinion?1:def.pd; c.LifePoints=def.IsMinion?1:def.lifePoints;
          foreach(var kvp in def.resistances) c.Resistances[kvp.Key]=kvp.Value;
          foreach(var a in def.atWillAbilities){var ab=ParseAbility(a,def,0);if(ab!=null)c.AtWills.Add(ab);}
          foreach(var a in def.rechargeAbilities){var ab=ParseAbility(a,def,a.cooldown);if(ab!=null)c.CooldownAbilities.Add(ab);}
          return c; }

        /// <param name="cooldown">0 = at-will; N = CD N (starts the encounter ready).</param>
        CombatAbility ParseAbility(EnemyAbilityEntry e, EnemyDef def, int cooldown)
        {
            var ab = new CombatAbility
            {
                Name         = e.name,
                CooldownType = cooldown > 0 ? $"CD{cooldown}" : "AtWill",
                Description  = e.description,
                Range        = StatedRange(e),
                ConditionEnds= StatedConditionEnd(e),
                FixedDamage  = def.IsMinion ? def.minionFixedDamage : 0,
                DamageType   = def.IsMinion ? def.minionDamageType : ""
            };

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
                ab.DamageType     = SingleDamageType(e, def);
            }
            else if (!def.IsMinion && def.atWillAbilities.Count > 0)
            {
                // Recharge ability with no formula — use first at-will as template
                var template = def.atWillAbilities[0];
                if (!string.IsNullOrEmpty(template.damageFormula))
                {
                    SetDice(ab, template.damageFormula);
                    ab.DamageStat     = DamageFormula.Stat(template.damageFormula);
                    ab.DamageType     = SingleDamageType(template, def);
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
            return ab;
        }
    }

    // ── Results (headless summary) ────────────────────────────────────────────

    public class EncounterResult
    {
        public int    Index;
        /// <summary>"Party", "Enemies", or "None (round limit)" (the log still says PARTY DEFEATED for the last).</summary>
        public string Winner = "None (round limit)";
        /// <summary>Last round started.</summary>
        public int    Rounds;
        public List<CombatantResult>    Combatants       = new List<CombatantResult>();
        /// <summary>PD actually lost by targets (after resistance and shielding), by ability name.</summary>
        public Dictionary<string, int>  DamageByAbility  = new Dictionary<string, int>();
        /// <summary>Every damage application that left 0 or 1 PD of damage.</summary>
        public List<LowDamageAttack>    LowDamageAttacks = new List<LowDamageAttack>();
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

    public class LowDamageAttack
    {
        public int    Round;
        public string Attacker, Target, Ability, DamageType;
        public int    Raw, Resisted, Absorbed, Dealt;
        public bool   OnHit;
    }
}
