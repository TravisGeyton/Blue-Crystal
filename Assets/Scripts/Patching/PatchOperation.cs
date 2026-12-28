using System;
using System.Xml.Linq;
using BlueCrystal.Database;
using BlueCrystal.Defs;
using UnityEngine;

namespace BlueCrystal.Patching
{
    /// <summary>
    /// Base class for patch operations. A patch operation modifies an existing Def
    /// after it has been loaded into the DefDatabase.
    ///
    /// Patch XML format:
    ///
    ///   Replace a value:
    ///   &lt;Operation Class="PatchOperationReplace"&gt;
    ///     &lt;defType&gt;WeaponDef&lt;/defType&gt;
    ///     &lt;defName&gt;Greatsword&lt;/defName&gt;
    ///     &lt;field&gt;critChance&lt;/field&gt;
    ///     &lt;value&gt;0.10&lt;/value&gt;
    ///   &lt;/Operation&gt;
    ///
    ///   Add to a list:
    ///   &lt;Operation Class="PatchOperationAddToList"&gt;
    ///     &lt;defType&gt;WeaponDef&lt;/defType&gt;
    ///     &lt;defName&gt;Greatsword&lt;/defName&gt;
    ///     &lt;field&gt;properties&lt;/field&gt;
    ///     &lt;value&gt;Brutal 1&lt;/value&gt;
    ///   &lt;/Operation&gt;
    ///
    ///   Remove from a list:
    ///   &lt;Operation Class="PatchOperationRemoveFromList"&gt;
    ///     &lt;defType&gt;WeaponDef&lt;/defType&gt;
    ///     &lt;defName&gt;Greatsword&lt;/defName&gt;
    ///     &lt;field&gt;properties&lt;/field&gt;
    ///     &lt;value&gt;Heavy&lt;/value&gt;
    ///   &lt;/Operation&gt;
    /// </summary>
    public abstract class PatchOperation
    {
        protected string defType;
        protected string defName;
        protected string field;
        protected string value;

        public abstract void Apply();

        /// <summary>Factory method — reads Class attribute to determine operation type.</summary>
        public static PatchOperation CreateFromXml(XElement xml)
        {
            var className = xml.Attribute("Class")?.Value;
            if (string.IsNullOrEmpty(className))
            {
                Debug.LogWarning("[BlueCrystal] PatchOperation missing Class attribute.");
                return null;
            }

            PatchOperation op = className switch
            {
                "PatchOperationReplace"        => new PatchOperationReplace(),
                "PatchOperationAddToList"      => new PatchOperationAddToList(),
                "PatchOperationRemoveFromList" => new PatchOperationRemoveFromList(),
                _ => null
            };

            if (op == null)
            {
                Debug.LogWarning($"[BlueCrystal] Unknown PatchOperation class: '{className}'");
                return null;
            }

            op.defType = xml.Element("defType")?.Value ?? "";
            op.defName = xml.Element("defName")?.Value ?? "";
            op.field   = xml.Element("field")?.Value   ?? "";
            op.value   = xml.Element("value")?.Value   ?? "";
            return op;
        }

        // ── Shared utility ────────────────────────────────────────────────────

        /// <summary>Retrieve the target Def from the appropriate database.</summary>
        protected BaseDef GetTargetDef()
        {
            return defType switch
            {
                "WeaponDef"     => DefDatabase<WeaponDef>    .GetNamedSilent(defName),
                "ArmourDef"     => DefDatabase<ArmourDef>    .GetNamedSilent(defName),
                "AbilityDef"    => DefDatabase<AbilityDef>   .GetNamedSilent(defName),
                "RaceDef"       => DefDatabase<RaceDef>      .GetNamedSilent(defName),
                "EnemyDef"      => DefDatabase<EnemyDef>     .GetNamedSilent(defName),
                "ConditionDef"  => DefDatabase<ConditionDef> .GetNamedSilent(defName),
                "DamageTypeDef" => DefDatabase<DamageTypeDef>.GetNamedSilent(defName),
                "PcDef"         => DefDatabase<PcDef>        .GetNamedSilent(defName),
                _ => null
            };
        }

        /// <summary>Use reflection to set a field value on a Def.</summary>
        protected bool SetField(BaseDef def, string fieldName, string rawValue)
        {
            var type  = def.GetType();
            var field = type.GetField(fieldName,
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

            if (field == null)
            {
                Debug.LogWarning($"[BlueCrystal] Patch: field '{fieldName}' not found on {type.Name}");
                return false;
            }

            try
            {
                object converted = field.FieldType == typeof(int)   ? (object)int.Parse(rawValue)
                    : field.FieldType == typeof(float)  ? (object)float.Parse(rawValue,
                        System.Globalization.CultureInfo.InvariantCulture)
                    : field.FieldType == typeof(bool)   ? (object)bool.Parse(rawValue)
                    : rawValue; // string

                field.SetValue(def, converted);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BlueCrystal] Patch: failed to set '{fieldName}' = '{rawValue}': {ex.Message}");
                return false;
            }
        }

        /// <summary>Use reflection to get a List&lt;string&gt; field on a Def.</summary>
        protected System.Collections.Generic.List<string> GetListField(BaseDef def, string fieldName)
        {
            var type  = def.GetType();
            var field = type.GetField(fieldName,
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

            if (field == null)
            {
                Debug.LogWarning($"[BlueCrystal] Patch: list field '{fieldName}' not found on {type.Name}");
                return null;
            }

            return field.GetValue(def) as System.Collections.Generic.List<string>;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Replaces a scalar field value on an existing Def.</summary>
    public class PatchOperationReplace : PatchOperation
    {
        public override void Apply()
        {
            var def = GetTargetDef();
            if (def == null)
            {
                Debug.LogWarning($"[BlueCrystal] PatchOperationReplace: '{defType}/{defName}' not found.");
                return;
            }

            if (SetField(def, field, value))
                Debug.Log($"[BlueCrystal] Patched {defType}/{defName}.{field} = '{value}'");
        }
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Adds a value to a List&lt;string&gt; field on an existing Def.</summary>
    public class PatchOperationAddToList : PatchOperation
    {
        public override void Apply()
        {
            var def = GetTargetDef();
            if (def == null)
            {
                Debug.LogWarning($"[BlueCrystal] PatchOperationAddToList: '{defType}/{defName}' not found.");
                return;
            }

            var list = GetListField(def, field);
            if (list == null) return;

            if (!list.Contains(value))
            {
                list.Add(value);
                Debug.Log($"[BlueCrystal] Patched {defType}/{defName}.{field}: added '{value}'");
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Removes a value from a List&lt;string&gt; field on an existing Def.</summary>
    public class PatchOperationRemoveFromList : PatchOperation
    {
        public override void Apply()
        {
            var def = GetTargetDef();
            if (def == null)
            {
                Debug.LogWarning($"[BlueCrystal] PatchOperationRemoveFromList: '{defType}/{defName}' not found.");
                return;
            }

            var list = GetListField(def, field);
            if (list == null) return;

            if (list.Remove(value))
                Debug.Log($"[BlueCrystal] Patched {defType}/{defName}.{field}: removed '{value}'");
        }
    }
}
