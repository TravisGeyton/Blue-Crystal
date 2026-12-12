using System.Collections.Generic;
using System.Linq;
using BlueCrystal.Database;
using BlueCrystal.Defs;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// The Injury Table (docs/VOL_INJURY_TABLE.md, RULED 2026-12-12): d89, equal weights, one row per
    /// InjuryDef. Rolled once per Life Point a player character loses; recursion allowed; PCs only.
    /// </summary>
    public static class InjuryTable
    {
        public const int Die = 89;

        /// <summary>The rows in d89 order (index 0 = row 1). Built by SelfCheck.</summary>
        public static IReadOnlyList<InjuryDef> Rows { get; private set; } = new List<InjuryDef>();

        public static InjuryDef Row(int d89) => Rows[d89 - 1];

        /// <summary>Load-time check: exactly one InjuryDef for every row 1–89. Throws otherwise.</summary>
        public static void SelfCheck()
        {
            var all = DefDatabase<InjuryDef>.AllDefs.ToList();
            var dupes = all.GroupBy(d => d.row).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (dupes.Count > 0)
                throw new System.InvalidOperationException($"InjuryTable: rows {string.Join(", ", dupes)} have more than one InjuryDef");
            var missing = Enumerable.Range(1, Die).Where(r => all.All(d => d.row != r)).ToList();
            if (missing.Count > 0)
                throw new System.InvalidOperationException($"InjuryTable: no InjuryDef for row(s) {string.Join(", ", missing)} (d{Die})");
            Rows = all.OrderBy(d => d.row).ToList();
        }
    }
}
