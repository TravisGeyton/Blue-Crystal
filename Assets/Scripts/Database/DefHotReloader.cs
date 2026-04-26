using System.IO;
using System.Threading;
using BlueCrystal.Database;
using UnityEngine;

#if UNITY_EDITOR
namespace BlueCrystal.Database
{
    /// <summary>
    /// Watches the Data directory for XML file changes and triggers a hot-reload.
    /// Editor-only — in builds, data is loaded once at startup.
    ///
    /// Attach this component to a persistent GameObject in your scene
    /// (or a dedicated "GameManager" object).
    ///
    /// FileSystemWatcher fires on a background thread — changes are queued
    /// and processed on the main Unity thread on the next Update.
    /// </summary>
    public class DefHotReloader : MonoBehaviour
    {
        [Header("Hot Reload Settings")]
        [Tooltip("Seconds to wait after a file change before reloading (debounce).")]
        public float reloadDelay = 0.5f;

        private FileSystemWatcher _watcher;
        private volatile bool _reloadQueued;
        private float _reloadTimer;
        private string _watchPath;

        // ── Unity lifecycle ───────────────────────────────────────────────────

        private void Awake()
        {
            _watchPath = Path.Combine(Application.streamingAssetsPath, "Data");
            SetupWatcher();
            Debug.Log($"[BlueCrystal] HotReloader watching: {_watchPath}");
        }

        private void Update()
        {
            if (!_reloadQueued) return;

            _reloadTimer += Time.deltaTime;
            if (_reloadTimer >= reloadDelay)
            {
                _reloadQueued = false;
                _reloadTimer  = 0f;
                PerformReload();
            }
        }

        private void OnDestroy()
        {
            _watcher?.Dispose();
        }

        // ── Watcher setup ─────────────────────────────────────────────────────

        private void SetupWatcher()
        {
            if (!Directory.Exists(_watchPath))
            {
                Debug.LogWarning($"[BlueCrystal] HotReloader: Data directory not found at {_watchPath}");
                return;
            }

            _watcher = new FileSystemWatcher(_watchPath, "*.xml")
            {
                IncludeSubdirectories   = true,
                NotifyFilter            = NotifyFilters.LastWrite | NotifyFilters.FileName,
                EnableRaisingEvents     = true,
            };

            // These all fire on a background thread — just queue a flag
            _watcher.Changed += OnFileChanged;
            _watcher.Created += OnFileChanged;
            _watcher.Deleted += OnFileChanged;
            _watcher.Renamed += OnFileRenamed;
        }

        // ── File system callbacks (background thread) ─────────────────────────

        private void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            Debug.Log($"[BlueCrystal] HotReloader: Detected change in {e.Name}");
            QueueReload();
        }

        private void OnFileRenamed(object sender, RenamedEventArgs e)
        {
            Debug.Log($"[BlueCrystal] HotReloader: Detected rename {e.OldName} → {e.Name}");
            QueueReload();
        }

        private void QueueReload()
        {
            // Interlocked write — safe from background thread
            Interlocked.Exchange(ref _reloadTimer, 0f);
            _reloadQueued = true;
        }

        // ── Reload ────────────────────────────────────────────────────────────

        private void PerformReload()
        {
            Debug.Log("[BlueCrystal] HotReloader: Reloading all Defs...");
            try
            {
                DefLoader.Reload();
                Debug.Log("[BlueCrystal] HotReloader: Reload complete.");
                OnReloadComplete();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[BlueCrystal] HotReloader: Reload failed!\n{ex}");
            }
        }

        /// <summary>
        /// Override or subscribe to this to respond to a successful hot-reload.
        /// e.g. refresh UI tooltips, re-read cached Def references.
        /// </summary>
        protected virtual void OnReloadComplete()
        {
            // Broadcast to any listeners
            ReloadCompleteEvent?.Invoke();
        }

        // ── Static event ──────────────────────────────────────────────────────

        /// <summary>
        /// Fired on the main thread after a successful hot-reload.
        /// Subscribe to refresh any cached Def references.
        /// </summary>
        public static event System.Action ReloadCompleteEvent;

        // ── Manual trigger ────────────────────────────────────────────────────

        /// <summary>Manually trigger a hot-reload from the Unity Editor menu.</summary>
        [UnityEditor.MenuItem("BlueCrystal/Reload All Defs")]
        public static void ManualReload()
        {
            Debug.Log("[BlueCrystal] Manual reload triggered.");
            DefLoader.Reload();
        }
    }
}
#endif
