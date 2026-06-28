using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BlueCrystal.Database;
using BlueCrystal.Defs;
using UnityEngine;

namespace BlueCrystal.Combat
{
    public class CombatSimulator : MonoBehaviour
    {
        [Header("Simulation Settings")]
        public float ActionDelay    = 0.5f;
        public float RoundDelay     = 1.0f;
        public int   RandomSeed     = 0;
        public int   GridWidth      = 16;
        public int   GridHeight     = 10;
        [Tooltip("How many consecutive encounters to run. Party HP and Rallies carry over between encounters.")]
        public int   SimulationCount = 1;

        private CombatUI   _ui;
        private CombatGrid _grid;

        void Start()
        {
            if (RandomSeed != 0) Random.InitState(RandomSeed);
            _ui = CombatUI.Instance;
            AIBehaviourRegistry.RegisterDefaults();
            StartCoroutine(RunSimulation());
        }

        // ── Simulation ────────────────────────────────────────────────────────

        IEnumerator RunSimulation()
        {
            _ui.SetStatus("Loading data...");
            yield return null;
            DefLoader.LoadAll();

            // Build party once — HP carries over between encounters
            var party = BuildParty();

            // Register party cards once
            foreach (var c in party) _ui.RegisterCombatant(c);

            for (int encounter = 1; encounter <= SimulationCount; encounter++)
            {
                // Check if party is still alive from last encounter
                if (!party.Any(c => c.IsAlive))
                {
                    _ui.AddLogLine($"== ALL PARTY MEMBERS DEAD — simulation ended at encounter {encounter-1} ==", Color.red);
                    yield break;
                }

                _ui.AddLogLine($"\n{'#',60}", Color.yellow);
                _ui.AddLogLine($"  ENCOUNTER {encounter} of {SimulationCount}", Color.yellow);
                _ui.AddLogLine($"{'#',60}", Color.yellow);

                // Log party status coming in
                foreach (var c in party.Where(p => p.IsAlive))
                    _ui.AddLogLine($"  {c.Name,-26} PD:{c.CurrentPD}/{c.MaxPD}  Rallies:{c.Rallies}", Color.gray);

                _ui.SetStatus($"Encounter {encounter}/{SimulationCount} — Building...");
                yield return null;

                // Fresh grid and enemies each encounter
                _grid = new CombatGrid(GridWidth, GridHeight);
                var enemies = BuildEncounter();
                var all = new List<Combatant>();
                all.AddRange(party.Where(c => c.IsAlive));
                all.AddRange(enemies);

                // Register new enemies — unregister dead party members
                foreach (var e in enemies) _ui.RegisterCombatant(e);

                // Place on grid
                PlaceCombatants(party.Where(c => c.IsAlive).ToList(), enemies);

                // Re-init grid visual
                yield return null;
                _ui.InitialiseGrid(_grid, all);

                yield return new WaitForSeconds(0.5f);
                yield return StartCoroutine(RunCombat(party.Where(c=>c.IsAlive).ToList(),
                                                       enemies, all));

                // Between encounters — reset enemy cooldowns, restore minion Rally minimum
                // Party keeps current PD and Rallies (attrition is the point)
                foreach (var c in party.Where(p => p.IsAlive))
                {
                    // Reset cooldowns between encounters but NOT HP or Rallies
                    foreach (var ab in c.Recharges) ab.IsAvailable = false;
                    c.Conditions.Clear();
                }

                if (encounter < SimulationCount)
                {
                    _ui.AddLogLine($"  -- Party rests briefly between encounters --", Color.gray);
                    yield return new WaitForSeconds(RoundDelay * 2);
                }
            }

            _ui.AddLogLine($"\n== SIMULATION COMPLETE ({SimulationCount} encounters) ==", Color.yellow);
            // Final party status
            foreach (var c in party)
                _ui.AddLogLine($"  {c.Name,-26} {(c.IsAlive ? $"PD:{c.CurrentPD}/{c.MaxPD}  Rallies:{c.Rallies}" : "DEAD")}", 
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

            _ui.AddLogLine("== INITIATIVE ===========================================", Color.white);
            foreach (var (c, roll) in initiative)
                _ui.AddLogLine($"  {c.Name,-26} +{roll}", Color.gray);

            yield return new WaitForSeconds(RoundDelay);

            int round = 1;
            while (round <= 30)
            {
                if (!party.Any(c=>c.IsAlive) || !enemies.Any(c=>c.IsAlive)) break;

                _ui.SetRound(round);
                _ui.LogRound(round);
                yield return new WaitForSeconds(ActionDelay);

                foreach (var (combatant, _) in initiative)
                {
                    if (!combatant.IsAlive) continue;
                    if (!party.Any(c=>c.IsAlive) || !enemies.Any(c=>c.IsAlive)) goto End;

                    GridVisual.Instance?.SetCurrentActor(combatant);

                    if (combatant.IsDowned)
                    {
                        yield return StartCoroutine(ResolveDeathSave(combatant));
                        _ui.UpdateCombatant(combatant);
                        if (!combatant.IsAlive) { _grid.Remove(combatant); GridVisual.Instance?.UpdateToken(combatant); }
                        yield return new WaitForSeconds(ActionDelay);
                        continue;
                    }

                    StartOfTurn(combatant);
                    _ui.SetCurrentActorName(combatant.Name);
                    _ui.SetStatus($"{combatant.Name}'s turn...",
                        combatant.IsPlayerCharacter ? Color.cyan : new Color(1f,0.4f,0.2f));

                    if (combatant.IsPlayerCharacter)
                        yield return StartCoroutine(PlayerTurn(combatant, enemies, party));
                    else
                        yield return StartCoroutine(EnemyTurn(combatant, party, enemies));

                    foreach (var c in all) { _ui.UpdateCombatant(c); GridVisual.Instance?.UpdateToken(c); }
                    GridVisual.Instance?.ClearHighlights();
                    yield return new WaitForSeconds(ActionDelay);
                }

                foreach (var c in all) if (c.IsAlive && !c.IsDowned)
                {
                    c.TickConditions();
                    // Tick cooldowns for player characters
                    if (c.IsPlayerCharacter)
                        foreach (var ab in c.Recharges) ab.TickCooldown();
                }
                round++;
                yield return new WaitForSeconds(RoundDelay);
            }

            End:
            bool won = enemies.All(e=>!e.IsAlive);
            _ui.SetStatus(won?"PARTY VICTORIOUS!":"PARTY DEFEATED", won?Color.green:Color.red);
            _ui.LogResult(won);
            GridVisual.Instance?.ClearHighlights();
        }

        // ── Start of Turn ─────────────────────────────────────────────────────

        void StartOfTurn(Combatant c)
        {
            if (c.IsPrime)
                for (int i=c.Conditions.Count-1; i>=0; i--)
                    if (c.TrySave()) { _ui.LogStatus($"  [PRIME SAVE] {c.Name} saves vs {c.Conditions[i].Name}"); c.Conditions.RemoveAt(i); }

            // Recharge rolls are NPC-only — PC abilities use flat cooldown ticking
            if (!c.IsPlayerCharacter)
            {
                foreach (var ab in c.Recharges.Where(a => !a.IsAvailable))
                {
                    int roll = Random.Range(1, 7);
                    if (roll >= ab.RechargeOn) { ab.IsAvailable = true; _ui.LogRecharge(c.Name, ab.Name, roll); }
                }
            }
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
                    _ui.LogRally(wounded.Name, h);
                    _ui.UpdateCombatant(wounded);
                    yield break;
                }
            }

