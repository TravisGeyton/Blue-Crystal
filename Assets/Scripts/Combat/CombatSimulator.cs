using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// The on-screen simulator: runs a CombatRunner as a coroutine (animate = true),
    /// reporting to CombatUI. The simulation itself lives in CombatRunner; the headless
    /// path (BlueCrystal.Sim.Headless) runs the same class without this MonoBehaviour.
    /// With ShowPlayMenu (default) it starts at the Play screen: pick a map and a seed, then play the party
    /// (the monsters keep the AI) or watch the AI play both sides.
    /// </summary>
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
        [Tooltip("A generated battlemap per encounter: Forest, Marsh, Highland, Grassland, Barrens, Cave[:Flooded|Collapsed|Open], Dungeon[:Ruin|Intact|Crypt]; 'Forest+Marsh' or 'Forest+Marsh:20' blends one in. Empty = no generation.")]
        public string Biome   = "";
        [Tooltip("A map file every encounter: Core/Maps/<name>.xml or a path. Wins over Biome. Both empty = the open GridWidth x GridHeight field.")]
        public string MapName = "";
        [Tooltip("Start at the Play screen (map, seed, encounters; play or watch). Off = start at once with the settings above.")]
        public bool ShowPlayMenu = true;
        [Tooltip("Without the Play screen: a human plays the PCs (player control pass 1); the monsters keep the AI. Off = the AI plays both sides.")]
        public bool HumanPlaysParty = true;

        private CombatRunner _runner;
        private HumanPlayer  _human;

        void Start()
        {
            AIBehaviourRegistry.RegisterDefaults();
            var ui = CombatUI.Instance;
            if (ShowPlayMenu) ui.ShowPlayMenu(Biome, RandomSeed, Mathf.Max(1, SimulationCount), StartRun);
            else StartRun(Biome, RandomSeed, SimulationCount, HumanPlaysParty);
        }

        /// <summary>Start the run: `biome` "" = the open field; seed 0 = random (the seed used is shown in the title).</summary>
        void StartRun(string biome, int seed, int encounters, bool human)
        {
            int used = seed != 0 ? seed : System.Environment.TickCount & 0x7FFFFFFF;
            Random.InitState(used);
            Biome = biome; SimulationCount = encounters; RandomSeed = used;
            var ui = CombatUI.Instance;
            ui.SetTitle($"THE BLUE CRYSTAL  ·  {(human ? "you play the party" : "watching: AI vs AI")}  ·  " +
                        $"{(string.IsNullOrEmpty(biome) ? "Open field" : biome)}  ·  seed {used}  ·  {encounters} encounter(s)");
            _runner = new CombatRunner(ui, animate: true, host: this)
            {
                MapSeedBase = used,   // map seed = this × 1000 + encounter
            };
            SyncSettings();
            if (human) AttachHuman(ui);
            StartCoroutine(_runner.Run());
        }

        /// <summary>The PCs' turns wait for the player-control panel (under the grid).</summary>
        void AttachHuman(CombatUI ui)
        {
            _human = new HumanPlayer();
            _runner.Human = _human;
            ui.ActionArea.gameObject.SetActive(true);
            var panel = ui.ActionArea.gameObject.AddComponent<PlayerPanel>();
            panel.Init(_runner, _human, ui.UIFont);
        }

        // The runner used to read these fields directly, so inspector edits during
        // Play took effect immediately. Keep that: copy them across every frame.
        void Update() => SyncSettings();

        void SyncSettings()
        {
            if (_runner == null) return;
            _runner.ActionDelay     = ActionDelay;
            _runner.RoundDelay      = RoundDelay;
            _runner.GridWidth       = GridWidth;
            _runner.GridHeight      = GridHeight;
            _runner.SimulationCount = SimulationCount;
            _runner.BiomeSpec       = Biome;
            _runner.MapName         = MapName;
        }
    }
}
