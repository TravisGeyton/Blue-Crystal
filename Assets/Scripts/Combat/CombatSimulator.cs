using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// The on-screen simulator: runs a CombatRunner as a coroutine (animate = true),
    /// reporting to CombatUI. The simulation itself lives in CombatRunner; the headless
    /// path (BlueCrystal.Sim.Headless) runs the same class without this MonoBehaviour.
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
        [Tooltip("A generated battlemap per encounter: Forest, Marsh, Highland, Grassland, Barrens; 'Forest+Marsh' or 'Forest+Marsh:20' blends one in. Empty = no generation.")]
        public string Biome   = "";
        [Tooltip("A map file every encounter: Core/Maps/<name>.xml or a path. Wins over Biome. Both empty = the open GridWidth x GridHeight field.")]
        public string MapName = "";
        [Tooltip("A human plays the PCs (player control pass 1); the monsters keep the AI. Off = the AI plays both sides.")]
        public bool HumanPlaysParty = true;

        private CombatRunner _runner;
        private HumanPlayer  _human;

        void Start()
        {
            if (RandomSeed != 0) Random.InitState(RandomSeed);
            var ui = CombatUI.Instance;
            AIBehaviourRegistry.RegisterDefaults();
            _runner = new CombatRunner(ui, animate: true, host: this)
            {
                MapSeedBase = RandomSeed != 0 ? RandomSeed : System.Environment.TickCount,   // map seed = this × 1000 + encounter
            };
            SyncSettings();
            if (HumanPlaysParty) AttachHuman(ui);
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