            // Pick best ability — PCs use cooldown ticking, not recharge rolls
            // Prefer a CD ability that's off cooldown, fall back to at-will
            var ability = actor.Recharges.FirstOrDefault(a => !a.IsOnCooldown)
                       ?? actor.AtWills.FirstOrDefault();
            if (ability == null) yield break;

            bool isRanged = IsRangedAbility(ability);
            int  range    = isRanged ? 10 : 1;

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
                    _ui.LogStatus($"  {actor.Name} moves {path.Count} space(s) toward {nearest.Name}");
                    GridVisual.Instance?.HighlightPath(path);
                    GridVisual.Instance?.UpdateToken(actor);
                    yield return new WaitForSeconds(ActionDelay * 0.5f);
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
                _ui.LogStatus($"  {actor.Name} moved but still out of range.");
                yield break;
            }

            // STEP 3: Attack
            bool flanking = _grid.HasFlankingBonus(actor, target, party);
            GridVisual.Instance?.HighlightAttack(target);
            yield return StartCoroutine(ResolveAttack(actor, target, ability, party, flanking));
        }

        // ── Enemy Turn ────────────────────────────────────────────────────────

        IEnumerator EnemyTurn(Combatant actor, List<Combatant> party,
                               List<Combatant> enemies)
        {
            if (actor.HasCondition("Stunned")||actor.HasCondition("Immobilized"))
            { _ui.LogStatus($"  {actor.Name} is held — skips turn."); yield break; }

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

            _ui.LogStatus($"  [{behaviourKey}] {actor.Name}: {decision.Reasoning}");

            switch (decision.Action)
            {
                case AIDecision.ActionType.Attack:
                    if (decision.Target != null && decision.Ability != null)
                    {
                        // Move into range first if needed
                        int range = IsRangedAbility(decision.Ability) ? 10 : 1;
                        if (!_grid.IsInMeleeRange(actor, decision.Target, range))
                        {
                            var path = _grid.MoveToward(actor,
                                _grid.GetPosition(decision.Target), actor.Speed, range);
                            if (path.Count > 0)
                            {
                                GridVisual.Instance?.HighlightPath(path);
                                GridVisual.Instance?.UpdateToken(actor);
                                yield return new WaitForSeconds(ActionDelay * 0.5f);
                            }
                        }

                        if (_grid.IsInMeleeRange(actor, decision.Target, range))
                        {
                            bool flanking = _grid.HasFlankingBonus(actor, decision.Target,
                                enemies.Where(e=>e.IsAlive&&e!=actor).ToList());
                            GridVisual.Instance?.HighlightAttack(decision.Target);
                            yield return StartCoroutine(ResolveAttack(actor, decision.Target,
                                decision.Ability, enemies, flanking));
                        }
                        else
                            _ui.LogStatus($"    {actor.Name} couldn't reach {decision.Target.Name}");
                    }
                    break;

                case AIDecision.ActionType.Move:
                case AIDecision.ActionType.Retreat:
                    var movePath = _grid.MoveToward(actor, decision.MoveDestination,
                                                     actor.Speed);
                    if (movePath.Count > 0)
                    {
                        GridVisual.Instance?.HighlightPath(movePath);
                        GridVisual.Instance?.UpdateToken(actor);
                        _ui.LogStatus($"    {actor.Name} moves {movePath.Count} spaces");
                    }
                    break;

                case AIDecision.ActionType.Wait:
                    _ui.LogStatus($"    {actor.Name} waits.");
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
                yield return StartCoroutine(ApplySelfUtility(attacker, ability));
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

            if (hasFlanking) _ui.LogStatus($"    [FLANKING] +2 to hit!");

            // Minion fixed damage path
            if (attacker.IsMinion && ability.FixedDamage > 0)
            {
                if (hit)
                {
                    _ui.LogHit(attacker.Name, target.Name, ability.Name,
                               d20, atkVal, bonus, total, def, defName, false);
                    if (target.IsMinion) { target.CurrentPD=0; target.LifePoints=0; _ui.LogDeath(target.Name,true); _grid.Remove(target); }
                    else ApplyDamage(target, ability.FixedDamage, ability.DamageType, false);
                }
                else
                    _ui.LogMiss(attacker.Name, target.Name, ability.Name,
                                d20, atkVal, bonus, total, def, defName);
                yield break;
            }

            bool isCrit = hit && (Random.value < 0.05f || target.HasCondition("Helpless"));

            if (hit)
            {
                _ui.LogHit(attacker.Name, target.Name, ability.Name,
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
                        _ui.LogStatus($"    [BURST {ability.BurstRadius}] Also hitting {burstTargets.Count} additional target(s)!");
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
                        _ui.LogStatus($"    [CLEAVE] Also hitting {adjacent.Name}!");
                    }
                }

                // Apply damage + effects to all targets
                foreach (var t in targets)
                {
                    if (!t.IsAlive) continue;
                    int dmg = RollDamage(attacker, ability);
                    if (isCrit && t == target) dmg *= 2;
                    if (attacker.IsPlayerCharacter) dmg += 2; // tree damage bonus
                    ApplyDamage(t, dmg, ability.DamageType, isCrit && t == target);

                    if (!string.IsNullOrEmpty(ability.ConditionApplied) && t.IsAlive)
                    {
                        // MoxiePenalty stores 1+INT as its value so GetDefense can subtract it
                        int condValue = ability.ConditionApplied == "MoxiePenalty"
                            ? 1 + GetStat(attacker, "INT")
                            : 0;
                        t.AddCondition(ability.ConditionApplied, 1, condValue);
                        string displayName = ability.ConditionApplied == "MoxiePenalty"
                            ? $"Moxie Penalty -{condValue}"
                            : ability.ConditionApplied;
                        _ui.LogCondition(t.Name, displayName);
                    }

                    if (!string.IsNullOrEmpty(ability.OngoingDamageStat) && t.IsAlive)
                    {
                        int ongoingAmt = GetStat(attacker, ability.OngoingDamageStat);
                        _ui.LogStatus($"    {t.Name} gains ongoing {ongoingAmt} {ability.OngoingDamageType} dmg (save ends).");
                        t.AddCondition($"Ongoing_{ability.OngoingDamageType}_{ongoingAmt}", 2);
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
                        if (moved > 0) _ui.LogStatus($"    {t.Name} {mt.ToLower()}ed {moved} space(s).");
                    }
                }

                // Self effects on hit
                if (!string.IsNullOrEmpty(ability.SelfHealStat))
                {
                    int healAmt = GetStat(attacker, ability.SelfHealStat);
                    attacker.CurrentPD = Mathf.Min(attacker.CurrentPD + healAmt, attacker.MaxPD);
                    _ui.LogStatus($"    {attacker.Name} heals {healAmt} PD from {ability.Name}.");
                    _ui.UpdateCombatant(attacker);
                }

                if (!string.IsNullOrEmpty(ability.ShieldingStat))
                {
                    int shieldAmt = GetStat(attacker, ability.ShieldingStat) + RollDie("2d6");
                    // Shielding doesn't stack — replace if higher
                    if (shieldAmt > attacker.Shielding)
                    {
                        attacker.Shielding = shieldAmt;
                        _ui.LogStatus($"    {attacker.Name} gains {shieldAmt} Shielding.");
                        _ui.UpdateCombatant(attacker);
                    }
                }

                if (ability.GrantsRally && attacker.Rallies > 0)
                {
                    attacker.Rallies--;
                    int h = attacker.RallyValue;
                    attacker.CurrentPD = Mathf.Min(attacker.CurrentPD + h, attacker.MaxPD);
                    _ui.LogRally(attacker.Name, h);
                    _ui.UpdateCombatant(attacker);
                }

                // Regen while on cooldown
                if (!string.IsNullOrEmpty(ability.RegenStat) && ability.RegenStat != "")
                    _ui.LogStatus($"    {attacker.Name} gains Regen {GetStat(attacker, ability.RegenStat)} while {ability.Name} is on cooldown.");
            }
            else
            {
                _ui.LogMiss(attacker.Name, target.Name, ability.Name,
                            d20, atkVal, bonus, total, def, defName);

                // Miss damage (Crushing tree passive — on miss deal POW)
                if (ability.MissDamage > 0 || (ability.Name.Contains("Unavoidable") && attacker.IsPlayerCharacter))
                {
                    int missDmg = GetStat(attacker, "POW");
                    if (missDmg > 0)
                    {
                        ApplyDamage(target, missDmg, ability.DamageType, false);
                        _ui.LogStatus($"    [CRUSHING PASSIVE] Miss still deals {missDmg} dmg.");
                    }
                }
            }

            // Tick cooldown after use
            ability.Use();

            yield return null;
        }

        IEnumerator ApplySelfUtility(Combatant actor, CombatAbility ability)
        {
            _ui.LogStatus($"  {actor.Name} uses {ability.Name}.");

            if (!string.IsNullOrEmpty(ability.ShieldingStat))
            {
                int shieldAmt = GetStat(actor, ability.ShieldingStat) + RollDie("2d6");
                if (shieldAmt > actor.Shielding)
                {
                    actor.Shielding = shieldAmt;
                    _ui.LogStatus($"    Gains {shieldAmt} Shielding.");
                    _ui.UpdateCombatant(actor);
                }
            }

            if (ability.GrantsRally && actor.Rallies > 0)
            {
                actor.Rallies--;
                int h = actor.RallyValue;
                actor.CurrentPD = Mathf.Min(actor.CurrentPD + h, actor.MaxPD);
                _ui.LogRally(actor.Name, h);
                _ui.UpdateCombatant(actor);
            }

            // Triage: restore rally value PD without consuming a rally
            if (ability.Name.Contains("Triage"))
            {
                int h = actor.RallyValue;
                actor.CurrentPD = Mathf.Min(actor.CurrentPD + h, actor.MaxPD);
                _ui.LogStatus($"    Triage restores {h} PD (no Rally consumed).");
                _ui.UpdateCombatant(actor);
            }

            ability.Use();
            yield return null;
        }

        // ── Damage ────────────────────────────────────────────────────────────

        void ApplyDamage(Combatant target, int raw, string dt, bool crit)
        {
            int resist = target.GetResistance(dt);
            int dmg    = Mathf.Max(0, raw - resist);
            if (resist > 0) _ui.LogResist(target.Name, resist, dt, raw, dmg);
            if (target.Shielding > 0) { int abs=Mathf.Min(target.Shielding,dmg); target.Shielding-=abs; dmg-=abs; _ui.LogStatus($"    Shield absorbs {abs}"); }
            target.CurrentPD -= dmg;
            _ui.LogDamage(target.Name, dmg, dt, crit?"(CRIT)":"");
            _ui.UpdateCombatant(target);
            if (target.CurrentPD <= 0)
            {
                target.CurrentPD = 0;
                if (!target.IsPlayerCharacter) { target.LifePoints=0; _ui.LogDeath(target.Name,target.IsMinion); _ui.MarkDead(target); _grid.Remove(target); }
                else _ui.LogDowned(target.Name);
            }
        }

        // ── Death Saves ───────────────────────────────────────────────────────

        IEnumerator ResolveDeathSave(Combatant c)
        {
            int roll=Random.Range(1,21); bool ok=roll>=11;
            _ui.LogDeathSave(c.Name,roll,ok);
            if (!ok) { c.LifePoints--; if (c.LifePoints<=0) _ui.LogDeath(c.Name,false); }
            yield return null;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        bool IsRangedAbility(CombatAbility ab)
            => ab != null && (ab.AttackStat=="PER" || ab.AttackStat=="INT" ||
               (!string.IsNullOrEmpty(ab.Description) && ab.Description.Contains("spaces")));

        int RollDamage(Combatant a, CombatAbility ab)
        {
            int t = 0;
            for (int i = 0; i < ab.WeaponDieCount; i++) t += RollDie(ab.WeaponDie);
            if (!string.IsNullOrEmpty(ab.DamageStat))  t += GetStat(a, ab.DamageStat);
            if (!string.IsNullOrEmpty(ab.DamageStat2)) t += GetStat(a, ab.DamageStat2);
            if (!string.IsNullOrEmpty(ab.BonusDice))   t += RollDie(ab.BonusDice);
            return Mathf.Max(1, t);
        }

        int RollDie(string die)
        { if(string.IsNullOrEmpty(die))return 0; int count=1; string dt=die; if(die.Contains("d")){var pts=die.Split('d');if(pts.Length==2){count=pts[0].Length>0?int.Parse(pts[0]):1;dt="d"+pts[1];}} int sides=dt switch{"d4"=>4,"d6"=>6,"d8"=>8,"d10"=>10,"d12"=>12,_=>6}; int t=0; for(int i=0;i<count;i++) t+=Random.Range(1,sides+1); return t; }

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

        string ExtractDie(string f){foreach(var d in new[]{"2d6","2d4","d12","d10","d8","d6","d4"})if(f.Contains(d))return d;return "d6";}
        string ExtractStat(string f){foreach(var s in new[]{"POW","AGI","STA","INT","CUN","PER"})if(f.Contains(s))return s;return "POW";}
        string ExtractDmgType(string f){foreach(var t in new[]{"Slashing","Crushing","Piercing","Void","Fire","Poison","Sonic","Mind"})if(f.Contains(t))return t;return "Slashing";}

        // ── Builders ──────────────────────────────────────────────────────────

        List<Combatant> BuildParty() => new List<Combatant>
        {
            CharacterBuilder.BuildVorn(),
            CharacterBuilder.BuildGrukka(),
            CharacterBuilder.BuildMosskin(),
            CharacterBuilder.BuildSkarrix()
        };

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
        { var c=new Combatant{Name=name,IsPlayerCharacter=false,IsMinion=def.IsMinion,IsPrime=def.IsPrime,POW=def.pow,AGI=def.agi,STA=def.sta,INT=def.intel,CUN=def.cun,PER=def.per,AD=def.ad,Reflex=def.reflex,Moxie=def.moxie,Metal=def.metal,Speed=def.speed};
          c.MaxPD=c.CurrentPD=def.IsMinion?1:def.pd; c.LifePoints=def.IsMinion?1:def.lifePoints;
          foreach(var kvp in def.resistances) c.Resistances[kvp.Key]=kvp.Value;
          foreach(var a in def.atWillAbilities){var ab=ParseAbility(a,def,0);if(ab!=null)c.AtWills.Add(ab);}
          foreach(var a in def.rechargeAbilities){var ab=ParseAbility(a,def,a.rechargeOn);if(ab!=null){ab.IsAvailable=false;c.Recharges.Add(ab);}}
          return c; }

        CombatAbility ParseAbility(EnemyAbilityEntry e, EnemyDef def, int rechargeOn)
        {
            var ab = new CombatAbility
            {
                Name         = e.name,
                RechargeOn   = rechargeOn,
                IsAvailable  = rechargeOn == 0,
                Description  = e.description,
                FixedDamage  = def.IsMinion ? def.minionFixedDamage : 0,
                DamageType   = def.IsMinion ? def.minionDamageType : "Slashing"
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
                ab.WeaponDie      = ExtractDie(e.damageFormula);
                ab.DamageStat     = ExtractStat(e.damageFormula);
                ab.DamageType     = ExtractDmgType(e.damageFormula);
                ab.WeaponDieCount = 1;
            }
            else if (!def.IsMinion && def.atWillAbilities.Count > 0)
            {
                // Recharge ability with no formula — use first at-will as template
                var template = def.atWillAbilities[0];
                if (!string.IsNullOrEmpty(template.damageFormula))
                {
                    ab.WeaponDie      = ExtractDie(template.damageFormula);
                    ab.DamageStat     = ExtractStat(template.damageFormula);
                    ab.DamageType     = ExtractDmgType(template.damageFormula);
                    ab.WeaponDieCount = 1;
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
}
