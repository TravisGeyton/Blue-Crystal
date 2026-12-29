using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using BlueCrystal.Defs;
using BlueCrystal.Patching;
using UnityEngine;

namespace BlueCrystal.Database
{
    /// <summary>
    /// Loads all Def XML files from disk and populates the DefDatabases.
    ///
    /// LOADING ORDER:
    ///   1. Core Defs  (StreamingAssets/Data/Core/Defs/)
    ///   2. Mod Defs   (StreamingAssets/Data/Mods/[ModName]/Defs/)  — in mod load order
    ///   3. Mod Patches(StreamingAssets/Data/Mods/[ModName]/Patches/) — in mod load order
    ///   4. ResolveReferences on all databases
    ///
    /// MOD BEHAVIOUR:
    ///   - A mod can add a new Def by including an XML file with a new defName.
    ///   - A mod can override a Core Def by including a Def with the same defName.
    ///   - A mod can patch individual fields using PatchOperation XML files.
    /// </summary>
    public static class DefLoader
    {
        // ── Type registry ─────────────────────────────────────────────────────
        // Maps XML element names to Def types and their registration methods.

        private static readonly Dictionary<string, Func<XElement, BaseDef>> _defFactories
            = new Dictionary<string, Func<XElement, BaseDef>>(StringComparer.OrdinalIgnoreCase);

        static DefLoader()
        {
            RegisterDefType<WeaponDef>    ("WeaponDef");
            RegisterDefType<ArmourDef>    ("ArmourDef");
            RegisterDefType<AbilityDef>   ("AbilityDef");
            RegisterDefType<RaceDef>      ("RaceDef");
            RegisterDefType<EnemyDef>     ("EnemyDef");
            RegisterDefType<ConditionDef> ("ConditionDef");
            RegisterDefType<DamageTypeDef>("DamageTypeDef");
            RegisterDefType<InjuryDef>    ("InjuryDef");
            RegisterDefType<PcDef>        ("PcDef");
            RegisterDefType<BiomeDef>     ("BiomeDef");
        }

        private static void RegisterDefType<T>(string elementName) where T : BaseDef, new()
        {
            _defFactories[elementName] = xml =>
            {
                var def = new T();
                def.LoadFromXml(xml);
                return def;
            };
        }

        // ── Public entry point ────────────────────────────────────────────────

        /// <summary>
        /// Full load: Core Defs → Mod Defs → Patches → Resolve References.
        /// Call once at game startup, or call Reload() for hot-reload.
        /// </summary>
        /// <summary>Every error reported by the last LoadAll (bad XML, a def that failed to load, a failed patch).</summary>
        public static List<string> Errors { get; } = new List<string>();

        static void Error(string message)
        {
            Errors.Add(message);
            Debug.LogError(message);
        }

        public static void LoadAll()
        {
            Errors.Clear();
            ClearAll();

            var coreDefsPath = Path.Combine(Application.streamingAssetsPath, "Data", "Core", "Defs");
            LoadDefsFromDirectory(coreDefsPath, "Core");

            var modsPath = Path.Combine(Application.streamingAssetsPath, "Data", "Mods");
            if (Directory.Exists(modsPath))
            {
                foreach (var modDir in Directory.GetDirectories(modsPath))
                {
                    var modName = Path.GetFileName(modDir);
                    var modDefsPath = Path.Combine(modDir, "Defs");
                    if (Directory.Exists(modDefsPath))
                        LoadDefsFromDirectory(modDefsPath, modName);
                }

                // Apply patches after all Defs are loaded
                foreach (var modDir in Directory.GetDirectories(modsPath))
                {
                    var modName = Path.GetFileName(modDir);
                    var patchesPath = Path.Combine(modDir, "Patches");
                    if (Directory.Exists(patchesPath))
                        ApplyPatchesFromDirectory(patchesPath, modName);
                }
            }

            ResolveAll();
            Debug.Log("[BlueCrystal] DefLoader: All Defs loaded and resolved.");
        }

        /// <summary>
        /// Hot-reload: clears all databases and reloads from disk.
        /// Editor only — in builds, use LoadAll() once at startup.
        /// </summary>
        public static void Reload()
        {
            Debug.Log("[BlueCrystal] DefLoader: Hot-reloading all Defs...");
            LoadAll();
        }

        // ── Loading ───────────────────────────────────────────────────────────

        private static void LoadDefsFromDirectory(string path, string sourceName)
        {
            if (!Directory.Exists(path))
            {
                Debug.LogWarning($"[BlueCrystal] Defs directory not found: {path}");
                return;
            }

            // Load all XML files recursively (allows subdirectory organisation)
            foreach (var file in Directory.GetFiles(path, "*.xml", SearchOption.AllDirectories))
                LoadDefsFromFile(file, sourceName);
        }

