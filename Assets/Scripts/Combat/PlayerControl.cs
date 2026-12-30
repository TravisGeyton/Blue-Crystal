using System.Collections.Generic;
using System.Linq;

namespace BlueCrystal.Combat
{
    /// <summary>What the player asks for on a PC's turn (player control pass 1). The runner checks and carries it out with
    /// the same code the AI uses; a command it can't carry out is logged and costs nothing.</summary>
    public enum CommandKind
    {
        EndTurn,
        Move,              // walk to Cell (Move Action; cheapest route, through allies, opening a door on the way)
        Maneuver,          // 1-space Combat Maneuver to Cell (Move Action; no Opportunity Attacks)
        Stand,             // stand up from Prone (Move Action)
        Ability,           // use Ability on Target (Area: the chosen Blast / Line squares)
        Defend,            // DEFEND (Standard)
        Defiance,          // Defiance (Standard, CD 5, a Rally)
        HeroicOpportunity, // spend one: an extra Standard Action this turn
        Rally,             // between encounters: Target spends a Rally at base value (no action)
        EndRest,           // between encounters: done spending Rallies
    }

    public class PlayerCommand
    {
        public CommandKind        Kind;
        public GridPosition       Cell;
        public CombatAbility      Ability;
        public Combatant          Target;
        public List<GridPosition> Area;

        public static PlayerCommand Of(CommandKind k) => new PlayerCommand { Kind = k };
        public override string ToString() => $"{Kind}{(Ability != null ? " " + Ability.Name : "")}{(Target != null ? " -> " + Target.Name : "")}";
    }

    /// <summary>An attack roll before it is made (CombatRunner.PreviewAttack): d20 + Attack + Bonus vs Defense.</summary>
    public class AttackPreview
    {
        public string Stat, DefName;
        public int    Attack, Defense, Bonus, Need, ChancePct;
        public List<(string label, int value)> Mods = new List<(string label, int value)>();

        public override string ToString()
        {
            string mods = string.Concat(Mods.Select(m => $" {m.value:+0;-0} ({m.label})"));
            return $"d20 + {Attack} {Stat}{mods}  vs  {DefName} {Defense}  ->  needs {System.Math.Max(Need, 1)}+ ({ChancePct}%)";
        }
    }

    /// <summary>
    /// The human side of the table: the UI posts commands here, the runner takes them on a PC's turn (CombatRunner.Human;
    /// null = the AI plays the PCs, as headless always does). Bot, when set, answers instead of the queue: the headless
    /// -humanbot test drives the human code path with it.
    /// </summary>
    public class HumanPlayer
    {
        readonly Queue<PlayerCommand> _queue = new Queue<PlayerCommand>();

        /// <summary>Opportunity Attacks are a choice (take or let it go); the sim can't stop mid-move to ask, so the choice is
        /// this standing setting. On = take every one, as the AI does.</summary>
        public bool TakeOpportunityAttacks = true;

        /// <summary>A scripted player (tests): asked for the next command whenever the runner waits.</summary>
        public System.Func<CombatRunner, Combatant, PlayerCommand> Bot;

        /// <summary>A PC's turn starts / the runner's state changed (redraw) / the turn ended.</summary>
        public event System.Action<Combatant> TurnStarted, TurnEnded;
        public event System.Action Changed;
        /// <summary>Between encounters: the party may spend Rallies (VOL_RULES §5) until EndRest.</summary>
        public event System.Action<List<Combatant>> RestStarted;
        public event System.Action RestEnded;

        /// <summary>True while the runner is waiting for this player.</summary>
        public bool Waiting { get; internal set; }

        public void Post(PlayerCommand c) { if (c != null) _queue.Enqueue(c); }

        internal PlayerCommand Next(CombatRunner runner, Combatant actor)
        {
            if (Bot != null && Bot(runner, actor) is PlayerCommand c) return c;   // null: the bot acted through the UI (queue)
            return _queue.Count > 0 ? _queue.Dequeue() : null;
        }

        /// <summary>Commands posted and not yet taken.</summary>
        public int Pending => _queue.Count;
        public PlayerCommand PeekPending() => _queue.Count > 0 ? _queue.Peek() : null;

        /// <summary>Destroy a UI object; DestroyImmediate outside Play mode (the batch-mode UI test).</summary>
        public static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }

        internal void BeginTurn(Combatant a) { _queue.Clear(); TurnStarted?.Invoke(a); }
        internal void EndTurn(Combatant a)   { Waiting = false; TurnEnded?.Invoke(a); }
        internal void NotifyChanged()        => Changed?.Invoke();
        internal void BeginRest(List<Combatant> party) { _queue.Clear(); RestStarted?.Invoke(party); }
        internal void EndRest()              { Waiting = false; RestEnded?.Invoke(); }
    }
}
