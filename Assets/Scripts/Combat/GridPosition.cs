using System;
using UnityEngine;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// Immutable 2D grid coordinate.
    /// </summary>
    public struct GridPosition : IEquatable<GridPosition>
    {
        public readonly int X;
        public readonly int Y;

        public GridPosition(int x, int y) { X = x; Y = y; }

        // ── Distance ──────────────────────────────────────────────────────────

        /// <summary>
        /// Chebyshev distance — diagonal costs 1, same as cardinal.
        /// This is the distance used for all range checks in The Blue Crystal.
        /// </summary>
        public int DistanceTo(GridPosition other)
            => Mathf.Max(Mathf.Abs(X - other.X), Mathf.Abs(Y - other.Y));

        /// <summary>True if the other position is within `range` spaces (Chebyshev).</summary>
        public bool IsWithinRange(GridPosition other, int range)
            => DistanceTo(other) <= range;

        /// <summary>True if positions are directly adjacent (distance == 1).</summary>
        public bool IsAdjacent(GridPosition other)
            => DistanceTo(other) == 1;

        // ── Direction ─────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the grid position one step toward `target` from this position.
        /// Moves diagonally when possible (shortest path).
        /// </summary>
        public GridPosition StepToward(GridPosition target)
        {
            int dx = target.X - X;
            int dy = target.Y - Y;
            int sx = dx == 0 ? 0 : (dx > 0 ? 1 : -1);
            int sy = dy == 0 ? 0 : (dy > 0 ? 1 : -1);
            return new GridPosition(X + sx, Y + sy);
        }

        /// <summary>
        /// Returns the position directly opposite this position relative to a pivot.
        /// Used for flanking detection.
        /// </summary>
        public GridPosition OppositeAround(GridPosition pivot)
            => new GridPosition(2 * pivot.X - X, 2 * pivot.Y - Y);

        // ── Neighbours ────────────────────────────────────────────────────────

        /// <summary>All 8 adjacent positions (cardinal + diagonal).</summary>
        public GridPosition[] Neighbours()
        {
            return new[]
            {
                new GridPosition(X-1, Y-1), new GridPosition(X, Y-1), new GridPosition(X+1, Y-1),
                new GridPosition(X-1, Y),                              new GridPosition(X+1, Y),
                new GridPosition(X-1, Y+1), new GridPosition(X, Y+1), new GridPosition(X+1, Y+1),
            };
        }

        // ── Equality ──────────────────────────────────────────────────────────

        public bool Equals(GridPosition other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is GridPosition p && Equals(p);
        public override int GetHashCode() => X * 1000 + Y;
        public static bool operator ==(GridPosition a, GridPosition b) => a.Equals(b);
        public static bool operator !=(GridPosition a, GridPosition b) => !a.Equals(b);
        public override string ToString() => $"({X},{Y})";
    }
}