        private static void LoadDefsFromFile(string filePath, string sourceName)
        {
            XDocument doc;
            try
            {
                doc = XDocument.Load(filePath);
            }
            catch (Exception ex)
            {
                Error($"[BlueCrystal] Failed to parse XML: {filePath}\n{ex.Message}");
                return;
            }

            // Root element is the container (e.g. <WeaponDefs> or <Defs>)
            // Each child element is a Def
            var root = doc.Root;
            if (root == null) return;

            foreach (var element in root.Elements())
            {
                var typeName = element.Name.LocalName;

                if (!_defFactories.TryGetValue(typeName, out var factory))
                {
                    Debug.LogWarning($"[BlueCrystal] Unknown Def type '{typeName}' in {filePath}");
                    continue;
                }

                BaseDef def;
                try { def = factory(element); }
                catch (Exception ex)
                {
                    Error($"[BlueCrystal] Failed to load {typeName} in {filePath}\n{ex.Message}");
                    continue;
                }

                if (string.IsNullOrEmpty(def.defName))
                {
                    Debug.LogWarning($"[BlueCrystal] Skipping unnamed {typeName} in {filePath}");
                    continue;
                }

                RegisterDef(def, typeName);
                Debug.Log($"[BlueCrystal] Loaded {typeName} '{def.defName}' from {sourceName}");
            }
        }

        private static void RegisterDef(BaseDef def, string typeName)
        {
            switch (typeName)
            {
                case "WeaponDef":     DefDatabase<WeaponDef>    .Register((WeaponDef)def);     break;
                case "ArmourDef":     DefDatabase<ArmourDef>    .Register((ArmourDef)def);     break;
                case "AbilityDef":    DefDatabase<AbilityDef>   .Register((AbilityDef)def);    break;
                case "RaceDef":       DefDatabase<RaceDef>      .Register((RaceDef)def);       break;
                case "EnemyDef":      DefDatabase<EnemyDef>     .Register((EnemyDef)def);      break;
                case "ConditionDef":  DefDatabase<ConditionDef> .Register((ConditionDef)def);  break;
                case "DamageTypeDef": DefDatabase<DamageTypeDef>.Register((DamageTypeDef)def); break;
                case "InjuryDef":     DefDatabase<InjuryDef>    .Register((InjuryDef)def);     break;
                case "PcDef":         DefDatabase<PcDef>        .Register((PcDef)def);         break;
                case "BiomeDef":      DefDatabase<BiomeDef>     .Register((BiomeDef)def);      break;
                default:
                    Debug.LogWarning($"[BlueCrystal] No database registered for type '{typeName}'");
                    break;
            }
        }

        // ── Patching ──────────────────────────────────────────────────────────

        private static void ApplyPatchesFromDirectory(string path, string modName)
        {
            foreach (var file in Directory.GetFiles(path, "*.xml", SearchOption.AllDirectories))
                ApplyPatchesFromFile(file, modName);
        }

        private static void ApplyPatchesFromFile(string filePath, string modName)
        {
            XDocument doc;
            try { doc = XDocument.Load(filePath); }
            catch (Exception ex)
            {
                Error($"[BlueCrystal] Failed to parse patch file: {filePath}\n{ex.Message}");
                return;
            }

            var root = doc.Root;
            if (root == null) return;

            // Each child is a patch operation
            foreach (var opElement in root.Elements("Operation"))
            {
                var op = PatchOperation.CreateFromXml(opElement);
                if (op == null) continue;

                try { op.Apply(); }
                catch (Exception ex)
                {
                    Error($"[BlueCrystal] Patch failed in {modName}/{Path.GetFileName(filePath)}: {ex.Message}");
                }
            }
        }

        // ── Housekeeping ──────────────────────────────────────────────────────

        private static void ClearAll()
        {
            DefDatabase<WeaponDef>    .Clear();
            DefDatabase<ArmourDef>    .Clear();
            DefDatabase<AbilityDef>   .Clear();
            DefDatabase<RaceDef>      .Clear();
            DefDatabase<EnemyDef>     .Clear();
            DefDatabase<ConditionDef> .Clear();
            DefDatabase<DamageTypeDef>.Clear();
            DefDatabase<InjuryDef>    .Clear();
            DefDatabase<PcDef>        .Clear();
            DefDatabase<BiomeDef>     .Clear();
        }

        private static void ResolveAll()
        {
            DefDatabase<WeaponDef>    .ResolveAllReferences();
            DefDatabase<ArmourDef>    .ResolveAllReferences();
            DefDatabase<AbilityDef>   .ResolveAllReferences();
            DefDatabase<RaceDef>      .ResolveAllReferences();
            DefDatabase<EnemyDef>     .ResolveAllReferences();
            DefDatabase<ConditionDef> .ResolveAllReferences();
            DefDatabase<DamageTypeDef>.ResolveAllReferences();
            DefDatabase<InjuryDef>    .ResolveAllReferences();
            DefDatabase<PcDef>        .ResolveAllReferences();
            DefDatabase<BiomeDef>     .ResolveAllReferences();
        }
    }
}
