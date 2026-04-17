// OutpostPlacementSolver.cs — Outpost Placement Finder
// Static utility that finds valid 3x3 placement near the tower using spiral search.
// No allocations — pure stack computation.

namespace NeuralArchitects
{
    /// <summary>
    /// Static utility to find a valid 3x3 outpost placement near the tower.
    /// Uses spiral search outward from tower center.
    /// </summary>
    public static class OutpostPlacementSolver
    {
        // ===== CONSTANTS =====

        private const int PRIMARY_RADIUS_MIN = 18;
        private const int PRIMARY_RADIUS_MAX = 22;
        private const int FALLBACK_RADIUS_MIN = 23;
        private const int FALLBACK_RADIUS_MAX = 28;

        // ===== PUBLIC API =====

        /// <summary>
        /// Try to find a valid 3x3 placement for the outpost near the tower.
        /// Returns true if found, with origin set to bottom-left of 3x3 area.
        /// </summary>
        public static bool TryFindPlacement(SharedGrid grid, TowerBuilder tower,
            ObstacleManager obstacles, out GridCoord origin)
        {
            int centerX = tower.TowerCenterX;
            int centerY = tower.TowerCenterY;

            // Try primary radius first
            if (SpiralSearch(grid, tower, obstacles, centerX, centerY,
                PRIMARY_RADIUS_MIN, PRIMARY_RADIUS_MAX, out origin))
            {
                return true;
            }

            // Fallback to wider radius
            if (SpiralSearch(grid, tower, obstacles, centerX, centerY,
                FALLBACK_RADIUS_MIN, FALLBACK_RADIUS_MAX, out origin))
            {
                return true;
            }

            origin = new GridCoord(0, 0, 0);
            return false;
        }

        // ===== SPIRAL SEARCH =====

        private static bool SpiralSearch(SharedGrid grid, TowerBuilder tower,
            ObstacleManager obstacles, int centerX, int centerY,
            int minRadius, int maxRadius, out GridCoord origin)
        {
            // Scan ring by ring from minRadius to maxRadius
            for (int radius = minRadius; radius <= maxRadius; radius++)
            {
                // Walk the perimeter of the square at this radius
                // Top edge: (centerX - radius, centerY - radius) to (centerX + radius, centerY - radius)
                int minX = centerX - radius;
                int maxX = centerX + radius;
                int minY = centerY - radius;
                int maxY = centerY + radius;

                // Top edge
                for (int x = minX; x <= maxX; x++)
                {
                    if (ValidatePlacement(grid, tower, obstacles, x, minY, out origin))
                        return true;
                }

                // Right edge (skip top-right corner)
                for (int y = minY + 1; y <= maxY; y++)
                {
                    if (ValidatePlacement(grid, tower, obstacles, maxX, y, out origin))
                        return true;
                }

                // Bottom edge (skip bottom-right corner)
                for (int x = maxX - 1; x >= minX; x--)
                {
                    if (ValidatePlacement(grid, tower, obstacles, x, maxY, out origin))
                        return true;
                }

                // Left edge (skip both corners)
                for (int y = maxY - 1; y > minY; y--)
                {
                    if (ValidatePlacement(grid, tower, obstacles, minX, y, out origin))
                        return true;
                }
            }

            origin = new GridCoord(0, 0, 0);
            return false;
        }

        // ===== VALIDATION =====

        /// <summary>
        /// Check if a 3x3 area starting at (x, y) on layer 0 is valid for outpost placement.
        /// </summary>
        private static bool ValidatePlacement(SharedGrid grid, TowerBuilder tower,
            ObstacleManager obstacles, int x, int y, out GridCoord origin)
        {
            origin = new GridCoord(x, y, 0);

            // Check all 9 cells of the 3x3 area
            for (int dx = 0; dx < 3; dx++)
            {
                for (int dy = 0; dy < 3; dy++)
                {
                    int cx = x + dx;
                    int cy = y + dy;

                    GridCoord coord = new GridCoord(cx, cy, 0);

                    // Must be within grid bounds
                    if (!grid.IsValid(coord))
                        return false;

                    // Must not be in tower footprint
                    if (tower.IsInTowerFootprint(coord))
                        return false;

                    // Must be walkable and not blocked/built/ramp/resource
                    CellState state = grid.GetCell(coord);
                    if ((state & CellState.Walkable) == 0)
                        return false;
                    if ((state & (CellState.Blocked | CellState.Built | CellState.Ramp | CellState.Resource)) != 0)
                        return false;
                }
            }

            return true;
        }
    }
}
