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

        private CombatRunner _runner;

        void Start()
        {
            if (RandomSeed != 0) Random.InitState(RandomSeed);
            var ui = CombatUI.Instance;
            AIBehaviourRegistry.RegisterDefaults();
            _runner = new CombatRunner(ui, animate: true, host: this);
            SyncSettings();
            StartCoroutine(_runner.Run());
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
        }
    }
}
