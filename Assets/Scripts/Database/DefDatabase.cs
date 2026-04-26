using System;
using System.Collections.Generic;
using BlueCrystal.Defs;
using UnityEngine;

namespace BlueCrystal.Database
{
    /// <summary>
    /// Generic runtime database for a single Def type.
    /// All Defs are stored by their defName for O(1) lookup.
    ///
    /// Usage:
    ///   var weapon = DefDatabase&lt;WeaponDef&gt;.GetNamed("Greatsword");
    ///   var all    = DefDatabase&lt;WeaponDef&gt;.AllDefs;
    /// </summary>
    public static class DefDatabase<T> where T : BaseDef
    {
        private static readonly Dictionary<string, T> _defs = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>All registered Defs of this type.</summary>
        public static IEnumerable<T> AllDefs => _defs.Values;

        /// <summary>Count of registered Defs.</summary>
        public static int Count => _defs.Count;

        /// <summary>
        /// Look up a Def by defName. Returns null and logs an error if not found.
        /// </summary>
        public static T GetNamed(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return null;
            if (_defs.TryGetValue(defName, out T def)) return def;
            Debug.LogError($"[BlueCrystal] {typeof(T).Name} not found: '{defName}'");
            return null;
        }

        /// <summary>
        /// Look up a Def by defName. Returns null silently if not found.
        /// Use when absence is expected (optional cross-references).
        /// </summary>
        public static T GetNamedSilent(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return null;
            _defs.TryGetValue(defName, out T def);
            return def;
        }

        /// <summary>Returns true if a Def with this defName is registered.</summary>
        public static bool Exists(string defName)
            => !string.IsNullOrEmpty(defName) && _defs.ContainsKey(defName);

        // ── Registration ──────────────────────────────────────────────────────

        /// <summary>
        /// Register a Def. If a Def with the same defName already exists,
        /// it is replaced (mod override behaviour).
        /// </summary>
        public static void Register(T def)
        {
            if (def == null || string.IsNullOrEmpty(def.defName))
            {
                Debug.LogWarning($"[BlueCrystal] Attempted to register a null or unnamed {typeof(T).Name}.");
                return;
            }

            if (_defs.ContainsKey(def.defName))
                Debug.Log($"[BlueCrystal] {typeof(T).Name} '{def.defName}' overridden by mod.");

            _defs[def.defName] = def;
        }

        /// <summary>
        /// Remove a Def by defName. Used when patching removes a definition.
        /// </summary>
        public static void Remove(string defName)
        {
            if (_defs.Remove(defName))
                Debug.Log($"[BlueCrystal] {typeof(T).Name} '{defName}' removed.");
            else
                Debug.LogWarning($"[BlueCrystal] Tried to remove non-existent {typeof(T).Name} '{defName}'.");
        }

        /// <summary>Clears all registered Defs. Called before a full reload.</summary>
        public static void Clear()
        {
            _defs.Clear();
        }

        /// <summary>
        /// Calls ResolveReferences on all registered Defs.
        /// Called after all Defs and mods are loaded.
        /// </summary>
        public static void ResolveAllReferences()
        {
            foreach (var def in _defs.Values)
            {
                try { def.ResolveReferences(); }
                catch (Exception ex)
                {
                    Debug.LogError($"[BlueCrystal] Error resolving references on {def}: {ex.Message}");
                }
            }
        }
    }
}
